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
    /// <summary>What each job earned and cost.</summary>
    public class CostingController : BaseController
    {
        [Needs(Permission.SeeCosting)]
        public ActionResult Index(CostingListModel model)
        {
            Fill(model);
            model.Customers = Payers(model.PartyId);
            return View(model);
        }

        [Needs(Permission.SeeCosting)]
        public ActionResult Export(CostingListModel model)
        {
            Fill(model);
            var rows = new List<object[]> { new object[] { "Job", "Date", "Customer", "Kg", "Expected income", "Not billed", "Expected cost", "Income", "Cost", "Profit", "Margin %" } };
            rows.AddRange(model.Rows.Select(r =>
            {
                var margin = JobCostRow.Margin(r.Income, r.Cost);
                return new object[] { r.JobNumber, r.JobDate, r.Customer, r.Kg, r.ExpectedIncome, r.NotBilled, r.ExpectedCost, r.Income, r.Cost, r.Profit, margin.HasValue ? (object)Math.Round(margin.Value, 1) : "" };
            }));
            return CsvFile(rows, "job-costing");
        }

        [HttpPost, Needs(Permission.SeeCosting)]
        public ActionResult AddEstimate(int id, EstimateInput input) { return Change(id, s => s.AddEstimate(CurrentUser, id, input)); }

        [HttpPost, Needs(Permission.SeeCosting)]
        public ActionResult RemoveEstimate(int id, int estimateId) { return Change(id, s => s.RemoveEstimate(CurrentUser, id, estimateId)); }

        private ActionResult Change(int id, Action<CostingService> change)
        {
            return Try(() =>
            {
                change(new CostingService(Db));
                return RedirectToAction("Details", "Jobs", new { id });
            });
        }

        private void Fill(CostingListModel model)
        {
            model.Complete();
            var jobs = new JobService(Db).VisibleTo(CurrentUser).Where(j => j.JobDate >= model.From && j.JobDate <= model.To);
            if (!string.IsNullOrEmpty(model.Type)) { jobs = jobs.Where(j => j.JobType == model.Type); }
            if (model.PartyId.HasValue) { jobs = jobs.Where(j => j.CustomerId == model.PartyId); }
            model.Rows = new CostingService(Db).Rows(CurrentUser, jobs);
        }
    }
}
