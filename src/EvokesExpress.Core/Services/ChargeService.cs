using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class ChargeInput
    {
        public string ChargeCode { get; set; }
        /// <summary>Blank means the name of the charge code.</summary>
        public string Description { get; set; }
        /// <summary>Blank means the job's customer.</summary>
        public int? BillToId { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public string Currency { get; set; }
        /// <summary>Blank means the rate in the currency list.</summary>
        public decimal? ExchangeRate { get; set; }
    }

    /// <summary>The charges on a job. They can still be added after delivery.</summary>
    public class ChargeService
    {
        private readonly EvokesExpressContext _db;

        public ChargeService(EvokesExpressContext db) { _db = db; }

        public IList<JobCharge> For(User user, int jobId)
        {
            UserLevels.Demand(user, Permission.SeePrices);
            return _db.JobCharges.AsNoTracking().Include(c => c.BillTo).Include(c => c.Invoice).Where(c => c.JobId == jobId).OrderBy(c => c.Id).ToList();
        }

        public void Add(User user, int jobId, ChargeInput input)
        {
            UserLevels.Demand(user, Permission.EditCharges);
            var job = Job(user, jobId);
            _db.JobCharges.Add(Build(user, job, input, false));
            _db.Audit(user.Id, "charge.add", job.JobNumber + ": " + input.ChargeCode + " " + input.Currency + " " + (input.Quantity * input.UnitPrice).ToString("0.00"));
            _db.SaveChanges();
        }

        public void Remove(User user, int jobId, int chargeId)
        {
            UserLevels.Demand(user, Permission.EditCharges);
            var job = Job(user, jobId);
            var charge = _db.JobCharges.SingleOrDefault(c => c.Id == chargeId && c.JobId == jobId);
            if (charge == null) { throw new BusinessException("This charge was already removed."); }
            if (charge.InvoiceId.HasValue) { throw new BusinessException("This charge is on an invoice. Void the invoice or issue a credit note."); }
            _db.JobCharges.Remove(charge);
            _db.Audit(user.Id, "charge.remove", job.JobNumber + ": " + charge.Description + ", " + charge.Currency + " " + charge.Amount.ToString("0.00"));
            _db.SaveChanges();
        }

        /// <summary>The price of a saved job from its rate card.</summary>
        public Quote Quote(User user, Job job)
        {
            return new PriceService(_db).Quote(user, job.CustomerId, job.ServiceCode, job.JobType == "O" ? job.ConsigneeCountry : job.ShipperCountry, job.DestinationTownId, job.ChargeableKg);
        }

        /// <summary>Adds freight and fuel from the rate card. Freight added this way before is replaced, for example after the weight changed.</summary>
        public void AddFreight(User user, int jobId)
        {
            UserLevels.Demand(user, Permission.EditCharges);
            var job = Job(user, jobId);
            if (_db.JobCharges.Any(c => c.JobId == jobId && c.FromRateCard && c.InvoiceId != null)) { throw new BusinessException("The freight is already on an invoice. Void the invoice or issue a credit note first."); }
            var quote = Quote(user, job);
            var domestic = job.JobType == "D";
            var detail = ", " + quote.ChargeableKg.ToString("0.###") + " kg, zone " + quote.Zone;
            var charges = new List<JobCharge>();
            if (quote.Freight <= 0) { throw new BusinessException("The rate card price is zero."); }
            var freight = new ChargeInput { ChargeCode = domestic ? "DLV-DOM" : job.JobType == "O" ? "FRT-OUT" : "FRT-IN", Quantity = 1, UnitPrice = quote.Freight, Currency = quote.Card.Currency };
            charges.Add(Build(user, job, freight, true));
            charges[0].Description += detail;
            if (quote.Fuel > 0)
            {
                charges.Add(Build(user, job, new ChargeInput { ChargeCode = domestic ? "FUEL-DOM" : "FUEL-INT", Quantity = 1, UnitPrice = quote.Fuel, Currency = quote.Card.Currency }, true));
                charges[1].Description += ", " + quote.Card.FuelPercent.ToString("0.##") + "%";
            }
            _db.JobCharges.RemoveRange(_db.JobCharges.Where(c => c.JobId == jobId && c.FromRateCard));
            _db.JobCharges.AddRange(charges);
            _db.Audit(user.Id, "charge.ratecard", job.JobNumber + ": " + quote.Card.Name + ", " + quote.Card.Currency + " " + quote.Total.ToString("0.00"));
            _db.SaveChanges();
        }

        private Job Job(User user, int id)
        {
            var job = new JobService(_db).VisibleTo(user).AsNoTracking().SingleOrDefault(j => j.Id == id);
            if (job == null) { throw new BusinessException("Job not found."); }
            if (job.StatusCode == "CANCELLED") { throw new BusinessException("This job was cancelled."); }
            return job;
        }

        private JobCharge Build(User user, Job job, ChargeInput input, bool fromRateCard)
        {
            var code = _db.ChargeCodes.AsNoTracking().SingleOrDefault(c => c.Code == input.ChargeCode && c.IsActive);
            if (code == null) { throw new BusinessException(fromRateCard ? "Charge code " + input.ChargeCode + " is missing or switched off." : "Choose a charge."); }
            var billTo = input.BillToId ?? job.CustomerId;
            if (billTo != job.CustomerId && !_db.Customers.Any(c => c.Id == billTo && c.IsActive && (c.IsCustomer || c.IsAgent))) { throw new BusinessException("Choose who to bill from the list."); }
            if (input.Quantity <= 0 || input.Quantity > 999999 || decimal.Round(input.Quantity, 3) != input.Quantity) { throw new BusinessException("Enter a quantity above zero."); }
            if (input.UnitPrice <= 0 || input.UnitPrice > 9999999999m || decimal.Round(input.UnitPrice, 2) != input.UnitPrice) { throw new BusinessException("Enter the price as an amount above zero, such as 2500.00."); }
            var amount = PriceService.Money(input.Quantity * input.UnitPrice);
            if (amount <= 0 || amount > 99999999999m) { throw new BusinessException("The amount is out of range."); }
            var description = string.IsNullOrWhiteSpace(input.Description) ? code.Name : input.Description.Trim();
            if (description.Length > 110) { throw new BusinessException("The description is too long."); }
            return new JobCharge
            {
                JobId = job.Id, ChargeCodeId = code.Code, Description = description, BillToId = billTo, Quantity = input.Quantity, UnitPrice = input.UnitPrice,
                Currency = input.Currency, ExchangeRate = Rate(_db, input.Currency, input.ExchangeRate), Amount = amount, VatTreatment = code.VatTreatment, AddSscl = code.AddSscl,
                FromRateCard = fromRateCard, CreatedById = user.Id, CreatedAt = Clock.Now
            };
        }

        /// <summary>A currency cannot be used without a rate above zero.</summary>
        public static decimal Rate(EvokesExpressContext db, string currency, decimal? typed)
        {
            var saved = db.Currencies.AsNoTracking().SingleOrDefault(c => c.Code == currency && c.IsActive);
            if (saved == null) { throw new BusinessException("Choose a currency."); }
            if (currency == "LKR") { return 1; }
            var rate = typed ?? saved.RateToLkr;
            if (rate == null) { throw new BusinessException(currency + " has no exchange rate yet. Enter it under Currencies."); }
            if (rate <= 0 || rate > 1000000 || decimal.Round(rate.Value, 6) != rate) { throw new BusinessException("Enter an exchange rate above zero."); }
            return rate.Value;
        }
    }
}
