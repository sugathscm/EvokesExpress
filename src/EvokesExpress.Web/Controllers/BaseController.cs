using System;
using System.Linq;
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

        protected override void OnAuthorization(AuthorizationContext filterContext)
        {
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

        /// <summary>The number beside Jobs in the menu.</summary>
        protected override void OnResultExecuting(ResultExecutingContext filterContext)
        {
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
            return _db.Users.SingleOrDefault(u => u.Username == username && u.SecurityStamp == stamp && u.IsActive);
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
            ViewBag.Title = title;
            ViewBag.Text = text;
            return View("Message");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _db.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
