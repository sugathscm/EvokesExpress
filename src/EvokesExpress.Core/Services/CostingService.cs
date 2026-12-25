using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class EstimateInput
    {
        public string Cost { get; set; }
        public string Description { get; set; }
        public int? PartyId { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; }
        public decimal? ExchangeRate { get; set; }
    }

    /// <summary>What a job earned and cost, in rupees before tax.</summary>
    public class JobCostRow
    {
        public int JobId { get; set; }
        public string JobNumber { get; set; }
        public DateTime JobDate { get; set; }
        public string Customer { get; set; }
        public decimal Kg { get; set; }
        /// <summary>All charges, billed or not.</summary>
        public decimal ExpectedIncome { get; set; }
        public decimal NotBilled { get; set; }
        public decimal ExpectedCost { get; set; }
        /// <summary>From the ledger.</summary>
        public decimal Income { get; set; }
        /// <summary>From the ledger.</summary>
        public decimal Cost { get; set; }
        public decimal Profit { get { return Income - Cost; } }

        /// <summary>Profit as a percentage of income, or null without income.</summary>
        public static decimal? Margin(decimal income, decimal cost) { return income > 0 ? (income - cost) * 100 / income : (decimal?)null; }
    }

    public class CostingService
    {
        private readonly EvokesExpressContext _db;

        public CostingService(EvokesExpressContext db) { _db = db; }

        public IList<JobCostRow> Rows(User user, IQueryable<Job> jobs)
        {
            UserLevels.Demand(user, Permission.SeeCosting);
            var rows = jobs.OrderBy(j => j.JobDate).ThenBy(j => j.Id).Select(j => new JobCostRow
            {
                JobId = j.Id, JobNumber = j.JobNumber, JobDate = j.JobDate, Customer = j.Customer.Name, Kg = j.ChargeableKg,
                ExpectedIncome = _db.JobCharges.Where(c => c.JobId == j.Id && c.VatTreatment != "Outside").Sum(c => (decimal?)(c.Amount * c.ExchangeRate)) ?? 0,
                NotBilled = _db.JobCharges.Where(c => c.JobId == j.Id && c.InvoiceId == null).Sum(c => (decimal?)(c.Amount * c.ExchangeRate)) ?? 0,
                ExpectedCost = _db.JobEstimates.Where(e => e.JobId == j.Id && e.Account.Type == "Expense").Sum(e => (decimal?)e.AmountLkr) ?? 0,
                Income = _db.JournalLines.Where(l => l.JobId == j.Id && l.Account.Type == "Income").Sum(l => (decimal?)(l.Credit - l.Debit)) ?? 0,
                Cost = _db.JournalLines.Where(l => l.JobId == j.Id && l.Account.Type == "Expense").Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0
            }).ToList();
            foreach (var r in rows)
            {
                r.ExpectedIncome = PriceService.Money(r.ExpectedIncome);
                r.NotBilled = PriceService.Money(r.NotBilled);
            }
            return rows;
        }

        public IList<JobEstimate> Estimates(int jobId) { return _db.JobEstimates.AsNoTracking().Include(e => e.Party).Where(e => e.JobId == jobId).OrderBy(e => e.Id).ToList(); }

        /// <summary>The cost entries of a job in the ledger, with reversals.</summary>
        public IList<JournalLine> Actual(int jobId)
        {
            return _db.JournalLines.AsNoTracking().Include(l => l.Journal).Include(l => l.Account).Where(l => l.JobId == jobId && l.Account.Type == "Expense").OrderBy(l => l.Id).ToList();
        }

        public void AddEstimate(User user, int jobId, EstimateInput input)
        {
            var job = Editable(user, jobId);
            var cost = CostLines.Choices(_db).SingleOrDefault(c => c.Key == input.Cost);
            if (cost == null) { throw new BusinessException("Choose a cost."); }
            if (input.PartyId.HasValue) { BillService.Party(_db, input.PartyId.Value); }
            if (input.Amount <= 0 || input.Amount > 99999999999m || decimal.Round(input.Amount, 2) != input.Amount) { throw new BusinessException("Enter the amount above zero, such as 2500.00."); }
            var description = string.IsNullOrWhiteSpace(input.Description) ? cost.Name : input.Description.Trim();
            if (description.Length > 150) { throw new BusinessException("The description is too long."); }
            var rate = ChargeService.Rate(_db, input.Currency, input.ExchangeRate);
            _db.JobEstimates.Add(new JobEstimate
            {
                JobId = job.Id, AccountCode = cost.AccountCode, PartyId = input.PartyId, Description = description, Currency = input.Currency, ExchangeRate = rate, Amount = input.Amount,
                AmountLkr = PriceService.Money(input.Amount * rate), CreatedById = user.Id, CreatedAt = Clock.Now
            });
            _db.Audit(user.Id, "estimate.add", job.JobNumber + ": " + description + ", " + input.Currency + " " + input.Amount.ToString("0.00"));
            _db.SaveChanges();
        }

        public void RemoveEstimate(User user, int jobId, int estimateId)
        {
            var job = Editable(user, jobId);
            var estimate = _db.JobEstimates.SingleOrDefault(e => e.Id == estimateId && e.JobId == jobId);
            if (estimate == null) { throw new BusinessException("This estimate was already removed."); }
            _db.JobEstimates.Remove(estimate);
            _db.Audit(user.Id, "estimate.remove", job.JobNumber + ": " + estimate.Description + ", " + estimate.Currency + " " + estimate.Amount.ToString("0.00"));
            _db.SaveChanges();
        }

        private Job Editable(User user, int jobId)
        {
            UserLevels.Demand(user, Permission.SeeCosting);
            UserLevels.Demand(user, Permission.EditCharges);
            var job = new JobService(_db).VisibleTo(user).SingleOrDefault(j => j.Id == jobId);
            if (job == null) { throw new BusinessException("Job not found."); }
            return job;
        }
    }
}
