using System;
using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    /// <summary>Who did what, and when. Nothing here can be changed.</summary>
    public class ActivityController : BaseController
    {
        private const int PageSize = 100;

        [Needs(Permission.SeeActivityLog)]
        public ActionResult Index(ActivityModel model)
        {
            if (model.Page < 1 || model.Page > 100000) { model.Page = 1; }
            IQueryable<AuditEntry> entries = Db.AuditEntries.AsNoTracking().Include(e => e.User);
            var text = (model.Search ?? "").Trim();
            if (text.Length > 0) { entries = entries.Where(e => e.Action.Contains(text) || e.Detail.Contains(text) || e.IpAddress.Contains(text)); }
            if (model.UserId.HasValue) { entries = entries.Where(e => e.UserId == model.UserId); }
            if (model.From.HasValue) { entries = entries.Where(e => e.HappenedAt >= model.From); }
            if (model.To.HasValue && model.To < DateTime.MaxValue.Date)
            {
                var end = model.To.Value.Date.AddDays(1);
                entries = entries.Where(e => e.HappenedAt < end);
            }
            var found = entries.OrderByDescending(e => e.Id).Skip((model.Page - 1) * PageSize).Take(PageSize + 1).ToList();
            model.HasNext = found.Count > PageSize;
            model.Entries = found.Take(PageSize).ToList();
            model.UserChoices = Db.Users.AsNoTracking().OrderBy(u => u.Username).Select(u => new { u.Id, u.Username }).ToList()
                .Select(u => new SelectListItem { Value = u.Id.ToString(), Text = u.Username }).ToList();
            return View(model);
        }
    }
}
