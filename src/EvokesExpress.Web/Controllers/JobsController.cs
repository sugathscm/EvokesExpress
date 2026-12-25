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
    public class JobsController : BaseController
    {
        private const int PageSize = 50;
        private const int BlankPackageRows = 5;
        private const int MaxLabels = 500;
        private const int MaxExport = 20000;
        private const string HomeAirport = "CMB";

        [Needs(Permission.SeeJobs)]
        public ActionResult Index(JobListModel model)
        {
            if (model.Page < 1 || model.Page > 100000) { model.Page = 1; }
            var jobs = new JobService(Db).Search(CurrentUser, Filter(model)).AsNoTracking()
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

        /// <summary>The filtered job list as a file for Excel.</summary>
        [Needs(Permission.SeeJobs)]
        public ActionResult Export(JobListModel model)
        {
            if (!ModelState.IsValid) { return Message(400, "Check the filters", "One of the filters is not valid. Go back and correct it."); }
            var jobs = new JobService(Db).Search(CurrentUser, Filter(model)).AsNoTracking()
                .Include(j => j.Customer).Include(j => j.Status).Include(j => j.Courier).Include(j => j.Service)
                .OrderByDescending(j => j.Id).Take(MaxExport + 1).ToList();
            if (jobs.Count > MaxExport) { return Message(400, "Too many jobs", "Choose a shorter period. One file holds up to 20,000 jobs."); }
            var rows = new List<object[]>
            {
                new object[] { "Job", "Date", "Tracking code", "Service", "Customer", "Shipper", "From", "Consignee", "Consignee phone", "To", "Contents",
                    "Courier", "Packages", "Actual kg", "Volumetric kg", "Chargeable kg", "COD LKR", "Status", "Received by",
                    "Type", "Customer reference", "Payment", "Master AWB", "Flight", "Flight date", "Agent AWB", "Declared value", "Declared currency" }
            };
            rows.AddRange(jobs.Select(j => new object[]
            {
                j.JobNumber, j.JobDate, j.TrackingCode, j.Service.Name, j.Customer.Name, j.ShipperName, j.Origin, j.ConsigneeName, j.ConsigneePhone, j.Destination, j.Contents,
                j.Courier == null ? "" : j.Courier.FullName, j.Pieces, j.ActualKg, j.VolumetricKg, j.ChargeableKg, j.CodAmount, j.Status.Name, j.ReceivedBy,
                JobService.JobTypes[j.JobType], j.CustomerReference, JobService.PaymentTypes[j.PaymentType], j.MasterAwb, j.FlightNumber, j.FlightDate, j.AgentReference, j.DeclaredValue, j.DeclaredCurrency
            }));
            Db.Audit(CurrentUser.Id, "job.export", jobs.Count + " jobs");
            Db.SaveChanges();
            return CsvFile(rows, "jobs");
        }

        [Needs(Permission.SeeJobs)]
        public ActionResult Waybill(int id)
        {
            var job = PrintJob(id);
            if (job == null) { return HttpNotFound(); }
            return View(job);
        }

        [Needs(Permission.SeeJobs)]
        public ActionResult Labels(int id)
        {
            var job = PrintJob(id);
            if (job == null) { return HttpNotFound(); }
            if (job.Pieces > MaxLabels) { return Message(400, "Too many labels", "This job has more than 500 packages."); }
            var boxes = job.Packages.OrderBy(p => p.Id).SelectMany(p => Enumerable.Repeat(p, p.Quantity)).ToList();
            return View(new LabelsModel { Job = job, Boxes = boxes });
        }

        [Needs(Permission.UpdateStatus)]
        public ActionResult BulkStatus()
        {
            return BulkStatusView(new BulkStatusModel());
        }

        [HttpPost, Needs(Permission.UpdateStatus)]
        public ActionResult BulkStatus(BulkStatusModel model)
        {
            if (!ModelState.IsValid) { return BulkStatusView(model); }
            try
            {
                model.Results = new JobService(Db).UpdateMany(CurrentUser, model.Codes, model.StatusCode, model.Location, model.Note, model.HappenedAt);
                ModelState.Remove("Codes");
                model.Codes = null;
            }
            catch (BusinessException error) { ModelState.AddModelError("", error.Message); }
            return BulkStatusView(model);
        }

        /// <summary>Compares actual and volumetric weight. Saves nothing.</summary>
        [Needs(Permission.SeeJobs)]
        public ActionResult Converter()
        {
            return ConverterView(new ConverterModel());
        }

        [HttpPost, Needs(Permission.SeeJobs)]
        public ActionResult Converter(ConverterModel model)
        {
            if (!ModelState.IsValid) { return ConverterView(model); }
            var packages = Inputs(model.Packages);
            ToMetric(packages, model.Inches, model.Pounds);
            try
            {
                model.Result = WeightCalculator.Calculate(packages, model.Divisor, model.RoundUpToKg);
                model.CubicMetres = packages.Sum(p => p.Quantity * p.LengthCm * p.WidthCm * p.HeightCm) / 1000000m;
            }
            catch (BusinessException error) { ModelState.AddModelError("", error.Message); }
            return ConverterView(model);
        }

        [Needs(Permission.CreateJobs)]
        public ActionResult Create(string type)
        {
            if (type == null || !JobService.JobTypes.ContainsKey(type)) { return View("ChooseType"); }
            return FormView("Create", new JobCreateModel
            {
                JobType = type, JobDate = Clock.Now.Date, BranchId = CurrentUser.BranchId, DeclaredCurrency = type == "D" ? "LKR" : "USD",
                OriginAirport = type == "O" ? HomeAirport : null, DestinationAirport = type == "I" ? HomeAirport : null
            }, null);
        }

        [HttpPost, Needs(Permission.CreateJobs)]
        public ActionResult Create(JobCreateModel model)
        {
            if (model.JobType == null || !JobService.JobTypes.ContainsKey(model.JobType)) { return View("ChooseType"); }
            if (!ModelState.IsValid) { return FormView("Create", model, null); }
            try
            {
                var job = new JobService(Db).Create(CurrentUser, ToInput(model), Db.Settings.JobNumberPrefix);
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
            var model = PropertyCopy.To(job, new JobEditModel());
            model.Packages = job.Packages.OrderBy(p => p.Id).Select(p => PropertyCopy.To(p, new PackageRow())).ToList();
            model.Packages.Add(new PackageRow());
            return FormView("Edit", model, job);
        }

        [HttpPost, Needs(Permission.CreateJobs)]
        public ActionResult Edit(int id, JobEditModel model)
        {
            var job = OpenJob(id);
            if (job == null) { return HttpNotFound(); }
            model.JobType = job.JobType;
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
            try { new JobService(Db).UpdateStatus(CurrentUser, id, update.StatusCode, update.Location, update.ReceivedBy, update.Note, update.HappenedAt); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return DetailsView(id, update);
            }
            return RedirectToAction("Details", new { id });
        }

        [HttpPost, Needs(Permission.EditCharges)]
        public ActionResult AddCharge(int id, ChargeInput input)
        {
            return ChangeCharges(id, s => s.Add(CurrentUser, id, input));
        }

        [HttpPost, Needs(Permission.EditCharges)]
        public ActionResult AddFreight(int id)
        {
            return ChangeCharges(id, s => s.AddFreight(CurrentUser, id));
        }

        [HttpPost, Needs(Permission.EditCharges)]
        public ActionResult RemoveCharge(int id, int chargeId)
        {
            return ChangeCharges(id, s => s.Remove(CurrentUser, id, chargeId));
        }

        private ActionResult ChangeCharges(int id, Action<ChargeService> change)
        {
            if (!ModelState.IsValid) { return Message(400, "Not saved", "Enter the quantity, price and exchange rate as numbers."); }
            try { change(new ChargeService(Db)); }
            catch (BusinessException error) { return Message(400, "Not saved", error.Message); }
            return RedirectToAction("Details", new { id });
        }

        /// <summary>Null for people who may not see prices.</summary>
        private JobCostModel Costing(Job job)
        {
            if (!UserLevels.Can(CurrentUser, Permission.SeeCosting)) { return null; }
            var service = new CostingService(Db);
            FillLines(new List<CostLineInput>(), false);
            return new JobCostModel
            {
                Job = job, Totals = service.Rows(CurrentUser, Db.Jobs.Where(j => j.Id == job.Id)).Single(), Estimates = service.Estimates(job.Id), Actual = service.Actual(job.Id),
                CanEdit = UserLevels.Can(CurrentUser, Permission.EditCharges), CanRequest = UserLevels.Can(CurrentUser, Permission.RequestMoney), Suppliers = Suppliers(), Currencies = CurrencyChoices()
            };
        }

        private ChargesModel Charges(Job job)
        {
            if (!UserLevels.Can(CurrentUser, Permission.SeePrices)) { return null; }
            var service = new ChargeService(Db);
            var model = new ChargesModel { JobId = job.Id, CustomerId = job.CustomerId, CanBill = UserLevels.Can(CurrentUser, Permission.EditBilling), Charges = service.For(CurrentUser, job.Id), CanEdit = job.StatusCode != "CANCELLED" && UserLevels.Can(CurrentUser, Permission.EditCharges) };
            var freight = model.Charges.Where(c => c.FromRateCard).ToList();
            if (freight.Count > 0 && freight.All(c => c.InvoiceId == null))
            {
                try
                {
                    var quote = service.Quote(CurrentUser, job);
                    if (quote.Total != freight.Sum(c => c.Amount) || quote.Card.Currency != freight[0].Currency)
                    {
                        model.Warning = "The rate card now gives " + quote.Card.Currency + " " + quote.Total.ToString("N2") + " for this job. Update the freight if the job changed after it was priced.";
                    }
                }
                catch (BusinessException) { } // the card was switched off later, and the saved charge still stands
            }
            if (!model.CanEdit) { return model; }
            model.Codes = ChargeChoices();
            model.BillTo = Payers(job.CustomerId).Select(c => new SelectListItem { Value = c.Value, Text = c.Text, Selected = c.Value == job.CustomerId.ToString() }).ToList();
            model.Currencies = CurrencyChoices();
            return model;
        }

        private static JobFilter Filter(JobListModel model)
        {
            return new JobFilter { Text = model.Search, StatusCode = model.Status, CourierId = model.Courier, From = model.From, To = model.To, Show = model.Show, JobType = model.Type };
        }

        private Job PrintJob(int id)
        {
            return new JobService(Db).VisibleTo(CurrentUser).AsNoTracking()
                .Include(j => j.Service).Include(j => j.Packages).SingleOrDefault(j => j.Id == id);
        }

        private ActionResult BulkStatusView(BulkStatusModel model)
        {
            model.StatusChoices = Db.StatusTypes.AsNoTracking().Where(s => s.IsActive && s.Code != "BOOKED" && s.Code != "DELIVERED").OrderBy(s => s.SortOrder).ToList()
                .Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList();
            return View("BulkStatus", model);
        }

        private ActionResult ConverterView(ConverterModel model)
        {
            AddBlankRows(model.Packages);
            return View("Converter", model);
        }

        private static void AddBlankRows(List<PackageRow> packages)
        {
            if (packages.Count > 50) { packages.RemoveRange(50, packages.Count - 50); }
            while (packages.Count < BlankPackageRows) { packages.Add(new PackageRow()); }
        }

        private static List<PackageInput> Inputs(IEnumerable<PackageRow> rows)
        {
            return rows.Where(p => !p.IsBlank).Take(50).Select(p => new PackageInput
            {
                Quantity = p.Quantity ?? 0, LengthCm = p.LengthCm ?? 0, WidthCm = p.WidthCm ?? 0, HeightCm = p.HeightCm ?? 0, WeightKg = p.WeightKg ?? 0, Description = p.Description
            }).ToList();
        }

        private Job OpenJob(int id)
        {
            return new JobService(Db).VisibleTo(CurrentUser).AsNoTracking()
                .Include(j => j.Status).Include(j => j.Packages).SingleOrDefault(j => j.Id == id);
        }

        private static NewJob ToInput(JobCreateModel model)
        {
            var input = PropertyCopy.To(model, new NewJob());
            input.Packages = Inputs(model.Packages);
            ToMetric(input.Packages, model.Inches, model.Pounds);
            foreach (var p in input.Packages)
            {
                p.LengthCm = decimal.Round(p.LengthCm, 2);
                p.WidthCm = decimal.Round(p.WidthCm, 2);
                p.HeightCm = decimal.Round(p.HeightCm, 2);
                p.WeightKg = decimal.Round(p.WeightKg, 3);
            }
            return input;
        }

        private static void ToMetric(IEnumerable<PackageInput> packages, bool inches, bool pounds)
        {
            var toCm = inches ? 2.54m : 1m;
            var toKg = pounds ? 0.45359237m : 1m;
            foreach (var p in packages)
            {
                p.LengthCm *= toCm;
                p.WidthCm *= toCm;
                p.HeightCm *= toCm;
                p.WeightKg *= toKg;
            }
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
            var type = model.JobType;
            var customerId = job == null ? 0 : job.CustomerId;
            var serviceCode = job == null ? null : job.ServiceCode;
            var branchId = job == null ? 0 : job.BranchId;
            if (job != null) { ViewBag.JobNumber = job.JobNumber; }
            AddBlankRows(model.Packages);
            var places = new PlaceFinder(Db);
            model.Choices = new JobChoices
            {
                Services = Db.ServiceTypes.AsNoTracking().Where(s => (s.IsActive || s.Code == serviceCode) && s.JobType == type).OrderBy(s => s.Name).ToList()
                    .Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList(),
                Customers = Payers(customerId),
                Agents = type == "D" ? null : Db.Customers.AsNoTracking().Where(c => c.IsAgent && c.IsActive).OrderBy(c => c.Name).ToList().Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name + " (" + c.Code + ")" }).ToList(),
                Couriers = Couriers(job == null ? null : job.CourierId),
                Branches = Db.Branches.AsNoTracking().Where(b => b.IsActive || b.Id == branchId).OrderBy(b => b.Id).ToList()
                    .Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList(),
                Countries = type == "D" ? null : Db.Countries.AsNoTracking().OrderBy(c => c.Name).ToList().Select(c => new SelectListItem { Value = c.Code, Text = c.Name }).ToList(),
                Currencies = Db.Currencies.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Code).ToList().Select(c => new SelectListItem { Value = c.Code, Text = c.Code }).ToList(),
                Towns = places.TownNames(),
                Airports = type == "D" ? null : Db.Airports.AsNoTracking().Include(a => a.Country).Where(a => a.IsActive).OrderBy(a => a.City).ToList()
                    .Select(a => new SelectListItem { Value = a.Code, Text = a.City + ", " + a.Country.Name + ", " + a.Name }).ToList(),
                Airlines = type == "D" ? null : Db.Airlines.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Name).ToList().Select(a => new SelectListItem { Value = a.Code, Text = a.Name + " " + a.AwbPrefix }).ToList()
            };
            return View(view, model);
        }

        private ActionResult DetailsView(int id, StatusUpdateModel update)
        {
            var job = new JobService(Db).VisibleTo(CurrentUser).AsNoTracking()
                .Include(j => j.Customer).Include(j => j.Status).Include(j => j.Service).Include(j => j.Courier).Include(j => j.Packages).Include(j => j.Branch).Include(j => j.Agent)
                .SingleOrDefault(j => j.Id == id);
            if (job == null) { return HttpNotFound(); }
            var jobType = job.JobType;
            return View("Details", new JobDetailsModel
            {
                Job = job,
                Charges = Charges(job),
                Costing = Costing(job),
                Update = update,
                Events = Db.JobEvents.AsNoTracking().Include(e => e.Status).Include(e => e.User).Where(e => e.JobId == id).OrderByDescending(e => e.HappenedAt).ThenByDescending(e => e.Id).ToList(),
                CanUpdate = job.Status.Kind != "Done" && UserLevels.Can(CurrentUser, Permission.UpdateStatus),
                CanEdit = job.Status.Kind != "Done" && UserLevels.Can(CurrentUser, Permission.CreateJobs),
                StatusChoices = Db.StatusTypes.AsNoTracking().Where(s => s.IsActive && s.JobTypes.Contains(jobType) && s.Code != "BOOKED").OrderBy(s => s.SortOrder).ToList()
                    .Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList()
            });
        }
    }
}
