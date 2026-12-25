using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    public class UsersController : BaseController
    {
        [Needs(Permission.ManageUsers)]
        public ActionResult Index()
        {
            return View(Db.Users.AsNoTracking().OrderBy(u => u.Username).ToList());
        }

        [Needs(Permission.ManageUsers)]
        public ActionResult Create()
        {
            return CreateView(new UserCreateModel());
        }

        [HttpPost, Needs(Permission.ManageUsers)]
        public ActionResult Create(UserCreateModel model)
        {
            if (!ModelState.IsValid) { return CreateView(model); }
            try { new UserService(Db).Create(CurrentUser, model.Username, model.FullName, model.Role, model.FirstPassword); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return CreateView(model);
            }
            return RedirectToAction("Index");
        }

        [HttpPost, Needs(Permission.ManageUsers)]
        public ActionResult SetActive(int id, bool active)
        {
            try { new UserService(Db).SetActive(CurrentUser, id, active); }
            catch (BusinessException error) { return Message(400, "Not changed", error.Message); }
            return RedirectToAction("Index");
        }

        private ActionResult CreateView(UserCreateModel model)
        {
            model.RoleChoices = UserLevels.All.Select(r => new SelectListItem { Value = r, Text = r == "CustomerService" ? "Customer service" : r }).ToList();
            return View("Create", model);
        }
    }
}
