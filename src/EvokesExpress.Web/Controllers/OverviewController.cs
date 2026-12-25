using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    /// <summary>The first page after sign-in: what needs attention, the newest open jobs and a few counts.</summary>
    public class OverviewController : BaseController
    {
        private const int NewestJobs = 8;

        [Needs(Permission.SeeJobs)]
        public ActionResult Index()
        {
            var seesAll = UserLevels.Can(CurrentUser, Permission.SeeAllJobs);
            var today = Clock.Now.Date;
            var model = new OverviewModel
            {
                Today = today,
                ActiveCount = Find(new JobFilter { Show = "Active" }).Count(),
                BookedToday = Find(new JobFilter { From = today, To = today }).Count(),
                Problems = Find(new JobFilter { Show = "Problem" }).Count(),
                OutForDelivery = Find(new JobFilter { StatusCode = "OFD" }).Count(),
                Jobs = Find(new JobFilter { Show = "Active" }).OrderByDescending(j => j.Id).Take(NewestJobs).ToList(),
                Next = Find(new JobFilter { Show = "Problem" }).OrderBy(j => j.Id).FirstOrDefault()
            };
            if (seesAll)
            {
                var notAssigned = new JobFilter { Show = "Active", CourierId = 0 };
                model.NotAssigned = Find(notAssigned).Count();
                model.Next = model.Next ?? Find(notAssigned).OrderBy(j => j.Id).FirstOrDefault();
            }
            return View(model);
        }

        private IQueryable<Job> Find(JobFilter filter)
        {
            return new JobService(Db).Search(CurrentUser, filter).AsNoTracking().Include(j => j.Status).Include(j => j.Customer);
        }
    }
}
