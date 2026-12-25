using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.SqlClient;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>The accounts that the system posts to by itself. They cannot be switched off.</summary>
    public static class Accounts
    {
        public const string CodCash = "1030", Receivables = "1200", StaffAdvances = "1210", InputVat = "1300", TaxWithheldFromUs = "1310",
            Payables = "2010", CodOwed = "2020", OutputVat = "2100", Sscl = "2110", TaxWithheldByUs = "2120", ExchangeGain = "4900";

        /// <summary>These must agree with the open documents, so nobody posts to them by hand.</summary>
        public static readonly string[] DocumentsOnly = { Receivables, StaffAdvances, Payables, CodOwed };
        public static readonly string[] Needed = { CodCash, Receivables, StaffAdvances, InputVat, TaxWithheldFromUs, Payables, CodOwed, OutputVat, Sscl, TaxWithheldByUs, ExchangeGain };
    }

    public class JournalLineInput
    {
        public string AccountCode { get; set; }
        public string JobNumber { get; set; }
        public string Details { get; set; }
        public decimal? Debit { get; set; }
        public decimal? Credit { get; set; }
    }

    public class LedgerPage
    {
        public Account Account { get; set; }
        /// <summary>Debits less credits before the first day.</summary>
        public decimal Opening { get; set; }
        public IList<JournalLine> Lines { get; set; }
    }

    public class LedgerService
    {
        private readonly EvokesExpressContext _db;

        public LedgerService(EvokesExpressContext db) { _db = db; }

        /// <summary>Refuses dates in the future and in closed periods.</summary>
        public void CheckDate(DateTime date)
        {
            if (date.Date > Clock.Now.Date) { throw new BusinessException("The date cannot be in the future."); }
            if (date.Year < 2000) { throw new BusinessException("Check the date."); }
            var locked = _db.Settings.BooksLockedTo;
            if (locked.HasValue && date.Date <= locked) { throw new BusinessException("The books are closed up to " + locked.Value.ToString("dd MMM yyyy") + ". Use a later date."); }
        }

        /// <summary>A reason that means something to the next reader.</summary>
        public static string Reason(string reason)
        {
            reason = (reason ?? "").Trim();
            if (reason.Count(char.IsLetter) < 5) { throw new BusinessException("Enter a real reason, such as \"Wrong customer\"."); }
            if (reason.Length > 150) { throw new BusinessException("Keep the reason under 150 letters."); }
            return reason;
        }

        /// <summary>Adds a journal for a document. The caller saves it in the same transaction as the document. Lines of zero are left out.</summary>
        public Journal Post(User user, DateTime date, string kind, int? documentId, string document, string details, IEnumerable<JournalLine> lines)
        {
            if (_db.Database.CurrentTransaction == null) { throw new InvalidOperationException("Post inside a transaction."); }
            CheckDate(date);
            var journal = new Journal
            {
                Number = Numbers.Next(_db, "JV" + date.ToString("yy") + "-", 6), PostedOn = date.Date, Kind = kind, DocumentId = documentId, Document = document,
                Details = details.Length > 255 ? details.Substring(0, 255) : details, CreatedById = user.Id, CreatedAt = Clock.Now
            };
            foreach (var line in lines.Where(l => l.Debit != l.Credit))
            {
                // A line can come in negative, for example a rounding difference. It then belongs on the other side.
                var net = line.Debit - line.Credit;
                line.Debit = net > 0 ? net : 0;
                line.Credit = net < 0 ? -net : 0;
                journal.Lines.Add(line);
            }
            if (journal.Lines.Count < 2 || journal.Lines.Sum(l => l.Debit) != journal.Lines.Sum(l => l.Credit)) { throw new InvalidOperationException("Journal for " + document + " does not balance."); }
            return _db.Journals.Add(journal);
        }

        /// <summary>Adds the opposite of a journal, dated today unless told otherwise. The caller saves it.</summary>
        public Journal Reverse(User user, int journalId, DateTime date, string reason)
        {
            reason = Reason(reason);
            var journal = _db.Journals.AsNoTracking().Include(j => j.Lines).Single(j => j.Id == journalId);
            if (journal.ReversesId.HasValue) { throw new BusinessException("A reversal cannot be reversed. Post the entry again instead."); }
            if (_db.Journals.Any(j => j.ReversesId == journalId)) { throw new BusinessException(journal.Number + " was already reversed."); }
            if (date.Date < journal.PostedOn) { throw new BusinessException("The reversal cannot be dated before the entry."); }
            var reversal = Post(user, date, journal.Kind, journal.DocumentId, journal.Document, "Reversal of " + journal.Number + ": " + reason, journal.Lines.Select(l => new JournalLine
            {
                AccountCode = l.AccountCode, Details = l.Details, CustomerId = l.CustomerId, UserId = l.UserId, JobId = l.JobId, Debit = l.Credit, Credit = l.Debit
            }));
            reversal.ReversesId = journalId;
            return reversal;
        }

        /// <summary>Reverses every journal of a document that is being voided, dated today.</summary>
        public void ReverseDocument(User user, string kind, int documentId, string reason)
        {
            var ids = _db.Journals.Where(j => j.Kind == kind && j.DocumentId == documentId && j.ReversesId == null && !_db.Journals.Any(r => r.ReversesId == j.Id)).OrderBy(j => j.Id).Select(j => j.Id).ToList();
            foreach (var id in ids) { Reverse(user, id, Clock.Now, reason); }
        }

        public Journal PostManual(User user, DateTime date, string details, string reference, IEnumerable<JournalLineInput> input)
        {
            UserLevels.Demand(user, Permission.PostJournals);
            details = (details ?? "").Trim();
            reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
            if (details.Length == 0 || details.Length > 200) { throw new BusinessException("Say what the journal is for, in up to 200 letters."); }
            if (reference != null && reference.Length > 40) { throw new BusinessException("The reference is too long."); }
            var lines = new List<JournalLine>();
            foreach (var l in input.Where(l => !string.IsNullOrEmpty(l.AccountCode) || l.Debit.HasValue || l.Credit.HasValue || !string.IsNullOrWhiteSpace(l.JobNumber) || !string.IsNullOrWhiteSpace(l.Details)))
            {
                var name = "Line " + (lines.Count + 1) + ": ";
                var account = _db.Accounts.AsNoTracking().SingleOrDefault(a => a.Code == l.AccountCode && a.IsActive);
                if (account == null) { throw new BusinessException(name + "choose an account."); }
                if (Accounts.DocumentsOnly.Contains(account.Code)) { throw new BusinessException(name + account.Name + " changes only through its documents, such as invoices, bills and receipts."); }
                decimal debit = l.Debit ?? 0, credit = l.Credit ?? 0;
                if ((debit == 0) == (credit == 0)) { throw new BusinessException(name + "enter a debit or a credit, not both."); }
                if (debit < 0 || credit < 0 || debit + credit > 99999999999m || decimal.Round(debit + credit, 2) != debit + credit) { throw new BusinessException(name + "enter the amount as rupees and cents above zero."); }
                if ((l.Details ?? "").Trim().Length > 150) { throw new BusinessException(name + "the details are too long."); }
                int? job = null;
                if (!string.IsNullOrWhiteSpace(l.JobNumber))
                {
                    var number = l.JobNumber.Trim();
                    job = _db.Jobs.Where(j => j.JobNumber == number).Select(j => (int?)j.Id).SingleOrDefault();
                    if (job == null) { throw new BusinessException(name + "job " + number + " was not found."); }
                }
                lines.Add(new JournalLine { AccountCode = account.Code, Details = string.IsNullOrWhiteSpace(l.Details) ? null : l.Details.Trim(), JobId = job, Debit = debit, Credit = credit });
            }
            decimal debits = lines.Sum(l => l.Debit), credits = lines.Sum(l => l.Credit);
            if (lines.Count < 2) { throw new BusinessException("A journal needs at least two lines."); }
            if (debits != credits) { throw new BusinessException("Debits are " + debits.ToString("N2") + " and credits are " + credits.ToString("N2") + ". They differ by " + Math.Abs(debits - credits).ToString("N2") + "."); }
            using (var transaction = _db.Database.BeginTransaction())
            {
                var journal = Post(user, date, "Manual", null, reference, details, lines);
                _db.Audit(user.Id, "journal.post", journal.Number + ": " + details + ", LKR " + debits.ToString("0.00"));
                _db.SaveChanges();
                transaction.Commit();
                return journal;
            }
        }

        public Journal ReverseManual(User user, int journalId, string reason)
        {
            UserLevels.Demand(user, Permission.PostJournals);
            var journal = _db.Journals.AsNoTracking().SingleOrDefault(j => j.Id == journalId);
            if (journal == null) { throw new BusinessException("Journal not found."); }
            if (journal.Kind != "Manual") { throw new BusinessException("This journal came from " + journal.Document + ". Void that document instead."); }
            using (var transaction = _db.Database.BeginTransaction())
            {
                try
                {
                    var reversal = Reverse(user, journalId, Clock.Now, reason);
                    _db.Audit(user.Id, "journal.reverse", journal.Number + ": " + reason.Trim());
                    _db.SaveChanges();
                    transaction.Commit();
                    return reversal;
                }
                catch (DbUpdateException error) when ((error.GetBaseException() as SqlException)?.Number == 2601) { throw new BusinessException(journal.Number + " was already reversed."); }
            }
        }

        /// <summary>The entries of one account. Income and expense start from zero each financial year.</summary>
        public LedgerPage Read(User user, string accountCode, DateTime from, DateTime to)
        {
            UserLevels.Demand(user, Permission.SeeAccounts);
            var account = _db.Accounts.AsNoTracking().SingleOrDefault(a => a.Code == accountCode);
            if (account == null) { throw new BusinessException("Choose an account."); }
            var lines = _db.JournalLines.AsNoTracking().Where(l => l.AccountCode == accountCode);
            var before = lines.Where(l => l.Journal.PostedOn < from);
            if (account.Type == "Income" || account.Type == "Expense")
            {
                var start = YearStart(from, _db.Settings.YearStartMonth);
                before = before.Where(l => l.Journal.PostedOn >= start);
            }
            return new LedgerPage
            {
                Account = account,
                Opening = before.Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0,
                Lines = lines.Include(l => l.Journal).Include(l => l.Customer).Include(l => l.User).Include(l => l.Job).Where(l => l.Journal.PostedOn >= from && l.Journal.PostedOn <= to)
                    .OrderBy(l => l.Journal.PostedOn).ThenBy(l => l.JournalId).ThenBy(l => l.Id).ToList()
            };
        }

        public static DateTime YearStart(DateTime date, int month)
        {
            return new DateTime(date.Month >= month ? date.Year : date.Year - 1, month, 1);
        }
    }
}
