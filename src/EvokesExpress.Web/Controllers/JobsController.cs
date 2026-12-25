using System.Configuration;
using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    public class JobsController : BaseController
    {
        private const int PageSize = 50;
        private const int BlankPackageRows = 5;

        [Needs(Permission.SeeJobs)]
        public ActionResult Index(string search, int page = 1)
        {
            if (page < 1 || page > 100000) { page = 1; }
            var jobs = new JobService(Db).Search(CurrentUser, search).AsNoTracking()
                .Include(j => j.Customer).Include(j => j.Status)
                .OrderByDescending(j => j.Id).Skip((page - 1) * PageSize).Take(PageSize + 1).ToList();
            return View(new JobListModel { Search = search, Page = page, HasNext = jobs.Count > PageSize, Jobs = jobs.Take(PageSize).ToList() });
        }

        [Needs(Permission.CreateJobs)]
        public ActionResult Create()
        {
            return CreateView(new JobCreateModel());
        }

        [HttpPost, Needs(Permission.CreateJobs)]
        public ActionResult Create(JobCreateModel model)
        {
            if (!ModelState.IsValid) { return CreateView(model); }
            var input = new NewJob
            {
                ServiceCode = model.ServiceCode, CustomerId = model.CustomerId.Value, CourierId = model.CourierId,
                ShipperName = model.ShipperName, Origin = model.Origin, ConsigneeName = model.ConsigneeName,
                ConsigneePhone = model.ConsigneePhone, ConsigneeAddress = model.ConsigneeAddress, Destination = model.Destination,
                Contents = model.Contents, CodAmount = model.CodAmount ?? 0,
                Packages = model.Packages.Where(p => !p.IsBlank).Take(50).Select(p => new PackageInput
                {
                    Quantity = p.Quantity ?? 0, LengthCm = p.LengthCm ?? 0, WidthCm = p.WidthCm ?? 0, HeightCm = p.HeightCm ?? 0, WeightKg = p.WeightKg ?? 0
                }).ToList()
            };
            try
            {
                var job = new JobService(Db).Create(CurrentUser, input, ConfigurationManager.AppSettings["JobNumberPrefix"]);
                return RedirectToAction("Details", new { id = job.Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return CreateView(model);
            }
        }

        [Needs(Permission.SeeJobs)]
        public ActionResult Details(int id)
        {
            return DetailsView(id, new StatusUpdateModel());
        }

        [HttpPost, Needs(Permission.UpdateStatus)]
        public ActionResult Details(int id, [Bind(Prefix = "Update")] StatusUpdateModel update)
        {
            update = update ?? new StatusUpdateModel();
            if (!ModelState.IsValid) { return DetailsView(id, update); }
            try { new JobService(Db).UpdateStatus(CurrentUser, id, update.StatusCode, update.Location, update.ReceivedBy, update.Note); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return DetailsView(id, update);
            }
            return RedirectToAction("Details", new { id });
        }

        private ActionResult CreateView(JobCreateModel model)
        {
            model.Packages = model.Packages.Take(50).ToList();
            while (model.Packages.Count < BlankPackageRows) { model.Packages.Add(new PackageRow()); }
            model.ServiceChoices = Db.ServiceTypes.AsNoTracking().OrderBy(s => s.JobType).ThenBy(s => s.Name).ToList()
                .Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList();
            model.CustomerChoices = Db.Customers.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).Select(c => new { c.Id, c.Name }).ToList()
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name }).ToList();
            model.CourierChoices = Db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserLevels.Courier).OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToList()
                .Select(u => new SelectListItem { Value = u.Id.ToString(), Text = u.FullName }).ToList();
            return View("Create", model);
        }

        private ActionResult DetailsView(int id, StatusUpdateModel update)
        {
            var job = new JobService(Db).VisibleTo(CurrentUser).AsNoTracking()
                .Include(j => j.Customer).Include(j => j.Status).Include(j => j.Service).Include(j => j.Courier).Include(j => j.Packages)
                .SingleOrDefault(j => j.Id == id);
            if (job == null) { return HttpNotFound(); }
            var jobType = job.JobType;
            return View("Details", new JobDetailsModel
            {
                Job = job,
                Update = update,
                Events = Db.JobEvents.AsNoTracking().Include(e => e.Status).Include(e => e.User).Where(e => e.JobId == id).OrderByDescending(e => e.Id).ToList(),
                CanUpdate = job.Status.Kind != "Done" && UserLevels.Can(CurrentUser, Permission.UpdateStatus),
                StatusChoices = Db.StatusTypes.AsNoTracking().Where(s => s.JobTypes.Contains(jobType) && s.Code != "BOOKED").OrderBy(s => s.SortOrder).ToList()
                    .Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList()
            });
        }
    }
}
