using System.Collections.Generic;
using System.Configuration;
using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Entities;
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
        public ActionResult Index(JobListModel model)
        {
            if (model.Page < 1 || model.Page > 100000) { model.Page = 1; }
            var filter = new JobFilter { Text = model.Search, StatusCode = model.Status, CourierId = model.Courier, From = model.From, To = model.To };
            var jobs = new JobService(Db).Search(CurrentUser, filter).AsNoTracking()
                .Include(j => j.Customer).Include(j => j.Status).Include(j => j.Courier)
                .OrderByDescending(j => j.Id).Skip((model.Page - 1) * PageSize).Take(PageSize + 1).ToList();
            model.HasNext = jobs.Count > PageSize;
            model.Jobs = jobs.Take(PageSize).ToList();
            model.StatusChoices = Db.StatusTypes.AsNoTracking().OrderBy(s => s.SortOrder).ToList()
                .Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList();
            if (UserLevels.Can(CurrentUser, Permission.SeeAllJobs))
            {
                model.CourierChoices = new[] { new SelectListItem { Value = "0", Text = "Not assigned" } }.Concat(Couriers(null)).ToList();
            }
            return View(model);
        }

        [Needs(Permission.CreateJobs)]
        public ActionResult Create()
        {
            return FormView("Create", new JobCreateModel(), null);
        }

        [HttpPost, Needs(Permission.CreateJobs)]
        public ActionResult Create(JobCreateModel model)
        {
            if (!ModelState.IsValid) { return FormView("Create", model, null); }
            try
            {
                var job = new JobService(Db).Create(CurrentUser, ToInput(model), ConfigurationManager.AppSettings["JobNumberPrefix"]);
                return RedirectToAction("Details", new { id = job.Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return FormView("Create", model, null);
            }
        }

        [Needs(Permission.CreateJobs)]
        public ActionResult Edit(int id)
        {
            var job = OpenJob(id);
            if (job == null) { return HttpNotFound(); }
            if (job.Status.Kind == "Done") { return RedirectToAction("Details", new { id }); }
            var model = new JobEditModel
            {
                Id = job.Id, RowVersion = job.RowVersion, ServiceCode = job.ServiceCode, CustomerId = job.CustomerId, CourierId = job.CourierId,
                ShipperName = job.ShipperName, Origin = job.Origin, ConsigneeName = job.ConsigneeName, ConsigneePhone = job.ConsigneePhone,
                ConsigneeAddress = job.ConsigneeAddress, Destination = job.Destination, Contents = job.Contents, CodAmount = job.CodAmount,
                Packages = job.Packages.OrderBy(p => p.Id).Select(p => new PackageRow
                {
                    Quantity = p.Quantity, LengthCm = p.LengthCm, WidthCm = p.WidthCm, HeightCm = p.HeightCm, WeightKg = p.WeightKg
                }).ToList()
            };
            model.Packages.Add(new PackageRow());
            return FormView("Edit", model, job);
        }

        [HttpPost, Needs(Permission.CreateJobs)]
        public ActionResult Edit(int id, JobEditModel model)
        {
            var job = OpenJob(id);
            if (job == null) { return HttpNotFound(); }
            if (!ModelState.IsValid) { return FormView("Edit", model, job); }
            try { new JobService(Db).Update(CurrentUser, id, ToInput(model), model.RowVersion); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return FormView("Edit", model, job);
            }
            return RedirectToAction("Details", new { id });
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

        private Job OpenJob(int id)
        {
            return new JobService(Db).VisibleTo(CurrentUser).AsNoTracking()
                .Include(j => j.Status).Include(j => j.Packages).SingleOrDefault(j => j.Id == id);
        }

        private static NewJob ToInput(JobCreateModel model)
        {
            return new NewJob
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
        }

        /// <summary>Active couriers, plus the one already on the job.</summary>
        private List<SelectListItem> Couriers(int? currentId)
        {
            return Db.Users.AsNoTracking().Where(u => (u.IsActive && u.Role == UserLevels.Courier) || u.Id == currentId)
                .OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToList()
                .Select(u => new SelectListItem { Value = u.Id.ToString(), Text = u.FullName }).ToList();
        }

        /// <summary>The booking form. Pass the saved job when editing, so its type, customer and courier stay available.</summary>
        private ActionResult FormView(string view, JobCreateModel model, Job job)
        {
            var jobType = job == null ? null : job.JobType;
            var customerId = job == null ? 0 : job.CustomerId;
            if (job != null) { ViewBag.JobNumber = job.JobNumber; }
            model.Packages = model.Packages.Take(50).ToList();
            while (model.Packages.Count < BlankPackageRows) { model.Packages.Add(new PackageRow()); }
            model.ServiceChoices = Db.ServiceTypes.AsNoTracking().Where(s => jobType == null || s.JobType == jobType).OrderBy(s => s.JobType).ThenBy(s => s.Name).ToList()
                .Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList();
            model.CustomerChoices = Db.Customers.AsNoTracking().Where(c => c.IsActive || c.Id == customerId).OrderBy(c => c.Name).Select(c => new { c.Id, c.Name }).ToList()
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name }).ToList();
            model.CourierChoices = Couriers(job == null ? null : job.CourierId);
            return View(view, model);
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
                CanEdit = job.Status.Kind != "Done" && UserLevels.Can(CurrentUser, Permission.CreateJobs),
                StatusChoices = Db.StatusTypes.AsNoTracking().Where(s => s.JobTypes.Contains(jobType) && s.Code != "BOOKED").OrderBy(s => s.SortOrder).ToList()
                    .Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList()
            });
        }
    }
}
