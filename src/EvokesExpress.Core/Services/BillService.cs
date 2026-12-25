using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class BillInput
    {
        public int PartyId { get; set; }
        public string SupplierNumber { get; set; }
        public DateTime? Date { get; set; }
        /// <summary>Blank means the supplier's credit days.</summary>
        public DateTime? DueDate { get; set; }
        public string Currency { get; set; }
        public decimal? ExchangeRate { get; set; }
        public int? BranchId { get; set; }
        public string Notes { get; set; }
    }

    /// <summary>Bills from suppliers and agents.</summary>
    public class BillService
    {
        private readonly EvokesExpressContext _db;
        private readonly LedgerService _ledger;

        public BillService(EvokesExpressContext db)
        {
            _db = db;
            _ledger = new LedgerService(db);
        }

        internal static Customer Party(EvokesExpressContext db, int id)
        {
            var party = db.Customers.AsNoTracking().SingleOrDefault(c => c.Id == id && c.IsActive && (c.IsSupplier || c.IsAgent));
            if (party == null) { throw new BusinessException("Choose a supplier or agent from the list."); }
            return party;
        }

        internal static int Branch(EvokesExpressContext db, User user, int? wanted)
        {
            wanted = wanted ?? user.BranchId;
            var branch = db.Branches.Where(b => b.IsActive && (wanted == null || b.Id == wanted)).OrderBy(b => b.Id).Select(b => (int?)b.Id).FirstOrDefault();
            if (branch == null) { throw new BusinessException("Choose a branch."); }
            return branch.Value;
        }

        public Bill Add(User user, BillInput input, IEnumerable<CostLineInput> lines)
        {
            UserLevels.Demand(user, Permission.EditPayables);
            var rate = ChargeService.Rate(_db, input.Currency, input.ExchangeRate);
            var built = CostLines.Build(_db, lines, rate);
            if (built.Count == 0) { throw new BusinessException("Enter at least one line."); }
            return Save(user, input, rate, built, null);
        }

        /// <summary>Turns an approved request into a bill with the same lines and amounts.</summary>
        public Bill FromRequest(User user, int requestId, string supplierNumber, DateTime? date, DateTime? dueDate)
        {
            UserLevels.Demand(user, Permission.EditPayables);
            var request = _db.PaymentRequests.Include(r => r.Lines).SingleOrDefault(r => r.Id == requestId);
            if (request == null || request.Status != "Approved") { throw new BusinessException("Only an approved request can become a bill."); }
            if (request.PartyId == null) { throw new BusinessException("This request is for a one-off payee. Pay it instead."); }
            var input = new BillInput { PartyId = request.PartyId.Value, SupplierNumber = supplierNumber, Date = date, DueDate = dueDate, Currency = request.Currency, BranchId = request.BranchId, Notes = request.Purpose };
            var lines = request.Lines.OrderBy(l => l.Id).Select(l => new CostLine
            {
                AccountCode = l.AccountCode, JobId = l.JobId, Description = l.Description, Quantity = l.Quantity, UnitPrice = l.UnitPrice, Net = l.Net, Vat = l.Vat, NetLkr = l.NetLkr, VatLkr = l.VatLkr
            }).ToList();
            return Save(user, input, request.ExchangeRate, lines, request);
        }

        private Bill Save(User user, BillInput input, decimal rate, List<CostLine> lines, PaymentRequest request)
        {
            var party = Party(_db, input.PartyId);
            var date = (input.Date ?? Clock.Now).Date;
            var due = (input.DueDate ?? date.AddDays(party.CreditDays)).Date;
            var number = (input.SupplierNumber ?? "").Trim();
            if (number.Length == 0 || number.Length > 40) { throw new BusinessException("Enter the supplier's bill number."); }
            if (due < date) { throw new BusinessException("The due date cannot be before the bill date."); }
            if ((input.Notes ?? "").Length > 255) { throw new BusinessException("The notes are too long."); }
            var branch = Branch(_db, user, input.BranchId);
            return _db.Together(() =>
            {
                var same = _db.Bills.Where(b => b.PartyId == party.Id && b.SupplierNumber == number && !b.IsVoid).Select(b => b.Number).FirstOrDefault();
                if (same != null) { throw new BusinessException("Bill " + number + " of " + party.Name + " is already entered as " + same + "."); }
                var bill = _db.Bills.Add(new Bill
                {
                    Number = Numbers.Next(_db, "BILL" + date.ToString("yy") + "-", 5), PartyId = party.Id, SupplierNumber = number, RequestId = request == null ? (int?)null : request.Id, BranchId = branch, PostedOn = date, DueOn = due,
                    Currency = input.Currency, ExchangeRate = rate, Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(), Net = lines.Sum(l => l.Net), Vat = lines.Sum(l => l.Vat), Total = lines.Sum(l => l.Net + l.Vat),
                    TotalLkr = lines.Sum(l => l.NetLkr + l.VatLkr), CreatedById = user.Id, CreatedAt = Clock.Now, Lines = lines
                });
                if (request != null) { request.Status = "Billed"; }
                _db.SaveChanges();
                _ledger.Post(user, date, "Bill", bill.Id, bill.Number, "Bill " + number + ", " + party.Name,
                    CostLines.Debits(_db, lines, party.Id).Concat(new[] { new JournalLine { AccountCode = Accounts.Payables, CustomerId = party.Id, Credit = bill.TotalLkr } }).ToList());
                _db.Audit(user.Id, "bill.add", bill.Number + ": " + party.Name + ", " + bill.Currency + " " + bill.Total.ToString("0.00"));
                return bill;
            });
        }

        public void Void(User user, int id, string reason)
        {
            UserLevels.Demand(user, Permission.EditPayables);
            reason = LedgerService.Reason(reason);
            _db.Together(() =>
            {
                var bill = _db.Bills.Include(b => b.Request).SingleOrDefault(b => b.Id == id);
                if (bill == null || bill.IsVoid) { throw new BusinessException("This bill is already void."); }
                if (bill.Settled > 0) { throw new BusinessException("This bill has payments. Void them first."); }
                bill.IsVoid = true;
                bill.VoidReason = reason;
                if (bill.Request != null) { bill.Request.Status = "Approved"; }
                _ledger.ReverseDocument(user, "Bill", bill.Id, reason);
                _db.Audit(user.Id, "bill.void", bill.Number + ": " + reason);
                return 0;
            });
        }
    }
}
