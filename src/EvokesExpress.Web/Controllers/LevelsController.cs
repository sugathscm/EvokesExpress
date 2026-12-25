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
    /// <summary>User levels: what each group of users may do, and how much they may approve.</summary>
    public class LevelsController : BaseController
    {
        [Needs(Permission.ManageUsers)]
        public ActionResult Index()
        {
            ViewBag.Users = Db.Users.Where(u => u.IsActive).GroupBy(u => u.Role).ToDictionary(g => g.Key, g => g.Count());
            return View(Db.UserLevels.AsNoTracking().OrderBy(l => l.Name).ToList());
        }

        [Needs(Permission.ManageUsers)]
        public ActionResult New() { return View("Edit", new LevelModel { IsNew = true, Input = new LevelInput { Permissions = new List<Permission>() } }); }

        [HttpPost, Needs(Permission.ManageUsers)]
        public ActionResult New(LevelModel model) { return Save(model, true); }

        /// <param name="name">The level.</param>
        [Needs(Permission.ManageUsers)]
        public ActionResult Edit(string name)
        {
            var level = Db.UserLevels.AsNoTracking().SingleOrDefault(l => l.Name == name && l.Name != UserLevels.Administrator);
            if (level == null) { return HttpNotFound(); }
            return View(new LevelModel { Input = new LevelInput { Name = level.Name, Description = level.Description, ApprovalLimit = level.ApprovalLimit, Permissions = UserLevels.Choices.Select(c => c.Permission).Where(p => level.Permissions.Split(' ').Contains(p.ToString())).ToList() } });
        }

        [HttpPost, Needs(Permission.ManageUsers)]
        public ActionResult Edit(LevelModel model) { return Save(model, false); }

        private ActionResult Save(LevelModel model, bool isNew)
        {
            model.IsNew = isNew;
            model.Input.Permissions = model.Input.Permissions ?? new List<Permission>();
            if (!ModelState.IsValid) { return View("Edit", model); }
            try { new LevelService(Db).Save(CurrentUser, isNew, model.Input); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return View("Edit", model);
            }
            TempData["Notice"] = "Saved.";
            return RedirectToAction("Index");
        }
    }
}
