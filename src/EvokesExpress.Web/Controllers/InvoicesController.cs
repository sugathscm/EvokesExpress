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
    public class InvoicesController : BaseController
    {
        [Needs(Permission.SeeBilling)]
        public ActionResult Index(InvoiceListModel model)
        {
            var found = Find(model).OrderByDescending(i => i.Id).Take(DocumentListModel.MostShown + 1).ToList();
            model.IsCut = found.Count > DocumentListModel.MostShown;
            model.Rows = found.Take(DocumentListModel.MostShown).ToList();
            return View(model);
        }

        [Needs(Permission.SeeBilling)]
        public ActionResult Export(InvoiceListModel model)
        {
            var rows = new List<object[]> { new object[] { "Invoice", "Type", "Date", "Due", "Customer", "TIN", "Currency", "Rate", "Net", "SSCL", "VAT", "Total", "Unpaid", "Total LKR", "State" } };
            rows.AddRange(Find(model).OrderBy(i => i.Id).ToList().Select(i => new object[] { i.Number, i.IsTaxInvoice ? "Tax invoice" : "Invoice", i.PostedOn, i.DueOn, i.PartyName, i.PartyTin, i.Currency, i.ExchangeRate,
                i.Net, i.Sscl, i.Vat, i.Total, i.IsVoid ? 0 : i.Total - i.Settled, i.TotalLkr, BillingService.State(i) }));
            return CsvFile(rows, "invoices");
        }

        [Needs(Permission.SeeBilling)]
        public ActionResult Unbilled() { return View(FindUnbilled()); }

        [Needs(Permission.SeeBilling)]
        public ActionResult ExportUnbilled()
        {
            var rows = new List<object[]> { new object[] { "Customer", "Jobs", "Oldest job", "Not billed LKR" } };
            rows.AddRange(FindUnbilled().Select(r => new object[] { r.Name, r.Jobs, r.Oldest, r.AmountLkr }));
            return CsvFile(rows, "unbilled");
        }

        /// <param name="jobId">Ticks only this job's charges at first.</param>
        [Needs(Permission.EditBilling)]
        public ActionResult Bill(int id, int? jobId)
        {
            var model = new InvoiceFormModel();
            model.Input.PartyId = id;
            model.Charges = Charges(id);
            model.Ticked = model.Charges.Where(c => jobId == null || c.JobId == jobId).Select(c => c.Id).ToList();
            return FormView("Bill", model, true);
        }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult Bill(int id, InvoiceFormModel model)
        {
            model.Input.PartyId = id;
            return Create("Bill", model, s => s.BillCharges(CurrentUser, model.Input, model.Ticked ?? new List<int>()));
        }

        [Needs(Permission.EditBilling)]
        public ActionResult New() { return FormView("New", new InvoiceFormModel(), true); }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult New(InvoiceFormModel model) { return Create("New", model, s => s.BillOther(CurrentUser, model.Input, model.Lines)); }

        [Needs(Permission.SeeBilling)]
        public ActionResult Details(int id)
        {
            var invoice = Load(id);
            if (invoice == null) { return HttpNotFound(); }
            var service = new BillingService(Db);
            var matches = Db.PaymentMatches.AsNoTracking().Include(m => m.Payment).Where(m => m.InvoiceId == id && !m.Payment.IsVoid).ToList()
                .Select(m => new SettledBy { Text = m.Payment.Number, Controller = "Receipts", Id = m.PaymentId, Date = m.Payment.PostedOn, Amount = m.Amount });
            var credits = Db.CreditNotes.AsNoTracking().Where(n => n.InvoiceId == id && !n.IsVoid).ToList().Select(n => new SettledBy { Text = n.Number, Controller = "CreditNotes", Id = n.Id, Date = n.PostedOn, Amount = n.Total });
            return View(new InvoiceModel
            {
                Invoice = invoice, SettledBy = matches.Concat(credits).OrderBy(s => s.Date).ToList(), Left = invoice.Lines.ToDictionary(l => l.Id, l => service.Left(l).Net),
                CanEdit = !invoice.IsVoid && UserLevels.Can(CurrentUser, Permission.EditBilling)
            });
        }

        [Needs(Permission.SeeBilling)]
        public ActionResult Print(int id)
        {
            var invoice = Load(id);
            return invoice == null ? (ActionResult)HttpNotFound() : View(invoice);
        }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult Void(int id, string reason)
        {
            return Try(() =>
            {
                new BillingService(Db).Void(CurrentUser, id, reason);
                TempData["Notice"] = "Voided. Its charges can be billed again.";
                return RedirectToAction("Details", new { id });
            });
        }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult Credit(int id, DateTime? date, string reason, List<AmountRow> credits)
        {
            return Try(() =>
            {
                var note = new BillingService(Db).Credit(CurrentUser, id, date ?? Clock.Now, reason, (credits ?? new List<AmountRow>()).Where(c => c.Amount.HasValue).ToDictionary(c => c.Id, c => c.Amount.Value));
                TempData["Notice"] = "Credit note " + note.Number + " issued.";
                return RedirectToAction("Details", new { id });
            });
        }

        private ActionResult Create(string view, InvoiceFormModel model, Func<BillingService, IList<Invoice>> create)
        {
            if (!ModelState.IsValid) { return FormView(view, model, false); }
            try
            {
                var made = create(new BillingService(Db));
                TempData["Notice"] = made.Count == 1 ? "Invoice created." : "Two invoices were created, " + made[0].Number + " and " + made[1].Number + ". Charges without VAT cannot be on a tax invoice.";
                return RedirectToAction("Details", new { id = made[0].Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return FormView(view, model, false);
            }
        }

        private ActionResult FormView(string view, InvoiceFormModel model, bool isNew)
        {
            if (view == "Bill")
            {
                model.Party = Db.Customers.AsNoTracking().SingleOrDefault(c => c.Id == model.Input.PartyId);
                if (model.Party == null) { return HttpNotFound(); }
                model.Charges = Charges(model.Party.Id);
                if (isNew) { model.Input.Currency = model.Party.BillingCurrency; }
            }
            else
            {
                while (model.Lines.Count < 5) { model.Lines.Add(new InvoiceLineInput()); }
                model.Customers = Payers();
                model.Codes = ChargeChoices();
            }
            if (isNew)
            {
                model.Input.Date = model.Input.SupplyDate = Clock.Now.Date;
                model.Input.BranchId = CurrentUser.BranchId;
            }
            model.Currencies = CurrencyChoices();
            model.Branches = BranchChoices();
            return View(view, model);
        }

        private Invoice Load(int id)
        {
            return Db.Invoices.AsNoTracking().Include(i => i.Party).Include(i => i.Branch).Include(i => i.CreatedBy).Include(i => i.Lines.Select(l => l.Job)).SingleOrDefault(i => i.Id == id);
        }

        private List<JobCharge> Charges(int partyId)
        {
            return Db.JobCharges.AsNoTracking().Include(c => c.Job).Where(c => c.BillToId == partyId && c.InvoiceId == null).OrderBy(c => c.Job.JobDate).ThenBy(c => c.JobId).ThenBy(c => c.Id).ToList();
        }

        private List<UnbilledRow> FindUnbilled()
        {
            return Db.JobCharges.AsNoTracking().Where(c => c.InvoiceId == null).GroupBy(c => new { c.BillToId, c.BillTo.Name })
                .Select(g => new UnbilledRow { PartyId = g.Key.BillToId, Name = g.Key.Name, Jobs = g.Select(c => c.JobId).Distinct().Count(), Oldest = g.Min(c => c.Job.JobDate), AmountLkr = g.Sum(c => c.Amount * c.ExchangeRate) })
                .OrderByDescending(r => r.AmountLkr).ToList();
        }

        private IQueryable<Invoice> Find(InvoiceListModel model)
        {
            IQueryable<Invoice> found = Db.Invoices.AsNoTracking();
            var today = Clock.Now.Date;
            var text = (model.Search ?? "").Trim();
            if (text.Length > 0) { found = found.Where(i => i.Number.Contains(text) || i.PartyName.Contains(text) || i.Lines.Any(l => l.Job.JobNumber == text)); }
            if (model.From.HasValue) { found = found.Where(i => i.PostedOn >= model.From); }
            if (model.To.HasValue) { found = found.Where(i => i.PostedOn <= model.To); }
            if (model.State == "Unpaid") { found = found.Where(i => !i.IsVoid && i.Settled < i.Total); }
            else if (model.State == "Overdue") { found = found.Where(i => !i.IsVoid && i.Settled < i.Total && i.DueOn < today); }
            else if (model.State == "Paid") { found = found.Where(i => !i.IsVoid && i.Settled == i.Total); }
            else if (model.State == "Void") { found = found.Where(i => i.IsVoid); }
            return found;
        }
    }
}
