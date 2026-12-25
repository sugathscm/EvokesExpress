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
    /// <summary>Bills from suppliers and agents.</summary>
    public class BillsController : BaseController
    {
        [Needs(Permission.SeePayables)]
        public ActionResult Index(BillListModel model)
        {
            var found = Find(model).OrderByDescending(b => b.Id).Take(DocumentListModel.MostShown + 1).ToList();
            model.IsCut = found.Count > DocumentListModel.MostShown;
            model.Rows = found.Take(DocumentListModel.MostShown).ToList();
            return View(model);
        }

        [Needs(Permission.SeePayables)]
        public ActionResult Export(BillListModel model)
        {
            var rows = new List<object[]> { new object[] { "Bill", "Supplier number", "Date", "Due", "Supplier", "Currency", "Rate", "Net", "VAT", "Total", "Unpaid", "Total LKR", "State" } };
            rows.AddRange(Find(model).OrderBy(b => b.Id).ToList().Select(b => new object[] { b.Number, b.SupplierNumber, b.PostedOn, b.DueOn, b.Party.Name, b.Currency, b.ExchangeRate, b.Net, b.Vat, b.Total, b.IsVoid ? 0 : b.Total - b.Settled, b.TotalLkr, BillingService.State(b) }));
            return CsvFile(rows, "supplier-bills");
        }

        [Needs(Permission.EditPayables)]
        public ActionResult New()
        {
            var model = new BillFormModel();
            model.Input.Date = Clock.Now.Date;
            model.Input.Currency = "LKR";
            model.Input.BranchId = CurrentUser.BranchId;
            return FormView(model, false);
        }

        [HttpPost, Needs(Permission.EditPayables)]
        public ActionResult New(BillFormModel model, string more)
        {
            if (more != null) { ModelState.Clear(); }
            if (more != null || !ModelState.IsValid) { return FormView(model, more != null); }
            try
            {
                var bill = new BillService(Db).Add(CurrentUser, model.Input, model.Lines);
                TempData["Notice"] = "Saved.";
                return RedirectToAction("Details", new { id = bill.Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return FormView(model, false);
            }
        }

        [Needs(Permission.SeePayables)]
        public ActionResult Details(int id)
        {
            var bill = Db.Bills.AsNoTracking().Include(b => b.Party).Include(b => b.Request).Include(b => b.CreatedBy).Include(b => b.Lines.Select(l => l.Job)).Include(b => b.Lines.Select(l => l.Account)).SingleOrDefault(b => b.Id == id);
            if (bill == null) { return HttpNotFound(); }
            return View(new BillModel
            {
                Bill = bill, CanEdit = !bill.IsVoid && UserLevels.Can(CurrentUser, Permission.EditPayables),
                SettledBy = Db.PaymentMatches.AsNoTracking().Include(m => m.Payment).Where(m => m.BillId == id && !m.Payment.IsVoid).OrderBy(m => m.Id).ToList()
                    .Select(m => new SettledBy { Text = m.Payment.Number, Controller = "Payments", Id = m.PaymentId, Date = m.Payment.PostedOn, Amount = m.Amount }).ToList()
            });
        }

        [HttpPost, Needs(Permission.EditPayables)]
        public ActionResult Void(int id, string reason)
        {
            return Try(() =>
            {
                new BillService(Db).Void(CurrentUser, id, reason);
                TempData["Notice"] = "Voided.";
                return RedirectToAction("Details", new { id });
            });
        }

        private ActionResult FormView(BillFormModel model, bool more)
        {
            model.Suppliers = Suppliers();
            model.Currencies = CurrencyChoices();
            model.Branches = BranchChoices();
            FillLines(model.Lines, more);
            return View("New", model);
        }

        private IQueryable<Bill> Find(BillListModel model)
        {
            var found = Db.Bills.AsNoTracking().Include(b => b.Party);
            var today = Clock.Now.Date;
            var text = (model.Search ?? "").Trim();
            if (text.Length > 0) { found = found.Where(b => b.Number.Contains(text) || b.SupplierNumber.Contains(text) || b.Party.Name.Contains(text) || b.Lines.Any(l => l.Job.JobNumber == text)); }
            if (model.From.HasValue) { found = found.Where(b => b.PostedOn >= model.From); }
            if (model.To.HasValue) { found = found.Where(b => b.PostedOn <= model.To); }
            if (model.State == "Unpaid") { found = found.Where(b => !b.IsVoid && b.Settled < b.Total); }
            else if (model.State == "Overdue") { found = found.Where(b => !b.IsVoid && b.Settled < b.Total && b.DueOn < today); }
            else if (model.State == "Paid") { found = found.Where(b => !b.IsVoid && b.Settled == b.Total); }
            else if (model.State == "Void") { found = found.Where(b => b.IsVoid); }
            return found;
        }
    }
}
