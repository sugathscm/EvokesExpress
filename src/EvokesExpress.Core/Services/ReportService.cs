using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>The dates that a report asks for.</summary>
    public enum ReportDates { Today, AsAt, Period }

    public class ReportKind
    {
        public string Key { get; set; }
        public string Group { get; set; }
        public string Title { get; set; }
        public string About { get; set; }
        public ReportDates Dates { get; set; }
        public Permission Permission { get; set; }
        internal Func<ReportService, DateTime, DateTime, Report> Build { get; set; }
    }

    public class ReportRow
    {
        /// <summary>Text, a date, money (decimal), a weight (double), a count (int), or null.</summary>
        public object[] Cells { get; set; }
        /// <summary>Null, heading or total.</summary>
        public string Style { get; set; }
        /// <summary>The page behind the row, below the start of the site. The first cell that is text links to it.</summary>
        public string Link { get; set; }
    }

    /// <summary>One table that the page, the print and the file share.</summary>
    public class Report
    {
        public Report(params string[] columns)
        {
            Columns = columns;
            Rows = new List<ReportRow>();
        }

        public ReportKind Kind { get; set; }
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        /// <summary>A # at the start marks a column of numbers.</summary>
        public string[] Columns { get; private set; }
        public List<ReportRow> Rows { get; private set; }
        public string Note { get; set; }
        /// <summary>Set when the report and the ledger disagree.</summary>
        public string Warning { get; set; }

        internal void Add(string link, params object[] cells) { Rows.Add(new ReportRow { Link = link, Cells = cells }); }
        internal void Total(params object[] cells) { Rows.Add(new ReportRow { Style = "total", Cells = cells }); }
        internal void Heading(string text) { Rows.Add(new ReportRow { Style = "heading", Cells = new object[] { text } }); }

        internal void Check(decimal report, decimal ledger)
        {
            if (report == ledger) { Note = (Note == null ? "" : Note + " ") + "This agrees with the ledger."; }
            else { Warning = "The ledger shows LKR " + ledger.ToString("N2") + ". They should be the same, so ask for help before using this report."; }
        }
    }

    /// <summary>All money is in rupees and comes from the ledger or from the documents that must agree with it.</summary>
    public class ReportService
    {
        public static readonly ReportKind[] All =
        {
            new ReportKind { Key = "trial-balance", Group = "Accounts", Title = "Trial balance", About = "The balance of every account.", Dates = ReportDates.AsAt, Permission = Permission.SeeAccounts, Build = (s, from, to) => s.TrialBalance(to) },
            new ReportKind { Key = "profit-and-loss", Group = "Accounts", Title = "Profit and loss", About = "Income, job costs, overheads and profit.", Dates = ReportDates.Period, Permission = Permission.SeeAccounts, Build = (s, from, to) => s.ProfitAndLoss(from, to) },
            new ReportKind { Key = "balance-sheet", Group = "Accounts", Title = "Balance sheet", About = "What the company owns and owes.", Dates = ReportDates.AsAt, Permission = Permission.SeeAccounts, Build = (s, from, to) => s.BalanceSheet(to) },
            new ReportKind { Key = "vat-and-sscl", Group = "Accounts", Title = "VAT and SSCL", About = "Tax charged and paid, document by document.", Dates = ReportDates.Period, Permission = Permission.SeeAccounts, Build = (s, from, to) => s.Tax(from, to) },
            new ReportKind { Key = "receivables", Group = "Money", Title = "Receivables aging", About = "What customers owe, by days past the due date.", Permission = Permission.SeeBilling, Build = (s, from, to) => s.Aging(true) },
            new ReportKind { Key = "payables", Group = "Money", Title = "Payables aging", About = "What you owe suppliers, by days past the due date.", Permission = Permission.SeePayables, Build = (s, from, to) => s.Aging(false) },
            new ReportKind { Key = "open-ious", Group = "Money", Title = "Open cash advances", About = "Cash that staff still have to account for.", Permission = Permission.SeeAllRequests, Build = (s, from, to) => s.OpenIous() },
            new ReportKind { Key = "cod", Group = "Money", Title = "Cash on delivery", About = "COD money to collect and to pay over, by customer.", Permission = Permission.SeeBilling, Build = (s, from, to) => s.Cod() },
            new ReportKind { Key = "sales", Group = "Operations", Title = "Sales by customer", About = "Billed income before tax, and jobs booked.", Dates = ReportDates.Period, Permission = Permission.SeeBilling, Build = (s, from, to) => s.Sales(from, to) },
            new ReportKind { Key = "shipments", Group = "Operations", Title = "Shipments by service and status", About = "Jobs, pieces and weight for each service.", Dates = ReportDates.Period, Permission = Permission.SeeAllJobs, Build = (s, from, to) => s.Shipments(from, to) }
        };

        private readonly EvokesExpressContext _db;

        public ReportService(EvokesExpressContext db) { _db = db; }

        public Report Read(User user, string key, DateTime? from, DateTime? to)
        {
            var kind = All.SingleOrDefault(k => k.Key == key);
            if (kind == null) { throw new BusinessException("Choose a report."); }
            UserLevels.Demand(user, kind.Permission);
            var today = Clock.Now.Date;
            var last = kind.Dates != ReportDates.Today && to.HasValue && to.Value.Year > 1999 && to.Value.Year < 2100 ? to.Value.Date : today;
            var first = from.HasValue && from.Value.Year > 1999 && from.Value.Date <= last ? from.Value.Date
                : key == "vat-and-sscl" ? new DateTime(last.Year, (last.Month - 1) / 3 * 3 + 1, 1)
                : key == "profit-and-loss" ? LedgerService.YearStart(last, _db.Settings.YearStartMonth) : new DateTime(last.Year, last.Month, 1);
            var report = kind.Build(this, first, last);
            report.Kind = kind;
            report.From = first;
            report.To = last;
            return report;
        }

        private class AccountTotal
        {
            public Account Account { get; set; }
            /// <summary>Debits less credits.</summary>
            public decimal Net { get; set; }
        }

        private List<AccountTotal> Totals(DateTime? from, DateTime to)
        {
            var lines = _db.JournalLines.Where(l => l.Journal.PostedOn <= to);
            if (from.HasValue) { lines = lines.Where(l => l.Journal.PostedOn >= from); }
            var sums = lines.GroupBy(l => l.AccountCode).Select(g => new { Code = g.Key, Net = g.Sum(l => l.Debit - l.Credit) }).ToDictionary(x => x.Code, x => x.Net);
            return _db.Accounts.AsNoTracking().OrderBy(a => a.Code).ToList().Where(a => sums.ContainsKey(a.Code) && sums[a.Code] != 0).Select(a => new AccountTotal { Account = a, Net = sums[a.Code] }).ToList();
        }

        private static bool IsYearly(Account account) { return account.Type == "Income" || account.Type == "Expense"; }

        /// <summary>What accounts of earlier years earned. Income and expense start again from zero each year, so this part of the balance belongs to the owners.</summary>
        private decimal EarlierProfit(DateTime yearStart) { return -Totals(null, yearStart.AddDays(-1)).Where(t => IsYearly(t.Account)).Sum(t => t.Net); }

        private static string LedgerLink(string account, DateTime from, DateTime to) { return "Ledger?account=" + account + "&from=" + from.ToString("yyyy-MM-dd") + "&to=" + to.ToString("yyyy-MM-dd"); }

        private Report TrialBalance(DateTime date)
        {
            var report = new Report("Code", "Account", "#Debit", "#Credit");
            var start = LedgerService.YearStart(date, _db.Settings.YearStartMonth);
            var rows = Totals(null, date).Where(t => !IsYearly(t.Account)).Concat(Totals(start, date).Where(t => IsYearly(t.Account))).ToList();
            foreach (var t in rows) { report.Add(LedgerLink(t.Account.Code, start, date), t.Account.Code, t.Account.Name, t.Net > 0 ? (object)t.Net : null, t.Net < 0 ? (object)-t.Net : null); }
            var earlier = EarlierProfit(start);
            if (earlier != 0) { report.Add(null, null, "Profit of earlier years", earlier < 0 ? (object)-earlier : null, earlier > 0 ? (object)earlier : null); }
            decimal debit = rows.Where(t => t.Net > 0).Sum(t => t.Net) + Math.Max(-earlier, 0), credit = -rows.Where(t => t.Net < 0).Sum(t => t.Net) + Math.Max(earlier, 0);
            report.Total("Total", null, debit, credit);
            if (debit != credit) { report.Warning = "The two sides differ. Ask for help before using this report."; }
            return report;
        }

        /// <param name="sign">1 for accounts that normally have a debit balance, and -1 for the others.</param>
        private static decimal Section(Report report, IEnumerable<AccountTotal> totals, int sign, DateTime from, DateTime to)
        {
            decimal all = 0;
            foreach (var group in totals.GroupBy(t => t.Account.GroupName))
            {
                report.Heading(group.Key);
                foreach (var t in group) { report.Add(LedgerLink(t.Account.Code, from, to), t.Account.Code + " " + t.Account.Name, t.Net * sign); }
                var sum = group.Sum(t => t.Net * sign);
                report.Add(null, "Total " + char.ToLowerInvariant(group.Key[0]) + group.Key.Substring(1), sum);
                all += sum;
            }
            return all;
        }

        private Report ProfitAndLoss(DateTime from, DateTime to)
        {
            var report = new Report("LKR", "#Amount");
            var totals = Totals(from, to).Where(t => IsYearly(t.Account)).ToList();
            var income = Section(report, totals.Where(t => t.Account.Type == "Income"), -1, from, to);
            report.Total("Total income", income);
            var direct = Section(report, totals.Where(t => t.Account.Type == "Expense" && t.Account.GroupName == "Direct job costs"), 1, from, to);
            report.Total("Gross profit", income - direct);
            var overheads = Section(report, totals.Where(t => t.Account.Type == "Expense" && t.Account.GroupName != "Direct job costs"), 1, from, to);
            report.Total("Net profit before income tax", income - direct - overheads);
            return report;
        }

        private Report BalanceSheet(DateTime date)
        {
            var report = new Report("LKR", "#Amount");
            var start = LedgerService.YearStart(date, _db.Settings.YearStartMonth);
            var totals = Totals(null, date);
            var assets = Section(report, totals.Where(t => t.Account.Type == "Asset"), 1, start, date);
            report.Total("Total assets", assets);
            var liabilities = Section(report, totals.Where(t => t.Account.Type == "Liability"), -1, start, date);
            report.Total("Total liabilities", liabilities);
            var equity = Section(report, totals.Where(t => t.Account.Type == "Equity"), -1, start, date);
            decimal earlier = EarlierProfit(start), profit = -totals.Where(t => IsYearly(t.Account)).Sum(t => t.Net) - earlier;
            report.Heading("Profit kept in the company");
            report.Add(null, "Profit of earlier years", earlier);
            report.Add("Reports/Show/profit-and-loss?from=" + start.ToString("yyyy-MM-dd") + "&to=" + date.ToString("yyyy-MM-dd"), "Profit this year", profit);
            equity += earlier + profit;
            report.Total("Total equity with profit", equity);
            report.Total("Total liabilities and equity", liabilities + equity);
            if (assets != liabilities + equity) { report.Warning = "The balance sheet does not balance. Ask for help before using it."; }
            return report;
        }

        private class TaxRow
        {
            public DateTime Date { get; set; }
            public string Document { get; set; }
            public string Name { get; set; }
            public string Tin { get; set; }
            public decimal Value { get; set; }
            public decimal Zero { get; set; }
            public decimal Sscl { get; set; }
            public decimal Vat { get; set; }
            public string Link { get; set; }
        }

        /// <summary>A document counts on its own date, and its void counts as a minus on the day of the void.</summary>
        private Report Tax(DateTime from, DateTime to)
        {
            var report = new Report("Date", "Document", "Customer or supplier", "TIN", "#Value before VAT", "#Of which zero-rated", "#SSCL", "#VAT");
            var journals = _db.Journals.AsNoTracking().Where(j => j.PostedOn >= from && j.PostedOn <= to && j.DocumentId != null).OrderBy(j => j.PostedOn).ThenBy(j => j.Id);
            var sales = journals.Where(j => j.Kind == "Invoice" || j.Kind == "CreditNote").Select(j => new { j.PostedOn, j.Kind, Id = j.DocumentId.Value, j.Document, IsVoid = j.ReversesId != null }).ToList();
            var invoiceIds = sales.Where(j => j.Kind == "Invoice").Select(j => j.Id).Distinct().ToList();
            var noteIds = sales.Where(j => j.Kind == "CreditNote").Select(j => j.Id).Distinct().ToList();
            var invoices = _db.Invoices.AsNoTracking().Include(i => i.Lines).Where(i => invoiceIds.Contains(i.Id)).ToDictionary(i => i.Id);
            var notes = _db.CreditNotes.AsNoTracking().Include(n => n.Invoice).Include(n => n.Lines.Select(l => l.InvoiceLine)).Where(n => noteIds.Contains(n.Id)).ToDictionary(n => n.Id);
            var output = new List<TaxRow>();
            foreach (var j in sales)
            {
                var note = j.Kind == "CreditNote" ? notes[j.Id] : null;
                var invoice = note == null ? invoices[j.Id] : note.Invoice;
                var lines = note == null ? invoice.Lines.Select(l => new { l.VatTreatment, l.NetLkr, l.SsclLkr, l.VatLkr }).ToList() : note.Lines.Select(l => new { l.InvoiceLine.VatTreatment, l.NetLkr, l.SsclLkr, l.VatLkr }).ToList();
                if (!invoice.IsTaxInvoice && lines.All(l => l.SsclLkr == 0)) { continue; }
                var sign = (note == null ? 1 : -1) * (j.IsVoid ? -1 : 1);
                output.Add(new TaxRow
                {
                    Date = j.PostedOn, Document = j.Document + (j.IsVoid ? " (void)" : ""), Name = invoice.PartyName, Tin = invoice.PartyTin, Value = sign * lines.Sum(l => l.NetLkr + l.SsclLkr),
                    Zero = sign * lines.Where(l => l.VatTreatment == "Zero").Sum(l => l.NetLkr + l.SsclLkr), Sscl = sign * lines.Sum(l => l.SsclLkr), Vat = sign * lines.Sum(l => l.VatLkr),
                    Link = (note == null ? "Invoices" : "CreditNotes") + "/Details/" + j.Id
                });
            }
            var bought = journals.Where(j => (j.Kind == "Bill" || j.Kind == "Request" || j.Kind == "IouBills") && j.Lines.Any(l => l.AccountCode == Accounts.InputVat))
                .Select(j => new { j.PostedOn, j.Kind, Id = j.DocumentId.Value, j.Document, j.Details, IsVoid = j.ReversesId != null, Party = j.Lines.Select(l => l.Customer).FirstOrDefault(c => c != null), Vat = j.Lines.Where(l => l.AccountCode == Accounts.InputVat).Sum(l => l.Debit - l.Credit) }).ToList();
            var input = bought.Select(j => new TaxRow
            {
                Date = j.PostedOn, Document = j.Document + (j.IsVoid ? " (void)" : ""), Name = j.Party == null ? j.Details : j.Party.Name, Tin = j.Party == null ? null : j.Party.VatTin, Vat = j.Vat,
                Value = (j.IsVoid ? -1 : 1) * (_db.CostLines.Where(l => l.Vat > 0 && (j.Kind == "Bill" ? l.BillId == j.Id : j.Kind == "Request" ? l.RequestId == j.Id : l.SettlementId == j.Id)).Sum(l => (decimal?)l.NetLkr) ?? 0),
                Link = j.Kind == "Bill" ? "Bills/Details/" + j.Id : j.Kind == "Request" ? "Requests/Details/" + j.Id : null
            }).ToList();
            TaxSection(report, "Output: tax you charged", "Total output", output);
            TaxSection(report, "Input: tax you paid", "Total input", input);
            report.Total("VAT to pay", null, null, null, null, null, null, output.Sum(r => r.Vat) - input.Sum(r => r.Vat));
            report.Note = "Value before VAT includes SSCL. Journals entered by hand, such as tax payments, are not here. Ask your tax adviser which input VAT you may claim before you file.";
            return report;
        }

        private static void TaxSection(Report report, string title, string total, List<TaxRow> rows)
        {
            report.Heading(title);
            foreach (var r in rows) { report.Add(r.Link, r.Date, r.Document, r.Name, r.Tin, r.Value, r.Zero, r.Sscl, r.Vat); }
            report.Total(total, null, null, null, rows.Sum(r => r.Value), rows.Sum(r => r.Zero), rows.Sum(r => r.Sscl), rows.Sum(r => r.Vat));
        }

        private Report Aging(bool receivables)
        {
            var report = new Report(receivables ? "Customer or agent" : "Supplier or agent", "#Not due", "#1 to 30 days", "#31 to 60", "#61 to 90", "#Over 90", "#Paid, not matched", "#Total");
            var today = Clock.Now.Date;
            var open = receivables ? _db.Invoices.AsNoTracking().Where(i => !i.IsVoid && i.Settled < i.Total).ToList<IOpenDocument>() : _db.Bills.AsNoTracking().Where(b => !b.IsVoid && b.Settled < b.Total).ToList<IOpenDocument>();
            var cells = open.Select(d => new { d.PartyId, Column = Late((today - d.DueOn).Days), Amount = d.TotalLkr - d.SettledLkr })
                .Concat(_db.Payments.Where(p => p.IsReceipt == receivables && !p.IsVoid && p.Matched < p.Amount + p.TaxWithheld).Select(p => new { p.PartyId, Column = 5, Amount = p.MatchedLkr - p.TotalLkr }).ToList()).ToList();
            var ids = cells.Select(c => c.PartyId).Distinct().ToList();
            var names = _db.Customers.Where(c => ids.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Name);
            foreach (var party in cells.GroupBy(c => c.PartyId).OrderBy(g => names[g.Key]))
            {
                var row = new object[] { names[party.Key] }.Concat(Enumerable.Range(0, 6).Select(n => (object)party.Where(c => c.Column == n).Sum(c => c.Amount))).Concat(new object[] { party.Sum(c => c.Amount) }).ToArray();
                report.Add(receivables ? "Statements?partyId=" + party.Key : "Bills?state=Unpaid&search=" + Uri.EscapeDataString(names[party.Key]), row);
            }
            report.Total(new object[] { "Total" }.Concat(Enumerable.Range(0, 6).Select(n => (object)cells.Where(c => c.Column == n).Sum(c => c.Amount))).Concat(new object[] { cells.Sum(c => c.Amount) }).ToArray());
            report.Check(cells.Sum(c => c.Amount), Ledger(receivables ? Accounts.Receivables : Accounts.Payables) * (receivables ? 1 : -1));
            return report;
        }

        private static int Late(int days) { return days <= 0 ? 0 : days <= 30 ? 1 : days <= 60 ? 2 : days <= 90 ? 3 : 4; }

        private decimal Ledger(string account) { return _db.JournalLines.Where(l => l.AccountCode == account).Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0; }

        private Report OpenIous()
        {
            var report = new Report("IOU", "Held by", "Purpose", "Handed out", "Settle by", "#Days late", "#Amount", "#Balance");
            var today = Clock.Now.Date;
            var open = _db.Ious.AsNoTracking().Include(i => i.Holder).Where(i => i.Status == "Issued").OrderBy(i => i.SettleBy).ThenBy(i => i.Id).ToList();
            foreach (var i in open) { report.Add("Ious/Details/" + i.Id, i.Number, i.Holder.FullName, i.Purpose, i.IssuedOn, i.SettleBy, Math.Max((today - i.SettleBy).Days, 0), i.Amount, i.Balance); }
            report.Total("Total", null, null, null, null, null, open.Sum(i => i.Amount), open.Sum(i => i.Balance));
            report.Check(open.Sum(i => i.Balance), Ledger(Accounts.StaffAdvances));
            return report;
        }

        private Report Cod()
        {
            var report = new Report("Customer", "#Jobs to collect", "#Delivered, not handed in", "#Jobs to pay over", "#Handed in, to pay over");
            var service = new CodService(_db);
            var collect = service.ToCollect().GroupBy(j => new { j.CustomerId, j.Customer.Name }).Select(g => new { g.Key.CustomerId, g.Key.Name, Jobs = g.Count(), Amount = g.Sum(j => j.CodAmount) }).ToList();
            var remit = service.ToRemit().GroupBy(c => new { CustomerId = c.PartyId, c.Party.Name }).Select(g => new { g.Key.CustomerId, g.Key.Name, Jobs = g.Count(), Amount = g.Sum(c => c.Amount) }).ToList();
            foreach (var party in collect.Concat(remit).GroupBy(x => new { x.CustomerId, x.Name }).OrderBy(g => g.Key.Name))
            {
                var c = collect.SingleOrDefault(x => x.CustomerId == party.Key.CustomerId);
                var r = remit.SingleOrDefault(x => x.CustomerId == party.Key.CustomerId);
                report.Add("Cod", party.Key.Name, c == null ? 0 : c.Jobs, c == null ? 0m : c.Amount, r == null ? 0 : r.Jobs, r == null ? 0m : r.Amount);
            }
            report.Total("Total", collect.Sum(c => c.Jobs), collect.Sum(c => c.Amount), remit.Sum(r => r.Jobs), remit.Sum(r => r.Amount));
            report.Check(remit.Sum(r => r.Amount), -Ledger(Accounts.CodOwed));
            return report;
        }

        private Report Sales(DateTime from, DateTime to)
        {
            var report = new Report("Customer or agent", "#Jobs booked", "#Chargeable kg", "#Income", "#Share %");
            var income = _db.JournalLines.Where(l => l.CustomerId != null && l.Account.Type == "Income" && (l.Journal.Kind == "Invoice" || l.Journal.Kind == "CreditNote") && l.Journal.PostedOn >= from && l.Journal.PostedOn <= to)
                .GroupBy(l => new { Id = l.CustomerId.Value, l.Customer.Name }).Select(g => new { g.Key.Id, g.Key.Name, Jobs = 0, Kg = 0m, Income = g.Sum(l => l.Credit - l.Debit) }).ToList();
            var jobs = _db.Jobs.Where(j => j.JobDate >= from && j.JobDate <= to && j.StatusCode != "CANCELLED")
                .GroupBy(j => new { Id = j.CustomerId, j.Customer.Name }).Select(g => new { g.Key.Id, g.Key.Name, Jobs = g.Count(), Kg = g.Sum(j => j.ChargeableKg), Income = 0m }).ToList();
            var total = income.Sum(i => i.Income);
            foreach (var g in income.Concat(jobs).GroupBy(x => new { x.Id, x.Name }).OrderByDescending(g => g.Sum(x => x.Income)).ThenBy(g => g.Key.Name))
            {
                var sum = g.Sum(x => x.Income);
                report.Add("Statements?partyId=" + g.Key.Id, g.Key.Name, g.Sum(x => x.Jobs), (double)g.Sum(x => x.Kg), sum, total > 0 ? (object)(double)Math.Round(sum * 100 / total, 1) : null);
            }
            report.Total("Total", jobs.Sum(j => j.Jobs), (double)jobs.Sum(j => j.Kg), total, null);
            report.Note = "Income is what was billed, before tax. Money paid for customers, such as customs duty, is left out.";
            return report;
        }

        private Report Shipments(DateTime from, DateTime to)
        {
            var report = new Report("Service", "#Jobs", "#Pieces", "#Actual kg", "#Chargeable kg", "#Moving", "#With a problem", "#Delivered", "#Returned", "#Cancelled");
            var rows = _db.Jobs.Where(j => j.JobDate >= from && j.JobDate <= to).GroupBy(j => new { j.ServiceCode, j.Service.Name }).Select(g => new
            {
                g.Key.Name, Jobs = g.Count(), Pieces = g.Sum(j => j.Pieces), Actual = g.Sum(j => j.ActualKg), Chargeable = g.Sum(j => j.ChargeableKg), Moving = g.Count(j => j.Status.Kind == "Open"), Problem = g.Count(j => j.Status.Kind == "Exception"),
                Delivered = g.Count(j => j.StatusCode == "DELIVERED"), Returned = g.Count(j => j.StatusCode == "RTO"), Cancelled = g.Count(j => j.StatusCode == "CANCELLED")
            }).OrderBy(r => r.Name).ToList();
            foreach (var r in rows) { report.Add(null, r.Name, r.Jobs, r.Pieces, (double)r.Actual, (double)r.Chargeable, r.Moving, r.Problem, r.Delivered, r.Returned, r.Cancelled); }
            report.Total("Total", rows.Sum(r => r.Jobs), rows.Sum(r => r.Pieces), (double)rows.Sum(r => r.Actual), (double)rows.Sum(r => r.Chargeable), rows.Sum(r => r.Moving), rows.Sum(r => r.Problem), rows.Sum(r => r.Delivered), rows.Sum(r => r.Returned), rows.Sum(r => r.Cancelled));
            return report;
        }

        /// <summary>Money figures for the first page. Each is there only for people who may see it.</summary>
        public IList<Figure> Figures(User user)
        {
            var figures = new List<Figure>();
            var today = Clock.Now.Date;
            if (UserLevels.Can(user, Permission.SeeBilling))
            {
                figures.Add(new Figure("Not billed", PriceService.Money(_db.JobCharges.Where(c => c.InvoiceId == null).Sum(c => (decimal?)(c.Amount * c.ExchangeRate)) ?? 0), "Invoices/Unbilled"));
                figures.Add(new Figure("Customers owe", Ledger(Accounts.Receivables), "Reports/Show/receivables"));
                figures.Add(new Figure("Overdue", _db.Invoices.Where(i => !i.IsVoid && i.Settled < i.Total && i.DueOn < today).Sum(i => (decimal?)(i.TotalLkr - i.SettledLkr)) ?? 0, "Invoices?state=Overdue"));
            }
            if (UserLevels.Can(user, Permission.SeePayables)) { figures.Add(new Figure("You owe suppliers", -Ledger(Accounts.Payables), "Reports/Show/payables")); }
            if (UserLevels.Can(user, Permission.SeeAccounts))
            {
                figures.AddRange(_db.JournalLines.Where(l => l.Account.IsCashOrBank).GroupBy(l => new { l.AccountCode, l.Account.Name }).Select(g => new { g.Key.AccountCode, g.Key.Name, Net = g.Sum(l => l.Debit - l.Credit) }).Where(x => x.Net != 0)
                    .OrderBy(x => x.AccountCode).ToList().Select(x => new Figure(x.Name.Replace(" (LKR)", ""), x.Net, "Ledger?account=" + x.AccountCode)));
            }
            return figures;
        }

        /// <summary>Requests that wait for this person: to approve, to pay, or to settle their own advance.</summary>
        public IList<ToDo> Waiting(User user)
        {
            var list = new List<ToDo>();
            var today = Clock.Now.Date;
            if (UserLevels.Can(user, Permission.ApproveRequests))
            {
                var limit = user.Role == UserLevels.Administrator ? decimal.MaxValue : user.Level.ApprovalLimit;
                var ious = _db.Ious.AsNoTracking().Include(i => i.Holder).Where(i => i.Status == "Waiting" && i.RequestedById != user.Id && i.HolderId != user.Id).ToList();
                list.AddRange(ious.Where(i => i.Amount <= limit).Select(i => Advance("Approve cash advance", i)));
                var requests = _db.PaymentRequests.AsNoTracking().Where(r => r.Status == "Waiting" && r.RequestedById != user.Id).ToList();
                list.AddRange(requests.Where(r => r.TotalLkr <= limit).Select(r => Payment("Approve payment", r)));
            }
            if (UserLevels.Can(user, Permission.PayRequests))
            {
                list.AddRange(_db.Ious.AsNoTracking().Include(i => i.Holder).Where(i => i.Status == "Approved").ToList().Select(i => Advance("Hand out cash", i)));
                list.AddRange(_db.PaymentRequests.AsNoTracking().Where(r => r.Status == "Approved").ToList().Select(r => Payment("Pay request", r)));
            }
            if (UserLevels.Can(user, Permission.RequestMoney))
            {
                list.AddRange(_db.Ious.AsNoTracking().Include(i => i.Holder).Where(i => i.Status == "Issued" && i.HolderId == user.Id && i.SettleBy <= today).ToList().Select(i => Advance("Hand in your bills", i)));
            }
            return list;
        }

        private static ToDo Advance(string task, Iou iou) { return new ToDo { Task = task, Number = iou.Number, Details = iou.Holder.FullName + ": " + iou.Purpose, Currency = "LKR", Amount = iou.IssuedOn.HasValue ? iou.Balance : iou.Amount, Link = "Ious/Details/" + iou.Id }; }
        private static ToDo Payment(string task, PaymentRequest request) { return new ToDo { Task = task, Number = request.Number, Details = request.PayTo + ": " + request.Purpose, Currency = request.Currency, Amount = request.Total, Link = "Requests/Details/" + request.Id }; }
    }

    public class Figure
    {
        public Figure(string name, decimal amount, string link)
        {
            Name = name;
            Amount = amount;
            Link = link;
        }

        public string Name { get; private set; }
        public decimal Amount { get; private set; }
        public string Link { get; private set; }
    }

    public class ToDo
    {
        public string Task { get; set; }
        public string Number { get; set; }
        public string Details { get; set; }
        public string Currency { get; set; }
        public decimal Amount { get; set; }
        public string Link { get; set; }
    }
}
