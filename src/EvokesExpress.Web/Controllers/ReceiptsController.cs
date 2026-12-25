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
    /// <summary>Money received from customers.</summary>
    public class ReceiptsController : MoneyController
    {
        protected override bool IsReceipt { get { return true; } }
    }

    /// <summary>Money paid to suppliers and agents.</summary>
    public class PaymentsController : MoneyController
    {
        protected override bool IsReceipt { get { return false; } }
        protected override List<SelectListItem> Parties() { return Suppliers(); }
    }

    /// <summary>The pages that money in and money out share. The views are in Views/Money.</summary>
    public abstract class MoneyController : BaseController
    {
        protected abstract bool IsReceipt { get; }

        protected override void OnAuthorization(AuthorizationContext filterContext)
        {
            base.OnAuthorization(filterContext);
            if (filterContext.Result != null) { return; }
            var needed = Request.HttpMethod == "POST" || filterContext.ActionDescriptor.ActionName == "New" ? PaymentService.Edit(IsReceipt) : PaymentService.See(IsReceipt);
            if (!UserLevels.Can(CurrentUser, needed)) { filterContext.Result = Message(403, "Not allowed", "You do not have access to this page."); }
        }

        public ActionResult Index(PaymentListModel model)
        {
            model.IsReceipt = IsReceipt;
            var found = Find(model).OrderByDescending(p => p.Id).Take(DocumentListModel.MostShown + 1).ToList();
            model.IsCut = found.Count > DocumentListModel.MostShown;
            model.Rows = found.Take(DocumentListModel.MostShown).ToList();
            ViewBag.CanEdit = UserLevels.Can(CurrentUser, PaymentService.Edit(IsReceipt));
            return View("~/Views/Money/Index.cshtml", model);
        }

        public ActionResult Export(PaymentListModel model)
        {
            var rows = new List<object[]> { new object[] { "Number", "Date", IsReceipt ? "From" : "To", "Method", "Reference", "Account", "Currency", "Rate", "Amount", "Tax withheld", "Not matched", "Total LKR", "State" } };
            rows.AddRange(Find(model).OrderBy(p => p.Id).ToList().Select(p => new object[] { p.Number, p.PostedOn, p.Party.Name, p.Method, p.Reference, p.AccountCode + " " + p.Account.Name, p.Currency, p.ExchangeRate, p.Amount, p.TaxWithheld,
                p.IsVoid ? 0 : p.Unmatched, p.TotalLkr, p.IsVoid ? "Void" : "" }));
            return CsvFile(rows, IsReceipt ? "receipts" : "payments");
        }

        public ActionResult New(int? partyId, string currency)
        {
            var model = new PaymentFormModel();
            model.Input.PartyId = partyId ?? 0;
            model.Input.Currency = currency;
            model.Input.Date = Clock.Now.Date;
            model.Input.BranchId = CurrentUser.BranchId;
            return FormView(model);
        }

        [HttpPost]
        public ActionResult New(PaymentFormModel model)
        {
            if (!ModelState.IsValid) { return FormView(model); }
            try
            {
                var payment = new PaymentService(Db).Add(CurrentUser, IsReceipt, model.Input, Amounts(model.Matches));
                TempData["Notice"] = "Saved.";
                return RedirectToAction("Details", new { id = payment.Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return FormView(model);
            }
        }

        public ActionResult Details(int id)
        {
            var payment = Load(id);
            if (payment == null) { return HttpNotFound(); }
            var canEdit = !payment.IsVoid && UserLevels.Can(CurrentUser, PaymentService.Edit(IsReceipt));
            return View("~/Views/Money/Details.cshtml", new PaymentModel { Payment = payment, CanEdit = canEdit, Open = canEdit && payment.Unmatched > 0 ? new PaymentService(Db).Open(IsReceipt, payment.PartyId, payment.Currency) : new List<IOpenDocument>() });
        }

        public ActionResult Print(int id)
        {
            var payment = Load(id);
            return payment == null ? (ActionResult)HttpNotFound() : View("~/Views/Money/Print.cshtml", payment);
        }

        [HttpPost]
        public ActionResult Match(int id, List<AmountRow> matches)
        {
            return Try(() =>
            {
                new PaymentService(Db).Match(CurrentUser, id, Amounts(matches));
                TempData["Notice"] = "Matched.";
                return RedirectToAction("Details", new { id });
            });
        }

        [HttpPost]
        public ActionResult Void(int id, string reason)
        {
            return Try(() =>
            {
                new PaymentService(Db).Void(CurrentUser, id, reason);
                TempData["Notice"] = "Voided.";
                return RedirectToAction("Details", new { id });
            });
        }

        private static Dictionary<int, decimal> Amounts(IEnumerable<AmountRow> rows)
        {
            return (rows ?? new List<AmountRow>()).Where(r => r.Amount.HasValue && r.Amount != 0).ToDictionary(r => r.Id, r => r.Amount.Value);
        }

        private Payment Load(int id)
        {
            var isReceipt = IsReceipt;
            return Db.Payments.AsNoTracking().Include(p => p.Party).Include(p => p.Account).Include(p => p.CreatedBy).Include(p => p.Matches.Select(m => m.Invoice)).Include(p => p.Matches.Select(m => m.Bill)).SingleOrDefault(p => p.Id == id && p.IsReceipt == isReceipt);
        }

        private ActionResult FormView(PaymentFormModel model)
        {
            model.IsReceipt = IsReceipt;
            model.Parties = Parties();
            model.Currencies = CurrencyChoices();
            model.AccountChoices = MoneyAccounts();
            model.Branches = BranchChoices();
            model.Party = Db.Customers.AsNoTracking().SingleOrDefault(c => c.Id == model.Input.PartyId);
            if (model.Party != null)
            {
                model.Input.Currency = string.IsNullOrEmpty(model.Input.Currency) ? model.Party.BillingCurrency : model.Input.Currency;
                model.Open = new PaymentService(Db).Open(IsReceipt, model.Party.Id, model.Input.Currency);
            }
            return View("~/Views/Money/New.cshtml", model);
        }

        protected virtual List<SelectListItem> Parties() { return Payers(); }

        private IQueryable<Payment> Find(PaymentListModel model)
        {
            var isReceipt = IsReceipt;
            var found = Db.Payments.AsNoTracking().Include(p => p.Party).Include(p => p.Account).Where(p => p.IsReceipt == isReceipt);
            var text = (model.Search ?? "").Trim();
            if (text.Length > 0) { found = found.Where(p => p.Number.Contains(text) || p.Party.Name.Contains(text) || p.Reference.Contains(text)); }
            if (model.From.HasValue) { found = found.Where(p => p.PostedOn >= model.From); }
            if (model.To.HasValue) { found = found.Where(p => p.PostedOn <= model.To); }
            return found;
        }
    }
}
