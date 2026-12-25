using System.Data.Entity;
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
            return View(Db.Users.AsNoTracking().Include(u => u.Branch).OrderBy(u => u.Username).ToList());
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

        [Needs(Permission.ManageUsers)]
        public ActionResult Edit(int id)
        {
            var user = Db.Users.AsNoTracking().SingleOrDefault(u => u.Id == id);
            if (user == null) { return HttpNotFound(); }
            return EditView(id, new UserEditModel { FullName = user.FullName, Role = user.Role, BranchId = user.BranchId, StaffId = user.StaffId });
        }

        [HttpPost, Needs(Permission.ManageUsers)]
        public ActionResult Edit(int id, UserEditModel model)
        {
            if (!ModelState.IsValid) { return EditView(id, model); }
            try { new UserService(Db).Update(CurrentUser, id, model.FullName, model.Role, model.BranchId, model.StaffId, model.NewPassword); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return EditView(id, model);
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
            model.RoleChoices = Roles();
            return View("Create", model);
        }

        private ActionResult EditView(int id, UserEditModel model)
        {
            var user = Db.Users.AsNoTracking().SingleOrDefault(u => u.Id == id);
            if (user == null) { return HttpNotFound(); }
            model.Username = user.Username;
            model.IsSelf = id == CurrentUser.Id;
            model.RoleChoices = Roles();
            model.BranchChoices = Db.Branches.AsNoTracking().Where(b => b.IsActive || b.Id == user.BranchId).OrderBy(b => b.Name).ToList()
                .Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList();
            model.StaffChoices = Db.StaffMembers.AsNoTracking().Where(s => s.IsActive || s.Id == user.StaffId).OrderBy(s => s.Name).ToList()
                .Select(s => new SelectListItem { Value = s.Id.ToString(), Text = s.Name + " (" + s.Code + ")" }).ToList();
            return View("Edit", model);
        }

        private SelectListItem[] Roles()
        {
            return Db.UserLevels.AsNoTracking().Select(l => l.Name).OrderBy(n => n).ToList().Select(n => new SelectListItem { Value = n, Text = n }).ToArray();
        }
    }
}
