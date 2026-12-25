using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Text;
using System.Web;
using System.Web.Helpers;
using System.Web.Mvc;
using System.Web.Security;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;

namespace EvokesExpress.Web.Controllers
{
    /// <summary>
    /// Every controller inherits from this. Pages need a signed-in user unless marked AllowAnonymous,
    /// and every POST needs a valid anti-forgery token.
    /// </summary>
    public abstract class BaseController : Controller
    {
        private readonly EvokesExpressContext _db = new EvokesExpressContext();

        protected EvokesExpressContext Db { get { return _db; } }
        protected User CurrentUser { get; private set; }

        protected override ITempDataProvider CreateTempDataProvider() { return new NoticeProvider(); }

        protected override void OnAuthorization(AuthorizationContext filterContext)
        {
            _db.IpAddress = Request.UserHostAddress;
            CurrentUser = LoadUser();
            ViewBag.CurrentUser = CurrentUser;
            if (Request.HttpMethod == "POST")
            {
                try { AntiForgery.Validate(); }
                catch (HttpAntiForgeryException)
                {
                    filterContext.Result = Message(400, "This page expired", "Go back, refresh the page and try again.");
                    return;
                }
            }

            var action = filterContext.ActionDescriptor;
            if (action.IsDefined(typeof(AllowAnonymousAttribute), true)) { return; }
            if (CurrentUser == null)
            {
                filterContext.Result = new HttpUnauthorizedResult();
                return;
            }
            if (CurrentUser.MustChangePassword && !(this is AccountController))
            {
                filterContext.Result = RedirectToAction("Password", "Account");
                return;
            }
            var needs = action.GetCustomAttributes(typeof(NeedsAttribute), true).Cast<NeedsAttribute>();
            if (needs.Any(n => !UserLevels.Can(CurrentUser, n.Permission)))
            {
                filterContext.Result = Message(403, "Not allowed", "You do not have access to this page.");
            }
        }

        /// <summary>The company settings, and the number beside Jobs in the menu.</summary>
        protected override void OnResultExecuting(ResultExecutingContext filterContext)
        {
            if (filterContext.Result is ViewResult) { ViewBag.Company = _db.Settings; }
            if (filterContext.Result is ViewResult && UserLevels.Can(CurrentUser, Permission.SeeJobs))
            {
                ViewBag.Problems = new JobService(_db).Search(CurrentUser, new JobFilter { Show = "Problem" }).Count();
            }
            base.OnResultExecuting(filterContext);
        }

        private User LoadUser()
        {
            var identity = HttpContext.User == null ? null : HttpContext.User.Identity as FormsIdentity;
            if (identity == null || !identity.IsAuthenticated) { return null; }
            var username = identity.Name;
            var stamp = identity.Ticket.UserData;
            return _db.Users.Include(u => u.Level).SingleOrDefault(u => u.Username == username && u.SecurityStamp == stamp && u.IsActive);
        }

        protected void IssueTicket(User user)
        {
            var now = DateTime.Now;
            var ticket = new FormsAuthenticationTicket(2, user.Username, now, now.Add(FormsAuthentication.Timeout), false, user.SecurityStamp, FormsAuthentication.FormsCookiePath);
            Response.Cookies.Add(new HttpCookie(FormsAuthentication.FormsCookieName, FormsAuthentication.Encrypt(ticket))
            {
                HttpOnly = true, Secure = !Request.IsLocal, SameSite = SameSiteMode.Lax, Path = FormsAuthentication.FormsCookiePath
            });
        }

        protected ViewResult Message(int statusCode, string title, string text)
        {
            Response.StatusCode = statusCode;
            Response.TrySkipIisCustomErrors = true;
            ViewBag.Company = _db.Settings; // a refusal skips OnResultExecuting
            ViewBag.Title = title;
            ViewBag.Text = text;
            return View("Message");
        }

        /// <summary>Active customers and agents, plus the one already chosen.</summary>
        protected List<SelectListItem> Payers(int? currentId = null)
        {
            return _db.Customers.AsNoTracking().Where(c => (c.IsActive && (c.IsCustomer || c.IsAgent)) || c.Id == currentId).OrderBy(c => c.Name).Select(c => new { c.Id, c.Name, c.Code }).ToList()
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name + " (" + c.Code + ")" }).ToList();
        }

        /// <summary>Active suppliers and agents.</summary>
        protected List<SelectListItem> Suppliers()
        {
            return _db.Customers.AsNoTracking().Where(c => c.IsActive && (c.IsSupplier || c.IsAgent)).OrderBy(c => c.Name).Select(c => new { c.Id, c.Name, c.Code }).ToList()
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name + " (" + c.Code + ")" }).ToList();
        }

        /// <summary>Gives a form its blank cost lines, six more when asked, and the choices for them.</summary>
        protected void FillLines(List<CostLineInput> lines, bool more)
        {
            var wanted = more ? lines.Count + 6 : 4;
            while (lines.Count < wanted) { lines.Add(new CostLineInput()); }
            ViewBag.Costs = CostLines.Choices(_db);
        }

        protected List<SelectListItem> CurrencyChoices()
        {
            return _db.Currencies.AsNoTracking().Where(c => c.IsActive && c.RateToLkr != null).OrderBy(c => c.Code != "LKR").ThenBy(c => c.Code).Select(c => c.Code).ToList().Select(c => new SelectListItem { Value = c, Text = c }).ToList();
        }

        protected List<SelectListItem> BranchChoices()
        {
            return _db.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Id).ToList().Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList();
        }

        /// <summary>The accounts that can receive and pay money.</summary>
        protected List<SelectListItem> MoneyAccounts()
        {
            return _db.Accounts.AsNoTracking().Where(a => a.IsActive && a.IsCashOrBank).OrderBy(a => a.Code).ToList().Select(a => new SelectListItem { Value = a.Code, Text = a.Code + " " + a.Name }).ToList();
        }

        /// <summary>Active charge codes.</summary>
        protected List<SelectListItem> ChargeChoices()
        {
            return _db.ChargeCodes.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).ToList().Select(c => new SelectListItem { Value = c.Code, Text = c.Name }).ToList();
        }

        /// <summary>Runs a change from a small form, then shows the page it returns. A refusal gets its own page.</summary>
        protected ActionResult Try(Func<ActionResult> change)
        {
            if (!ModelState.IsValid) { return Message(400, "Not saved", "Check the dates and amounts, then try again."); }
            try { return change(); }
            catch (BusinessException error) { return Message(400, "Not saved", error.Message); }
        }

        /// <summary>A file that Excel opens. The mark at the start lets it read Sinhala and Tamil.</summary>
        protected FileResult CsvFile(IEnumerable<object[]> rows, string name)
        {
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(Csv.Write(rows))).ToArray();
            return File(bytes, "text/csv", name + "-" + Clock.Now.ToString("yyyy-MM-dd") + ".csv");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _db.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
