using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;

namespace EvokesExpress.Web.Controllers
{
    /// <summary>Every report is one table, shown on a page, on paper or in a file. Each asks for its own permission.</summary>
    public class ReportsController : BaseController
    {
        [Needs(Permission.SeeAllJobs)]
        public ActionResult Index() { return View(ReportService.All.Where(r => UserLevels.Can(CurrentUser, r.Permission)).ToList()); }

        [Needs(Permission.SeeAllJobs)]
        public ActionResult Show(string id, DateTime? from, DateTime? to) { return Read(id, from, to, View); }

        [Needs(Permission.SeeAllJobs)]
        public ActionResult Print(string id, DateTime? from, DateTime? to) { return Read(id, from, to, View); }

        [Needs(Permission.SeeAllJobs)]
        public ActionResult Export(string id, DateTime? from, DateTime? to)
        {
            return Read(id, from, to, report => CsvFile(new List<object[]> { report.Columns.Select(c => (object)c.TrimStart('#')).ToArray() }.Concat(report.Rows.Select(r => r.Cells)), report.Kind.Key));
        }

        private ActionResult Read(string id, DateTime? from, DateTime? to, Func<Report, ActionResult> show)
        {
            var kind = ReportService.All.SingleOrDefault(r => r.Key == id);
            if (kind == null) { return HttpNotFound(); }
            if (!UserLevels.Can(CurrentUser, kind.Permission)) { return Message(403, "Not allowed", "You do not have access to this page."); }
            ModelState.Clear(); // a date that cannot be read falls back to the usual one
            return show(new ReportService(Db).Read(CurrentUser, id, from, to));
        }
    }
}
