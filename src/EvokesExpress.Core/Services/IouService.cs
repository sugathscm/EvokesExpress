using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class IouInput
    {
        public int HolderId { get; set; }
        public decimal Amount { get; set; }
        public string Purpose { get; set; }
        public string JobNumber { get; set; }
        public DateTime? SettleBy { get; set; }
    }

    /// <summary>Cash advances: ask, approve, hand out, then settle with bills or by returning the cash.</summary>
    public class IouService
    {
        private readonly EvokesExpressContext _db;
        private readonly LedgerService _ledger;

        public IouService(EvokesExpressContext db)
        {
            _db = db;
            _ledger = new LedgerService(db);
        }

        /// <summary>Everyone's, or only those the person asked for or holds.</summary>
        public IQueryable<Iou> For(User user)
        {
            if (UserLevels.Can(user, Permission.SeeAllRequests)) { return _db.Ious; }
            UserLevels.Demand(user, Permission.RequestMoney);
            return _db.Ious.Where(i => i.RequestedById == user.Id || i.HolderId == user.Id);
        }

        public Iou Request(User user, IouInput input)
        {
            UserLevels.Demand(user, Permission.RequestMoney);
            var purpose = (input.Purpose ?? "").Trim();
            if (!_db.Users.Any(u => u.Id == input.HolderId && u.IsActive)) { throw new BusinessException("Choose who receives the cash."); }
            if (input.Amount <= 0 || input.Amount > 99999999999m || decimal.Round(input.Amount, 2) != input.Amount) { throw new BusinessException("Enter the amount above zero, such as 2500.00."); }
            if (purpose.Length < 3 || purpose.Length > 150) { throw new BusinessException("Say what the cash is for, in up to 150 letters."); }
            if (input.SettleBy == null || input.SettleBy < Clock.Now.Date || input.SettleBy > Clock.Now.AddYears(1)) { throw new BusinessException("Enter the day the bills will be handed in, today or later."); }
            var job = CostLines.JobId(_db, input.JobNumber);
            return _db.Together(() =>
            {
                var iou = _db.Ious.Add(new Iou
                {
                    Number = Numbers.Next(_db, "IOU" + Clock.Now.ToString("yy") + "-", 5), HolderId = input.HolderId, Amount = input.Amount, Purpose = purpose, JobId = job, SettleBy = input.SettleBy.Value.Date,
                    Status = "Waiting", RequestedById = user.Id, RequestedAt = Clock.Now
                });
                _db.Audit(user.Id, "iou.request", iou.Number + ": LKR " + iou.Amount.ToString("0.00") + ", " + purpose);
                return iou;
            });
        }

        public void Decide(User user, int id, bool approve, string note)
        {
            Change(user, id, "Waiting", iou =>
            {
                UserLevels.DemandApproval(user, iou.Amount, iou.RequestedById, iou.HolderId);
                iou.DecisionNote = approve ? RequestService.Note(note) : LedgerService.Reason(note);
                iou.Status = approve ? "Approved" : "Rejected";
                iou.DecidedById = user.Id;
                iou.DecidedAt = Clock.Now;
                _db.Audit(user.Id, approve ? "iou.approve" : "iou.reject", iou.Number + ": LKR " + iou.Amount.ToString("0.00"));
            });
        }

        /// <summary>Drops a request before the cash is handed out.</summary>
        public void Cancel(User user, int id)
        {
            Change(user, id, null, iou =>
            {
                if (iou.Status != "Waiting" && iou.Status != "Approved") { throw new BusinessException("Only a request that is not paid out yet can be cancelled."); }
                if (iou.RequestedById != user.Id) { UserLevels.Demand(user, Permission.PayRequests); }
                iou.Status = "Cancelled";
                _db.Audit(user.Id, "iou.cancel", iou.Number);
            });
        }

        public void Issue(User user, int id, DateTime date, string accountCode)
        {
            UserLevels.Demand(user, Permission.PayRequests);
            CostLines.DemandCash(_db, accountCode);
            Change(user, id, "Approved", iou =>
            {
                iou.Status = "Issued";
                iou.IssuedOn = date.Date;
                iou.IssuedFrom = accountCode;
                _ledger.Post(user, date, "Iou", iou.Id, iou.Number, "Cash advance " + iou.Number + ", " + iou.Purpose, new[]
                {
                    new JournalLine { AccountCode = Accounts.StaffAdvances, UserId = iou.HolderId, JobId = iou.JobId, Debit = iou.Amount },
                    new JournalLine { AccountCode = accountCode, UserId = iou.HolderId, Credit = iou.Amount }
                });
                _db.Audit(user.Id, "iou.issue", iou.Number + ": LKR " + iou.Amount.ToString("0.00"));
            });
        }

        /// <summary>Records bills, returned cash, or both. If the bills come to more than the balance, the rest is paid back to the holder.</summary>
        public IouSettlement Settle(User user, int id, DateTime date, IEnumerable<CostLineInput> input, decimal returned, string accountCode)
        {
            UserLevels.Demand(user, Permission.PayRequests);
            if (returned < 0 || decimal.Round(returned, 2) != returned) { throw new BusinessException("Enter the cash returned as an amount."); }
            var lines = CostLines.Build(_db, input, 1);
            var bills = lines.Sum(l => l.Net + l.Vat);
            if (bills + returned == 0) { throw new BusinessException("Enter a bill or the cash returned."); }
            IouSettlement settlement = null;
            Change(user, id, "Issued", iou =>
            {
                if (iou.HolderId == user.Id) { throw new BusinessException("Someone else must settle your own advance."); }
                if (date.Date < iou.IssuedOn) { throw new BusinessException("The date cannot be before the cash was handed out."); }
                if (returned > 0 && bills + returned > iou.Balance) { throw new BusinessException("The bills and cash come to more than the balance of LKR " + iou.Balance.ToString("N2") + "."); }
                var back = bills > iou.Balance ? iou.Balance - bills : returned;
                if (back != 0) { CostLines.DemandCash(_db, accountCode); }
                settlement = _db.IouSettlements.Add(new IouSettlement { IouId = iou.Id, PostedOn = date.Date, Bills = bills, Returned = back, AccountCode = back == 0 ? null : accountCode, CreatedById = user.Id, CreatedAt = Clock.Now, Lines = lines });
                iou.Settled += bills + back;
                if (iou.Settled == iou.Amount) { iou.Status = "Settled"; }
                _db.SaveChanges();
                var entries = CostLines.Debits(_db, lines, null).ToList();
                if (back != 0) { entries.Add(new JournalLine { AccountCode = accountCode, UserId = iou.HolderId, Debit = back > 0 ? back : 0, Credit = back < 0 ? -back : 0 }); }
                entries.Add(new JournalLine { AccountCode = Accounts.StaffAdvances, UserId = iou.HolderId, JobId = iou.JobId, Credit = bills + back });
                _ledger.Post(user, date, "IouBills", settlement.Id, iou.Number, "Settled " + iou.Number + ", " + iou.Purpose, entries);
                _db.Audit(user.Id, "iou.settle", iou.Number + ": bills " + bills.ToString("0.00") + ", cash " + back.ToString("0.00"));
            });
            return settlement;
        }

        public void VoidSettlement(User user, int settlementId, string reason)
        {
            UserLevels.Demand(user, Permission.PayRequests);
            reason = LedgerService.Reason(reason);
            _db.Together(() =>
            {
                var settlement = _db.IouSettlements.Include(s => s.Iou).SingleOrDefault(s => s.Id == settlementId && !s.IsVoid);
                if (settlement == null) { throw new BusinessException("This settlement is already void."); }
                if (settlement.Iou.HolderId == user.Id) { throw new BusinessException("Someone else must change your own advance."); }
                settlement.IsVoid = true;
                settlement.VoidReason = reason;
                settlement.Iou.Settled -= settlement.Bills + settlement.Returned;
                settlement.Iou.Status = "Issued";
                _ledger.ReverseDocument(user, "IouBills", settlement.Id, reason);
                _db.Audit(user.Id, "iou.void", settlement.Iou.Number + ": " + reason);
                return 0;
            });
        }

        private void Change(User user, int id, string needed, Action<Iou> change)
        {
            _db.Together(() =>
            {
                var iou = For(user).SingleOrDefault(i => i.Id == id);
                if (iou == null) { throw new BusinessException("Request not found."); }
                if (needed != null && iou.Status != needed) { throw new BusinessException(iou.Number + " is now " + iou.Status.ToLowerInvariant() + ". Open the page again."); }
                change(iou);
                return 0;
            });
        }
    }
}
