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
    /// <summary>What a customer was charged and paid, in rupees, straight from the ledger.</summary>
    public class StatementsController : BaseController
    {
        [Needs(Permission.SeeBilling)]
        public ActionResult Index(StatementModel model)
        {
            Fill(model);
            model.Customers = Payers(model.PartyId);
            return View(model);
        }

        [Needs(Permission.SeeBilling)]
        public ActionResult Print(StatementModel model)
        {
            Fill(model);
            return model.Party == null ? (ActionResult)HttpNotFound() : View(model);
        }

        [Needs(Permission.SeeBilling)]
        public ActionResult Export(StatementModel model)
        {
            Fill(model);
            if (model.Party == null) { return HttpNotFound(); }
            var rows = new List<object[]> { new object[] { "Date", "Document", "Details", "Charged", "Paid or credited", "Balance LKR" }, new object[] { model.From, "", "Balance brought forward", "", "", model.Opening } };
            rows.AddRange(model.Rows.Select(r => new object[] { r.Date, r.Document, r.Details, r.Charged, r.Paid, r.Balance }));
            return CsvFile(rows, "statement-" + model.Party.Code);
        }

        private void Fill(StatementModel model)
        {
            model.Complete();
            model.Party = Db.Customers.AsNoTracking().SingleOrDefault(c => c.Id == model.PartyId);
            if (model.Party == null) { return; }
            var lines = Db.JournalLines.AsNoTracking().Where(l => l.AccountCode == Accounts.Receivables && l.CustomerId == model.PartyId);
            model.Opening = lines.Where(l => l.Journal.PostedOn < model.From).Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0;
            var balance = model.Opening;
            model.Rows = lines.Include(l => l.Journal).Where(l => l.Journal.PostedOn >= model.From && l.Journal.PostedOn <= model.To).OrderBy(l => l.Journal.PostedOn).ThenBy(l => l.Id).ToList()
                .Select(l => new StatementRow { Date = l.Journal.PostedOn, Document = l.Journal.Document, Details = l.Journal.Details, Charged = l.Debit, Paid = l.Credit, Balance = balance += l.Debit - l.Credit }).ToList();
            model.Closing = balance;
        }
    }
}
