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
    /// <summary>Cash on delivery: handed in by couriers, then paid over to customers.</summary>
    public class CodController : BaseController
    {
        [Needs(Permission.SeeBilling)]
        public ActionResult Index()
        {
            var service = new CodService(Db);
            return View(new CodModel
            {
                ToCollect = service.ToCollect().AsNoTracking().Include(j => j.Customer).Include(j => j.Courier).OrderBy(j => j.JobDate).ThenBy(j => j.Id).ToList(),
                ToRemit = service.ToRemit().AsNoTracking().Include(c => c.Job).Include(c => c.Party).OrderBy(c => c.Party.Name).ThenBy(c => c.PostedOn).ToList(),
                Remittances = Db.CodRemittances.AsNoTracking().Include(r => r.Party).OrderByDescending(r => r.Id).Take(50).ToList(),
                AccountChoices = MoneyAccounts(), CanEdit = UserLevels.Can(CurrentUser, Permission.EditBilling)
            });
        }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult Collect(DateTime? date, List<int> ticked)
        {
            return Done("Cash recorded.", () => new CodService(Db).Collect(CurrentUser, ticked ?? new List<int>(), date ?? Clock.Now));
        }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult Remit(int partyId, DateTime? date, string accountCode, string reference, List<int> ticked)
        {
            return Done("Paid over.", () => new CodService(Db).Remit(CurrentUser, partyId, ticked ?? new List<int>(), date ?? Clock.Now, accountCode, reference));
        }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult Undo(int id, string reason) { return Done("Undone.", () => new CodService(Db).UndoCollect(CurrentUser, id, reason)); }

        [HttpPost, Needs(Permission.EditBilling)]
        public ActionResult Void(int id, string reason) { return Done("Voided.", () => new CodService(Db).VoidRemittance(CurrentUser, id, reason)); }

        private ActionResult Done(string notice, Action change)
        {
            return Try(() =>
            {
                change();
                TempData["Notice"] = notice;
                return RedirectToAction("Index");
            });
        }
    }
}
