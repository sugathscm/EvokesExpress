using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class RequestInput
    {
        public bool IsPurchase { get; set; }
        /// <summary>A supplier or agent, or nobody when <see cref="PayTo"/> names a one-off payee.</summary>
        public int? PartyId { get; set; }
        public string PayTo { get; set; }
        public string Purpose { get; set; }
        public DateTime? NeededBy { get; set; }
        public string Currency { get; set; }
        public decimal? ExchangeRate { get; set; }
        public int? BranchId { get; set; }
    }

    /// <summary>Payment and purchase requests. Once approved, they are paid at once or turned into a supplier bill.</summary>
    public class RequestService
    {
        private readonly EvokesExpressContext _db;
        private readonly LedgerService _ledger;

        public RequestService(EvokesExpressContext db)
        {
            _db = db;
            _ledger = new LedgerService(db);
        }

        public IQueryable<PaymentRequest> For(User user)
        {
            if (UserLevels.Can(user, Permission.SeeAllRequests)) { return _db.PaymentRequests; }
            UserLevels.Demand(user, Permission.RequestMoney);
            return _db.PaymentRequests.Where(r => r.RequestedById == user.Id);
        }

        public PaymentRequest Add(User user, RequestInput input, IEnumerable<CostLineInput> lines)
        {
            UserLevels.Demand(user, Permission.RequestMoney);
            string purpose = (input.Purpose ?? "").Trim(), payTo = (input.PayTo ?? "").Trim();
            if (purpose.Length < 3 || purpose.Length > 150) { throw new BusinessException("Say what it is for, in up to 150 letters."); }
            if (input.PartyId.HasValue)
            {
                if (payTo.Length > 0) { throw new BusinessException("Choose a supplier or type a payee, not both."); }
                payTo = BillService.Party(_db, input.PartyId.Value).Name;
            }
            if (payTo.Length < 2 || payTo.Length > 150) { throw new BusinessException("Choose a supplier, or type who to pay."); }
            if (input.NeededBy < Clock.Now.Date) { throw new BusinessException("The day it is needed cannot be in the past."); }
            var rate = ChargeService.Rate(_db, input.Currency, input.ExchangeRate);
            var built = CostLines.Build(_db, lines, rate);
            if (built.Count == 0) { throw new BusinessException("Enter at least one line."); }
            var branch = BillService.Branch(_db, user, input.BranchId);
            return _db.Together(() =>
            {
                var request = _db.PaymentRequests.Add(new PaymentRequest
                {
                    Number = Numbers.Next(_db, "PR" + Clock.Now.ToString("yy") + "-", 5), IsPurchase = input.IsPurchase, PartyId = input.PartyId, PayTo = payTo, Purpose = purpose, NeededBy = input.NeededBy,
                    Currency = input.Currency, ExchangeRate = rate, BranchId = branch, Net = built.Sum(l => l.Net), Vat = built.Sum(l => l.Vat), Total = built.Sum(l => l.Net + l.Vat), TotalLkr = built.Sum(l => l.NetLkr + l.VatLkr),
                    Status = "Waiting", RequestedById = user.Id, RequestedAt = Clock.Now, Lines = built
                });
                _db.Audit(user.Id, "request.add", request.Number + ": " + payTo + ", " + request.Currency + " " + request.Total.ToString("0.00"));
                return request;
            });
        }

        public void Decide(User user, int id, bool approve, string note)
        {
            Change(user, id, "Waiting", request =>
            {
                UserLevels.DemandApproval(user, request.TotalLkr, request.RequestedById);
                request.DecisionNote = approve ? Note(note) : LedgerService.Reason(note);
                request.Status = approve ? "Approved" : "Rejected";
                request.DecidedById = user.Id;
                request.DecidedAt = Clock.Now;
                _db.Audit(user.Id, approve ? "request.approve" : "request.reject", request.Number + ": " + request.Currency + " " + request.Total.ToString("0.00"));
            });
        }

        public void Cancel(User user, int id)
        {
            Change(user, id, null, request =>
            {
                if (request.Status != "Waiting" && request.Status != "Approved") { throw new BusinessException("Only a request that is not paid yet can be cancelled."); }
                if (request.RequestedById != user.Id) { UserLevels.Demand(user, Permission.PayRequests); }
                request.Status = "Cancelled";
                _db.Audit(user.Id, "request.cancel", request.Number);
            });
        }

        /// <summary>Pays an approved request without a supplier bill.</summary>
        public void Pay(User user, int id, DateTime date, string accountCode, string reference)
        {
            UserLevels.Demand(user, Permission.PayRequests);
            CostLines.DemandCash(_db, accountCode);
            reference = (reference ?? "").Trim();
            if (reference.Length > 60) { throw new BusinessException("The reference is too long."); }
            Change(user, id, "Approved", request =>
            {
                request.Status = "Paid";
                request.PaidOn = date.Date;
                request.PaidFrom = accountCode;
                request.PaidReference = reference.Length == 0 ? null : reference;
                _ledger.Post(user, date, "Request", request.Id, request.Number, "Paid " + request.Number + ", " + request.PayTo + ", " + request.Purpose,
                    CostLines.Debits(_db, request.Lines, request.PartyId).Concat(new[] { new JournalLine { AccountCode = accountCode, CustomerId = request.PartyId, Credit = request.TotalLkr } }).ToList());
                _db.Audit(user.Id, "request.pay", request.Number + ": " + request.Currency + " " + request.Total.ToString("0.00"));
            });
        }

        /// <summary>Takes back a payment that was recorded by mistake. The request is approved again.</summary>
        public void UndoPay(User user, int id, string reason)
        {
            UserLevels.Demand(user, Permission.PayRequests);
            reason = LedgerService.Reason(reason);
            Change(user, id, "Paid", request =>
            {
                request.Status = "Approved";
                request.PaidOn = null;
                request.PaidFrom = null;
                request.PaidReference = null;
                _ledger.ReverseDocument(user, "Request", request.Id, reason);
                _db.Audit(user.Id, "request.undo", request.Number + ": " + reason);
            });
        }

        internal static string Note(string note)
        {
            note = (note ?? "").Trim();
            if (note.Length > 150) { throw new BusinessException("Keep the note under 150 letters."); }
            return note.Length == 0 ? null : note;
        }

        private void Change(User user, int id, string needed, Action<PaymentRequest> change)
        {
            _db.Together(() =>
            {
                var request = For(user).Include(r => r.Lines).SingleOrDefault(r => r.Id == id);
                if (request == null) { throw new BusinessException("Request not found."); }
                if (needed != null && request.Status != needed) { throw new BusinessException(request.Number + " is now " + request.Status.ToLowerInvariant() + ". Open the page again."); }
                change(request);
                return 0;
            });
        }
    }
}
