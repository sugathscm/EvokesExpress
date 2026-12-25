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
    /// <summary>Payment and purchase requests.</summary>
    public class RequestsController : BaseController
    {
        [Needs(Permission.RequestMoney)]
        public ActionResult Index(RequestListModel model)
        {
            var found = Find(model).OrderByDescending(r => r.Id).Take(DocumentListModel.MostShown + 1).ToList();
            model.IsCut = found.Count > DocumentListModel.MostShown;
            model.Rows = found.Take(DocumentListModel.MostShown).ToList();
            return View(model);
        }

        [Needs(Permission.RequestMoney)]
        public ActionResult Export(RequestListModel model)
        {
            var rows = new List<object[]> { new object[] { "Request", "Type", "Requested", "Needed by", "Pay to", "Purpose", "Currency", "Total", "Total LKR", "Status", "Requested by", "Decided by", "Paid on" } };
            rows.AddRange(Find(model).OrderBy(r => r.Id).ToList().Select(r => new object[] { r.Number, r.IsPurchase ? "Purchase" : "Payment", r.RequestedAt.Date, r.NeededBy, r.PayTo, r.Purpose, r.Currency, r.Total, r.TotalLkr, r.Status,
                r.RequestedBy.FullName, r.DecidedBy == null ? "" : r.DecidedBy.FullName, r.PaidOn }));
            return CsvFile(rows, "payment-requests");
        }

        [Needs(Permission.RequestMoney)]
        public ActionResult New(string job)
        {
            var model = new RequestFormModel();
            model.Input.Currency = "LKR";
            model.Input.BranchId = CurrentUser.BranchId;
            if (!string.IsNullOrEmpty(job)) { model.Lines.Add(new CostLineInput { JobNumber = job }); }
            return FormView(model, false);
        }

        [HttpPost, Needs(Permission.RequestMoney)]
        public ActionResult New(RequestFormModel model, string more)
        {
            if (more != null) { ModelState.Clear(); }
            if (more != null || !ModelState.IsValid) { return FormView(model, more != null); }
            try
            {
                var request = new RequestService(Db).Add(CurrentUser, model.Input, model.Lines);
                TempData["Notice"] = "Sent for approval.";
                return RedirectToAction("Details", new { id = request.Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return FormView(model, false);
            }
        }

        [Needs(Permission.RequestMoney)]
        public ActionResult Details(int id)
        {
            var request = Load(id);
            if (request == null) { return HttpNotFound(); }
            return View(new RequestModel { Request = request, AccountChoices = MoneyAccounts(), Bill = Db.Bills.AsNoTracking().SingleOrDefault(b => b.RequestId == id && !b.IsVoid) });
        }

        [Needs(Permission.RequestMoney)]
        public ActionResult Print(int id)
        {
            var request = Load(id);
            return request == null ? (ActionResult)HttpNotFound() : View(request);
        }

        [HttpPost, Needs(Permission.ApproveRequests)]
        public ActionResult Decide(int id, string decision, string note)
        {
            return Change(id, decision == "approve" ? "Approved." : "Rejected.", s => s.Decide(CurrentUser, id, decision == "approve", note));
        }

        [HttpPost, Needs(Permission.RequestMoney)]
        public ActionResult Cancel(int id) { return Change(id, "Cancelled.", s => s.Cancel(CurrentUser, id)); }

        [HttpPost, Needs(Permission.PayRequests)]
        public ActionResult Pay(int id, DateTime? date, string accountCode, string reference) { return Change(id, "Paid.", s => s.Pay(CurrentUser, id, date ?? Clock.Now, accountCode, reference)); }

        [HttpPost, Needs(Permission.PayRequests)]
        public ActionResult UndoPay(int id, string reason) { return Change(id, "The payment was undone.", s => s.UndoPay(CurrentUser, id, reason)); }

        [HttpPost, Needs(Permission.EditPayables)]
        public ActionResult ToBill(int id, string supplierNumber, DateTime? date, DateTime? dueDate)
        {
            return Try(() =>
            {
                var bill = new BillService(Db).FromRequest(CurrentUser, id, supplierNumber, date, dueDate);
                TempData["Notice"] = "Bill saved.";
                return RedirectToAction("Details", "Bills", new { id = bill.Id });
            });
        }

        private ActionResult Change(int id, string notice, Action<RequestService> change)
        {
            return Try(() =>
            {
                change(new RequestService(Db));
                TempData["Notice"] = notice;
                return RedirectToAction("Details", new { id });
            });
        }

        private ActionResult FormView(RequestFormModel model, bool more)
        {
            model.Suppliers = Suppliers();
            model.Currencies = CurrencyChoices();
            model.Branches = BranchChoices();
            FillLines(model.Lines, more);
            return View("New", model);
        }

        private PaymentRequest Load(int id)
        {
            return new RequestService(Db).For(CurrentUser).AsNoTracking().Include(r => r.RequestedBy).Include(r => r.DecidedBy).Include(r => r.PaidAccount).Include(r => r.Lines.Select(l => l.Job)).SingleOrDefault(r => r.Id == id);
        }

        private IQueryable<PaymentRequest> Find(RequestListModel model)
        {
            var found = new RequestService(Db).For(CurrentUser).AsNoTracking().Include(r => r.RequestedBy).Include(r => r.DecidedBy);
            var text = (model.Search ?? "").Trim();
            if (text.Length > 0) { found = found.Where(r => r.Number.Contains(text) || r.PayTo.Contains(text) || r.Purpose.Contains(text)); }
            if (model.From.HasValue) { found = found.Where(r => r.RequestedAt >= model.From); }
            if (model.To.HasValue) { found = found.Where(r => r.RequestedAt < DbFunctions.AddDays(model.To, 1)); }
            return string.IsNullOrEmpty(model.State) ? found : found.Where(r => r.Status == model.State);
        }
    }
}
