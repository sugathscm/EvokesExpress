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
    /// <summary>Cash advances to staff.</summary>
    public class IousController : BaseController
    {
        [Needs(Permission.RequestMoney)]
        public ActionResult Index(IouListModel model)
        {
            var found = Find(model).OrderByDescending(i => i.Id).Take(DocumentListModel.MostShown + 1).ToList();
            model.IsCut = found.Count > DocumentListModel.MostShown;
            model.Rows = found.Take(DocumentListModel.MostShown).ToList();
            model.WithStaff = new IouService(Db).For(CurrentUser).Where(i => i.Status == "Issued").Sum(i => (decimal?)(i.Amount - i.Settled)) ?? 0;
            return View(model);
        }

        [Needs(Permission.RequestMoney)]
        public ActionResult Export(IouListModel model)
        {
            var rows = new List<object[]> { new object[] { "IOU", "Requested", "Held by", "Purpose", "Job", "Amount LKR", "Balance LKR", "Settle by", "Status", "Requested by", "Decided by" } };
            rows.AddRange(Find(model).OrderBy(i => i.Id).ToList().Select(i => new object[] { i.Number, i.RequestedAt.Date, i.Holder.FullName, i.Purpose, i.Job == null ? "" : i.Job.JobNumber, i.Amount, i.Balance, i.SettleBy, i.Status,
                i.RequestedBy.FullName, i.DecidedBy == null ? "" : i.DecidedBy.FullName }));
            return CsvFile(rows, "ious");
        }

        [Needs(Permission.RequestMoney)]
        public ActionResult New(string job)
        {
            var model = new IouFormModel();
            model.Input.HolderId = CurrentUser.Id;
            model.Input.JobNumber = job;
            model.Input.SettleBy = Clock.Now.Date.AddDays(3);
            return FormView(model);
        }

        [HttpPost, Needs(Permission.RequestMoney)]
        public ActionResult New(IouFormModel model)
        {
            if (!ModelState.IsValid) { return FormView(model); }
            try
            {
                var iou = new IouService(Db).Request(CurrentUser, model.Input);
                TempData["Notice"] = "Sent for approval.";
                return RedirectToAction("Details", new { id = iou.Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return FormView(model);
            }
        }

        [Needs(Permission.RequestMoney)]
        public ActionResult Details(int id)
        {
            var iou = Load(id);
            if (iou == null) { return HttpNotFound(); }
            ViewBag.Accounts = MoneyAccounts();
            return View(iou);
        }

        [Needs(Permission.RequestMoney)]
        public ActionResult Print(int id)
        {
            var iou = Load(id);
            return iou == null ? (ActionResult)HttpNotFound() : View(iou);
        }

        [HttpPost, Needs(Permission.ApproveRequests)]
        public ActionResult Decide(int id, string decision, string note)
        {
            return Change(id, decision == "approve" ? "Approved." : "Rejected.", s => s.Decide(CurrentUser, id, decision == "approve", note));
        }

        [HttpPost, Needs(Permission.RequestMoney)]
        public ActionResult Cancel(int id) { return Change(id, "Cancelled.", s => s.Cancel(CurrentUser, id)); }

        [HttpPost, Needs(Permission.PayRequests)]
        public ActionResult Issue(int id, DateTime? date, string accountCode) { return Change(id, "Cash handed out.", s => s.Issue(CurrentUser, id, date ?? Clock.Now, accountCode)); }

        [Needs(Permission.PayRequests)]
        public ActionResult Settle(int id)
        {
            var model = new IouSettleModel { Date = Clock.Now.Date, Iou = Load(id) };
            if (model.Iou == null) { return HttpNotFound(); }
            model.AccountCode = model.Iou.IssuedFrom;
            if (model.Iou.Job != null) { model.Lines.Add(new CostLineInput { JobNumber = model.Iou.Job.JobNumber }); }
            return SettleView(id, model, false);
        }

        [HttpPost, Needs(Permission.PayRequests)]
        public ActionResult Settle(int id, IouSettleModel model, string more)
        {
            if (more != null) { ModelState.Clear(); }
            if (more != null || !ModelState.IsValid) { return SettleView(id, model, more != null); }
            // The first line comes with the job filled in, so a job alone is not a bill.
            var lines = model.Lines.Where(l => !string.IsNullOrEmpty(l.Cost) || l.UnitPrice.HasValue || l.Vat.HasValue || !string.IsNullOrWhiteSpace(l.Description));
            try
            {
                new IouService(Db).Settle(CurrentUser, id, model.Date ?? Clock.Now, lines, model.Returned ?? 0, model.AccountCode);
                TempData["Notice"] = "Saved.";
                return RedirectToAction("Details", new { id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return SettleView(id, model, false);
            }
        }

        [HttpPost, Needs(Permission.PayRequests)]
        public ActionResult VoidSettlement(int id, int settlementId, string reason) { return Change(id, "Voided.", s => s.VoidSettlement(CurrentUser, settlementId, reason)); }

        private ActionResult Change(int id, string notice, Action<IouService> change)
        {
            return Try(() =>
            {
                change(new IouService(Db));
                TempData["Notice"] = notice;
                return RedirectToAction("Details", new { id });
            });
        }

        private ActionResult FormView(IouFormModel model)
        {
            model.Holders = Db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.FullName).ToList().Select(u => new SelectListItem { Value = u.Id.ToString(), Text = u.FullName }).ToList();
            return View("New", model);
        }

        private ActionResult SettleView(int id, IouSettleModel model, bool more)
        {
            model.Iou = Load(id);
            if (model.Iou == null) { return HttpNotFound(); }
            if (model.Iou.Status != "Issued") { return Message(400, "Nothing to settle", model.Iou.Number + " is " + model.Iou.Status.ToLowerInvariant() + "."); }
            model.AccountChoices = MoneyAccounts();
            FillLines(model.Lines, more);
            return View("Settle", model);
        }

        private Iou Load(int id)
        {
            return new IouService(Db).For(CurrentUser).AsNoTracking().Include(i => i.Holder).Include(i => i.Job).Include(i => i.RequestedBy).Include(i => i.DecidedBy).Include(i => i.IssuedAccount)
                .Include(i => i.Settlements.Select(s => s.Lines.Select(l => l.Job))).Include(i => i.Settlements.Select(s => s.Account)).SingleOrDefault(i => i.Id == id);
        }

        private IQueryable<Iou> Find(IouListModel model)
        {
            var found = new IouService(Db).For(CurrentUser).AsNoTracking().Include(i => i.Holder).Include(i => i.Job).Include(i => i.RequestedBy).Include(i => i.DecidedBy);
            var today = Clock.Now.Date;
            var text = (model.Search ?? "").Trim();
            if (text.Length > 0) { found = found.Where(i => i.Number.Contains(text) || i.Holder.FullName.Contains(text) || i.Purpose.Contains(text) || i.Job.JobNumber == text); }
            if (model.From.HasValue) { found = found.Where(i => i.RequestedAt >= model.From); }
            if (model.To.HasValue) { found = found.Where(i => i.RequestedAt < DbFunctions.AddDays(model.To, 1)); }
            if (model.State == "Overdue") { return found.Where(i => i.Status == "Issued" && i.SettleBy < today); }
            return string.IsNullOrEmpty(model.State) ? found : found.Where(i => i.Status == model.State);
        }
    }
}
