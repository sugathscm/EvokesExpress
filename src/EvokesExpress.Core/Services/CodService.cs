using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>Cash on delivery. The money is never income: it is owed to the customer until it is paid over.</summary>
    public class CodService
    {
        private readonly EvokesExpressContext _db;
        private readonly LedgerService _ledger;

        public CodService(EvokesExpressContext db)
        {
            _db = db;
            _ledger = new LedgerService(db);
        }

        /// <summary>Delivered jobs whose cash was not handed in yet.</summary>
        public IQueryable<Job> ToCollect()
        {
            return _db.Jobs.Where(j => j.CodAmount > 0 && j.StatusCode == "DELIVERED" && !_db.CodCollections.Any(c => c.JobId == j.Id && !c.IsVoid));
        }

        /// <summary>Cash handed in but not paid over yet.</summary>
        public IQueryable<CodCollection> ToRemit() { return _db.CodCollections.Where(c => !c.IsVoid && c.RemittanceId == null); }

        public void Collect(User user, ICollection<int> jobIds, DateTime date)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            _db.Together(() =>
            {
                var jobs = ToCollect().Where(j => jobIds.Contains(j.Id)).ToList();
                if (jobs.Count == 0) { throw new BusinessException("Tick at least one job."); }
                if (jobs.Count != jobIds.Distinct().Count()) { throw new BusinessException("One of these jobs was just recorded or changed. Open the page again."); }
                foreach (var job in jobs)
                {
                    var cash = _db.CodCollections.Add(new CodCollection { JobId = job.Id, PartyId = job.CustomerId, PostedOn = date.Date, Amount = job.CodAmount, CreatedById = user.Id, CreatedAt = Clock.Now });
                    _db.SaveChanges();
                    _ledger.Post(user, date, "CodCash", cash.Id, job.JobNumber, "COD collected, " + job.JobNumber, new[]
                    {
                        new JournalLine { AccountCode = Accounts.CodCash, CustomerId = job.CustomerId, JobId = job.Id, Debit = cash.Amount },
                        new JournalLine { AccountCode = Accounts.CodOwed, CustomerId = job.CustomerId, JobId = job.Id, Credit = cash.Amount }
                    });
                    _db.Audit(user.Id, "cod.collect", job.JobNumber + ": LKR " + cash.Amount.ToString("0.00"));
                }
                return 0;
            });
        }

        public void UndoCollect(User user, int collectionId, string reason)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            reason = LedgerService.Reason(reason);
            _db.Together(() =>
            {
                var cash = _db.CodCollections.Include(c => c.Job).SingleOrDefault(c => c.Id == collectionId && !c.IsVoid);
                if (cash == null) { throw new BusinessException("This was already undone."); }
                if (cash.RemittanceId.HasValue) { throw new BusinessException("The cash was already paid over. Void that payment first."); }
                cash.IsVoid = true;
                _ledger.ReverseDocument(user, "CodCash", cash.Id, reason);
                _db.Audit(user.Id, "cod.undo", cash.Job.JobNumber + ": " + reason);
                return 0;
            });
        }

        public CodRemittance Remit(User user, int partyId, ICollection<int> collectionIds, DateTime date, string accountCode, string reference)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            if (!_db.Accounts.Any(a => a.Code == accountCode && a.IsActive && a.IsCashOrBank)) { throw new BusinessException("Choose a cash or bank account."); }
            if ((reference ?? "").Length > 60) { throw new BusinessException("The reference is too long."); }
            return _db.Together(() =>
            {
                var cash = ToRemit().Include(c => c.Job).Where(c => collectionIds.Contains(c.Id) && c.PartyId == partyId).ToList();
                if (cash.Count == 0) { throw new BusinessException("Tick at least one job."); }
                if (cash.Count != collectionIds.Distinct().Count()) { throw new BusinessException("One of these was just paid over or changed. Open the page again."); }
                if (cash.Any(c => c.PostedOn > date.Date)) { throw new BusinessException("The date cannot be before the cash was collected."); }
                var remittance = _db.CodRemittances.Add(new CodRemittance
                {
                    Number = Numbers.Next(_db, "COD" + date.ToString("yy") + "-", 5), PartyId = partyId, PostedOn = date.Date, Amount = cash.Sum(c => c.Amount), AccountCode = accountCode,
                    Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(), CreatedById = user.Id, CreatedAt = Clock.Now
                });
                _db.SaveChanges();
                foreach (var c in cash) { c.RemittanceId = remittance.Id; }
                _ledger.Post(user, date, "CodPaid", remittance.Id, remittance.Number, "COD paid over, " + remittance.Number,
                    cash.Select(c => new JournalLine { AccountCode = Accounts.CodOwed, CustomerId = partyId, JobId = c.JobId, Debit = c.Amount })
                    .Concat(new[] { new JournalLine { AccountCode = accountCode, CustomerId = partyId, Credit = remittance.Amount } }));
                _db.Audit(user.Id, "cod.remit", remittance.Number + ": LKR " + remittance.Amount.ToString("0.00"));
                return remittance;
            });
        }

        public void VoidRemittance(User user, int remittanceId, string reason)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            reason = LedgerService.Reason(reason);
            _db.Together(() =>
            {
                var remittance = _db.CodRemittances.SingleOrDefault(r => r.Id == remittanceId && !r.IsVoid);
                if (remittance == null) { throw new BusinessException("This payment is already void."); }
                remittance.IsVoid = true;
                remittance.VoidReason = reason;
                foreach (var c in _db.CodCollections.Where(c => c.RemittanceId == remittanceId)) { c.RemittanceId = null; }
                _ledger.ReverseDocument(user, "CodPaid", remittanceId, reason);
                _db.Audit(user.Id, "cod.void", remittance.Number + ": " + reason);
                return 0;
            });
        }
    }
}
