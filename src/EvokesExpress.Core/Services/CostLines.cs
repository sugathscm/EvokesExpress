using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class CostLineInput
    {
        /// <summary>A choice from <see cref="CostLines.Choices"/>.</summary>
        public string Cost { get; set; }
        public string JobNumber { get; set; }
        /// <summary>Blank means the name of the cost.</summary>
        public string Description { get; set; }
        /// <summary>Blank means 1.</summary>
        public decimal? Quantity { get; set; }
        public decimal? UnitPrice { get; set; }
        public decimal? Vat { get; set; }

        public bool IsBlank
        {
            get { return string.IsNullOrEmpty(Cost) && string.IsNullOrWhiteSpace(JobNumber) && string.IsNullOrWhiteSpace(Description) && !Quantity.HasValue && !UnitPrice.HasValue && !Vat.HasValue; }
        }
    }

    public class CostChoice
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Group { get; set; }
        public string AccountCode { get; set; }
    }

    /// <summary>The lines that settlements, requests and bills share.</summary>
    public static class CostLines
    {
        /// <summary>Job costs by charge code, then other accounts that money can be spent on.</summary>
        public static IList<CostChoice> Choices(EvokesExpressContext db)
        {
            var codes = db.ChargeCodes.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).ToList().Select(c => new CostChoice { Key = "C:" + c.Code, Name = c.Name, Group = "Job costs", AccountCode = c.CostAccount });
            var accounts = db.Accounts.AsNoTracking().Where(a => a.IsActive && !a.IsCashOrBank && !Accounts.Needed.Contains(a.Code) && (a.Type == "Expense" || a.Type == "Asset" || a.Type == "Liability") && a.GroupName != "Direct job costs")
                .OrderBy(a => a.Type != "Expense").ThenBy(a => a.Code).ToList().Select(a => new CostChoice { Key = "A:" + a.Code, Name = a.Name, Group = a.Type == "Expense" ? "Overheads" : "Other accounts", AccountCode = a.Code });
            return codes.Concat(accounts).ToList();
        }

        public static List<CostLine> Build(EvokesExpressContext db, IEnumerable<CostLineInput> input, decimal rate)
        {
            var choices = Choices(db);
            var lines = new List<CostLine>();
            foreach (var l in (input ?? new CostLineInput[0]).Where(l => !l.IsBlank))
            {
                var name = "Line " + (lines.Count + 1) + ": ";
                var cost = choices.SingleOrDefault(c => c.Key == l.Cost);
                if (cost == null) { throw new BusinessException(name + "choose a cost."); }
                decimal quantity = l.Quantity ?? 1, price = l.UnitPrice ?? 0, vat = l.Vat ?? 0;
                if (quantity <= 0 || quantity > 999999 || decimal.Round(quantity, 3) != quantity) { throw new BusinessException(name + "enter a quantity above zero."); }
                if (price <= 0 || price > 9999999999m || decimal.Round(price, 2) != price) { throw new BusinessException(name + "enter the price as an amount above zero."); }
                var net = PriceService.Money(quantity * price);
                if (net <= 0 || net > 99999999999m) { throw new BusinessException(name + "the amount is out of range."); }
                if (vat < 0 || vat > net || decimal.Round(vat, 2) != vat) { throw new BusinessException(name + "enter the VAT as an amount, not a percentage."); }
                var description = string.IsNullOrWhiteSpace(l.Description) ? cost.Name : l.Description.Trim();
                if (description.Length > 150) { throw new BusinessException(name + "the description is too long."); }
                lines.Add(new CostLine
                {
                    AccountCode = cost.AccountCode, JobId = JobId(db, l.JobNumber, name), Description = description, Quantity = quantity, UnitPrice = price, Net = net, Vat = vat,
                    NetLkr = PriceService.Money(net * rate), VatLkr = PriceService.Money(vat * rate)
                });
            }
            return lines;
        }

        public static int? JobId(EvokesExpressContext db, string number, string prefix = "")
        {
            number = (number ?? "").Trim();
            if (number.Length == 0) { return null; }
            var id = db.Jobs.Where(j => j.JobNumber == number).Select(j => (int?)j.Id).SingleOrDefault();
            if (id == null) { throw new BusinessException(prefix + (prefix.Length == 0 ? "Job " : "job ") + number + " was not found."); }
            return id;
        }

        /// <summary>The debits. A company that is not registered for VAT cannot claim it back, so the VAT is part of the cost.</summary>
        public static IEnumerable<JournalLine> Debits(EvokesExpressContext db, IEnumerable<CostLine> lines, int? partyId)
        {
            var claims = db.Settings.VatTin != null;
            foreach (var l in lines)
            {
                yield return new JournalLine { AccountCode = l.AccountCode, JobId = l.JobId, CustomerId = partyId, Details = l.Description, Debit = l.NetLkr + (claims ? 0 : l.VatLkr) };
                if (claims && l.Vat > 0) { yield return new JournalLine { AccountCode = Accounts.InputVat, JobId = l.JobId, CustomerId = partyId, Details = l.Description, Debit = l.VatLkr }; }
            }
        }

        public static void DemandCash(EvokesExpressContext db, string accountCode)
        {
            if (!db.Accounts.Any(a => a.Code == accountCode && a.IsActive && a.IsCashOrBank)) { throw new BusinessException("Choose a cash or bank account."); }
        }
    }
}
