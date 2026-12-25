using System.Configuration;
using System.Linq;
using System.Web.Mvc;
using System.Web.Security;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    public class AccountController : BaseController
    {
        [AllowAnonymous]
        public ActionResult Login(string returnUrl)
        {
            if (CurrentUser != null) { return RedirectToAction("Index", "Overview"); }
            return View(new LoginModel());
        }

        [HttpPost, AllowAnonymous]
        public ActionResult Login(LoginModel model, string returnUrl)
        {
            if (!ModelState.IsValid) { return View(model); }
            try
            {
                IssueTicket(new UserService(Db).SignIn(model.Username, model.Password, Request.UserHostAddress));
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return View(model);
            }
            if (Url.IsLocalUrl(returnUrl)) { return Redirect(returnUrl); }
            return RedirectToAction("Index", "Overview");
        }

        [HttpPost]
        public ActionResult Logout()
        {
            FormsAuthentication.SignOut();
            return RedirectToAction("Login");
        }

        public ActionResult Password()
        {
            return View(new PasswordModel());
        }

        [HttpPost]
        public ActionResult Password(PasswordModel model)
        {
            if (!ModelState.IsValid) { return View(model); }
            try { new UserService(Db).ChangePassword(CurrentUser, model.Current, model.Replacement); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return View(model);
            }
            IssueTicket(CurrentUser);
            return RedirectToAction("Index", "Overview");
        }

        /// <summary>Creates the first administrator. Open only while a setup key is set and there are no users.</summary>
        [AllowAnonymous]
        public ActionResult Setup()
        {
            if (!SetupIsOpen()) { return HttpNotFound(); }
            return View(new SetupModel());
        }

        [HttpPost, AllowAnonymous]
        public ActionResult Setup(SetupModel model)
        {
            if (!SetupIsOpen()) { return HttpNotFound(); }
            if (ModelState.IsValid && model.SetupKey != SetupKey) { ModelState.AddModelError("SetupKey", "The setup key is wrong."); }
            if (!ModelState.IsValid) { return View(model); }
            try { IssueTicket(new UserService(Db).CreateFirstAdministrator(model.Username, model.FullName, model.Password)); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return View(model);
            }
            return RedirectToAction("Index", "Overview");
        }

        private static string SetupKey { get { return ConfigurationManager.AppSettings["SetupKey"] ?? ""; } }

        private bool SetupIsOpen()
        {
            return SetupKey.Length >= 20 && !Db.Users.Any();
        }
    }
}
