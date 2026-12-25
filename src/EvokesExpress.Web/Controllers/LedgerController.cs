using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    /// <summary>The books: journals and the general ledger.</summary>
    public class LedgerController : BaseController
    {
        private const int MostShown = 500;

        [Needs(Permission.SeeAccounts)]
        public ActionResult Index(LedgerModel model)
        {
            model.Complete();
            model.Accounts = AccountChoices(false);
            if (!string.IsNullOrEmpty(model.Account))
            {
                try { model.Page = new LedgerService(Db).Read(CurrentUser, model.Account, model.From.Value, model.To.Value); }
                catch (BusinessException error) { ModelState.AddModelError("", error.Message); }
            }
            return View(model);
        }

        [Needs(Permission.SeeAccounts)]
        public ActionResult Export(LedgerModel model)
        {
            model.Complete();
            LedgerPage page;
            try { page = new LedgerService(Db).Read(CurrentUser, model.Account, model.From.Value, model.To.Value); }
            catch (BusinessException error) { return Message(400, "No file", error.Message); }
            var balance = page.Opening;
            var rows = new List<object[]> { new object[] { "Date", "Journal", "Document", "Details", "Who", "Job", "Debit", "Credit", "Balance" }, new object[] { model.From, "", "", "Balance brought forward", "", "", "", "", balance } };
            foreach (var l in page.Lines)
            {
                balance += l.Debit - l.Credit;
                rows.Add(new object[] { l.Journal.PostedOn, l.Journal.Number, l.Journal.Document, l.Details ?? l.Journal.Details, Who(l), l.Job == null ? "" : l.Job.JobNumber, l.Debit, l.Credit, balance });
            }
            return CsvFile(rows, "ledger-" + page.Account.Code);
        }

        [Needs(Permission.SeeAccounts)]
        public ActionResult Journals(JournalListModel model)
        {
            model.Complete();
            var found = Find(model).OrderByDescending(j => j.Id).Include(j => j.Lines).Take(MostShown + 1).ToList();
            model.IsCut = found.Count > MostShown;
            model.Journals = found.Take(MostShown).ToList();
            var ids = model.Journals.Select(j => j.Id).ToList();
            model.Reversed = new HashSet<int>(Db.Journals.Where(j => j.ReversesId != null && ids.Contains(j.ReversesId.Value)).Select(j => j.ReversesId.Value));
            return View(model);
        }

        [Needs(Permission.SeeAccounts)]
        public ActionResult ExportJournals(JournalListModel model)
        {
            model.Complete();
            var ids = Find(model).Select(j => j.Id);
            var rows = new List<object[]> { new object[] { "Journal", "Date", "Document", "Account", "Account name", "Details", "Who", "Job", "Debit", "Credit" } };
            rows.AddRange(Db.JournalLines.AsNoTracking().Include(l => l.Journal).Include(l => l.Account).Include(l => l.Customer).Include(l => l.User).Include(l => l.Job).Where(l => ids.Contains(l.JournalId)).OrderBy(l => l.Id).ToList()
                .Select(l => new object[] { l.Journal.Number, l.Journal.PostedOn, l.Journal.Document, l.AccountCode, l.Account.Name, l.Details ?? l.Journal.Details, Who(l), l.Job == null ? "" : l.Job.JobNumber, l.Debit, l.Credit }));
            return CsvFile(rows, "journals");
        }

        [Needs(Permission.SeeAccounts)]
        public ActionResult Journal(int id)
        {
            var journal = Db.Journals.AsNoTracking().Include(j => j.CreatedBy).Include(j => j.Reverses).Include(j => j.Lines.Select(l => l.Account)).Include(j => j.Lines.Select(l => l.Customer))
                .Include(j => j.Lines.Select(l => l.User)).Include(j => j.Lines.Select(l => l.Job)).SingleOrDefault(j => j.Id == id);
            if (journal == null) { return HttpNotFound(); }
            ViewBag.ReversedBy = Db.Journals.AsNoTracking().SingleOrDefault(j => j.ReversesId == id);
            return View(journal);
        }

        [Needs(Permission.PostJournals)]
        public ActionResult NewJournal() { return NewView(new JournalModel { Date = Clock.Now.Date }); }

        [HttpPost, Needs(Permission.PostJournals)]
        public ActionResult NewJournal(JournalModel model, string more)
        {
            model.Lines = model.Lines ?? new List<JournalLineInput>();
            if (more != null)
            {
                ModelState.Clear();
                for (var i = 0; i < 6; i++) { model.Lines.Add(new JournalLineInput()); }
                return NewView(model);
            }
            if (!ModelState.IsValid) { return NewView(model); }
            try
            {
                var journal = new LedgerService(Db).PostManual(CurrentUser, model.Date.Value, model.Details, model.Reference, model.Lines);
                TempData["Notice"] = "Posted.";
                return RedirectToAction("Journal", new { id = journal.Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return NewView(model);
            }
        }

        [HttpPost, Needs(Permission.PostJournals)]
        public ActionResult Reverse(int id, string reason)
        {
            try
            {
                var reversal = new LedgerService(Db).ReverseManual(CurrentUser, id, reason);
                TempData["Notice"] = "Reversed.";
                return RedirectToAction("Journal", new { id = reversal.Id });
            }
            catch (BusinessException error) { return Message(400, "Not reversed", error.Message); }
        }

        private ActionResult NewView(JournalModel model)
        {
            while (model.Lines.Count < 6) { model.Lines.Add(new JournalLineInput()); }
            model.Accounts = AccountChoices(true);
            return View("NewJournal", model);
        }

        private IQueryable<Journal> Find(JournalListModel model)
        {
            var journals = Db.Journals.AsNoTracking().Where(j => j.PostedOn >= model.From && j.PostedOn <= model.To);
            var text = (model.Search ?? "").Trim();
            return text.Length == 0 ? journals : journals.Where(j => j.Number.Contains(text) || j.Document.Contains(text) || j.Details.Contains(text));
        }

        private static string Who(JournalLine line) { return line.Customer != null ? line.Customer.Name : line.User != null ? line.User.FullName : ""; }

        private List<SelectListItem> AccountChoices(bool manual)
        {
            return Db.Accounts.AsNoTracking().Where(a => !manual || (a.IsActive && !Accounts.DocumentsOnly.Contains(a.Code))).OrderBy(a => a.Code).ToList()
                .Select(a => new SelectListItem { Value = a.Code, Text = a.Code + " " + a.Name }).ToList();
        }
    }
}
