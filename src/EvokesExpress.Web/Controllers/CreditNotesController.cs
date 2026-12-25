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
    public class CreditNotesController : BaseController
    {
        [Needs(Permission.SeeBilling)]
        public ActionResult Index(CreditNoteListModel model)
        {
            var found = Find(model).OrderByDescending(n => n.Id).Take(DocumentListModel.MostShown + 1).ToList();
            model.IsCut = found.Count > DocumentListModel.MostShown;
            model.Rows = found.Take(DocumentListModel.MostShown).ToList();
            return View(model);
        }

        [Needs(Permission.SeeBilling)]
        public ActionResult Export(CreditNoteListModel model)
        {
            var rows = new List<object[]> { new object[] { "Credit note", "Date", "Invoice", "Customer", "Reason", "Currency", "Net", "SSCL", "VAT", "Total", "Total LKR", "State" } };
            rows.AddRange(Find(model).OrderBy(n => n.Id).ToList().Select(n => new object[] { n.Number, n.PostedOn, n.Invoice.Number, n.Invoice.PartyName, n.Reason, n.Invoice.Currency, n.Net, n.Sscl, n.Vat, n.Total, n.TotalLkr, n.IsVoid ? "Void" : "" }));
            return CsvFile(rows, "credit-notes");
        }

        [Needs(Permission.SeeBilling)]
        public ActionResult Details(int id)
        {
            var note = Load(id);
            return note == null ? (ActionResult)HttpNotFound() : View(note);
        }

        [Needs(Permission.SeeBilling)]
        public ActionResult Print(int id)
        {
            var note = Load(id);
            return note == null ? (ActionResult)HttpNotFound() : View(note);
        }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult Void(int id, string reason)
        {
            return Try(() =>
            {
                new BillingService(Db).VoidCredit(CurrentUser, id, reason);
                TempData["Notice"] = "Voided.";
                return RedirectToAction("Details", new { id });
            });
        }

        private CreditNote Load(int id)
        {
            return Db.CreditNotes.AsNoTracking().Include(n => n.Invoice).Include(n => n.CreatedBy).Include(n => n.Lines.Select(l => l.InvoiceLine)).SingleOrDefault(n => n.Id == id);
        }

        private IQueryable<CreditNote> Find(CreditNoteListModel model)
        {
            IQueryable<CreditNote> found = Db.CreditNotes.AsNoTracking().Include(n => n.Invoice);
            var text = (model.Search ?? "").Trim();
            if (text.Length > 0) { found = found.Where(n => n.Number.Contains(text) || n.Invoice.Number.Contains(text) || n.Invoice.PartyName.Contains(text)); }
            if (model.From.HasValue) { found = found.Where(n => n.PostedOn >= model.From); }
            if (model.To.HasValue) { found = found.Where(n => n.PostedOn <= model.To); }
            return found;
        }
    }
}
