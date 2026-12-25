using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Globalization;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>What the user fills in for an invoice. Blank fields get their usual value.</summary>
    public class InvoiceInput
    {
        public int PartyId { get; set; }
        public DateTime? Date { get; set; }
        public DateTime? SupplyDate { get; set; }
        public DateTime? DueDate { get; set; }
        public string Currency { get; set; }
        public decimal? ExchangeRate { get; set; }
        public int? BranchId { get; set; }
        public string PaymentMode { get; set; }
        public string Notes { get; set; }
    }

    public class InvoiceLineInput
    {
        public string ChargeCode { get; set; }
        public string Description { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? UnitPrice { get; set; }
    }

    /// <summary>Invoices and credit notes.</summary>
    public class BillingService
    {
        public static readonly string[] PaymentModes = { "Bank transfer", "Cash", "Cheque", "Card", "Online payment" };
        private readonly EvokesExpressContext _db;
        private readonly LedgerService _ledger;

        public BillingService(EvokesExpressContext db)
        {
            _db = db;
            _ledger = new LedgerService(db);
        }

        /// <summary>What a customer owes in rupees: unpaid invoices and charges not billed yet, before tax.</summary>
        public static decimal Owed(EvokesExpressContext db, int partyId)
        {
            return (db.Invoices.Where(i => i.PartyId == partyId && !i.IsVoid).Sum(i => (decimal?)(i.TotalLkr - i.SettledLkr)) ?? 0)
                + (db.JobCharges.Where(c => c.BillToId == partyId && c.InvoiceId == null).Sum(c => (decimal?)(c.Amount * c.ExchangeRate)) ?? 0)
                - (db.Payments.Where(p => p.PartyId == partyId && p.IsReceipt && !p.IsVoid).Sum(p => (decimal?)(p.TotalLkr - p.MatchedLkr)) ?? 0);
        }

        /// <summary>Bills charges from jobs. Exempt charges and money paid for the customer go on a separate plain invoice, so this can make two.</summary>
        public IList<Invoice> BillCharges(User user, InvoiceInput input, ICollection<int> chargeIds)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            return _db.Together(() =>
            {
                var charges = _db.JobCharges.Include(c => c.ChargeCode).Where(c => chargeIds.Contains(c.Id)).OrderBy(c => c.JobId).ThenBy(c => c.Id).ToList();
                if (charges.Count == 0) { throw new BusinessException("Tick at least one charge."); }
                if (charges.Count != chargeIds.Distinct().Count() || charges.Any(c => c.BillToId != input.PartyId || c.InvoiceId != null)) { throw new BusinessException("One of these charges was just billed or changed. Open the page again."); }
                var draft = Draft(user, input);
                return charges.GroupBy(c => OnTaxInvoice(c.VatTreatment)).OrderByDescending(g => g.Key).Select(group =>
                {
                    var lines = group.Select(c =>
                    {
                        var factor = c.Currency == draft.Currency ? 1 : c.ExchangeRate / draft.ExchangeRate;
                        return Line(draft, c.JobId, c.ChargeCodeId, c.ChargeCode.IncomeAccount, c.Description, c.Quantity, PriceService.Money(c.UnitPrice * factor), PriceService.Money(c.Amount * factor), c.VatTreatment, c.AddSscl);
                    });
                    var invoice = Save(user, draft, group.Key, lines.ToList());
                    foreach (var charge in group) { charge.InvoiceId = invoice.Id; }
                    return invoice;
                }).ToList();
            });
        }

        /// <summary>Bills something that is not on a job, such as an opening balance.</summary>
        public IList<Invoice> BillOther(User user, InvoiceInput input, IEnumerable<InvoiceLineInput> lines)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            return _db.Together(() =>
            {
                var draft = Draft(user, input);
                var made = new List<InvoiceLine>();
                foreach (var l in lines.Where(l => !string.IsNullOrEmpty(l.ChargeCode) || l.UnitPrice.HasValue || !string.IsNullOrWhiteSpace(l.Description)))
                {
                    var name = "Line " + (made.Count + 1) + ": ";
                    var code = _db.ChargeCodes.AsNoTracking().SingleOrDefault(c => c.Code == l.ChargeCode && c.IsActive);
                    if (code == null) { throw new BusinessException(name + "choose a charge."); }
                    decimal quantity = l.Quantity ?? 1, price = l.UnitPrice ?? 0;
                    if (quantity <= 0 || quantity > 999999 || decimal.Round(quantity, 3) != quantity) { throw new BusinessException(name + "enter a quantity above zero."); }
                    if (price <= 0 || price > 9999999999m || decimal.Round(price, 2) != price) { throw new BusinessException(name + "enter a price above zero, such as 2500.00."); }
                    var text = string.IsNullOrWhiteSpace(l.Description) ? code.Name : l.Description.Trim();
                    if (text.Length > 150) { throw new BusinessException(name + "the description is too long."); }
                    made.Add(Line(draft, null, code.Code, code.IncomeAccount, text, quantity, price, PriceService.Money(quantity * price), code.VatTreatment, code.AddSscl));
                }
                if (made.Count == 0) { throw new BusinessException("Enter at least one line."); }
                return made.GroupBy(l => OnTaxInvoice(l.VatTreatment)).OrderByDescending(g => g.Key).Select(g => Save(user, draft, g.Key, g.ToList())).ToList();
            });
        }

        /// <summary>Cancels an unpaid invoice. Its charges can then be billed again. The number is never used twice.</summary>
        public void Void(User user, int invoiceId, string reason)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            reason = LedgerService.Reason(reason);
            _db.Together(() =>
            {
                var invoice = Open(invoiceId);
                if (invoice.Settled != 0) { throw new BusinessException("Void the receipts and credit notes of this invoice first."); }
                invoice.IsVoid = true;
                invoice.VoidReason = reason;
                foreach (var charge in _db.JobCharges.Where(c => c.InvoiceId == invoiceId)) { charge.InvoiceId = null; }
                _ledger.ReverseDocument(user, "Invoice", invoiceId, reason);
                _db.Audit(user.Id, "invoice.void", invoice.Number + ": " + reason);
                return invoice;
            });
        }

        /// <param name="credits">The amount before tax to credit, by invoice line id. Tax follows by itself.</param>
        public CreditNote Credit(User user, int invoiceId, DateTime date, string reason, IDictionary<int, decimal> credits)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            reason = LedgerService.Reason(reason);
            return _db.Together(() =>
            {
                var invoice = Open(invoiceId);
                if (date.Date < invoice.PostedOn) { throw new BusinessException("The credit note cannot be dated before the invoice."); }
                var note = new CreditNote { InvoiceId = invoiceId, PostedOn = date.Date, Reason = reason, CreatedById = user.Id, CreatedAt = Clock.Now };
                foreach (var line in invoice.Lines.OrderBy(l => l.Id))
                {
                    decimal net;
                    if (!credits.TryGetValue(line.Id, out net) || net == 0) { continue; }
                    var left = Left(line);
                    if (net < 0 || decimal.Round(net, 2) != net || net > left.Net) { throw new BusinessException(line.Description + ": credit up to " + left.Net.ToString("N2") + "."); }
                    if (net == left.Net) { note.Lines.Add(left); }
                    else
                    {
                        var share = net / line.Net;
                        note.Lines.Add(new CreditNoteLine
                        {
                            InvoiceLineId = line.Id, Net = net, Sscl = PriceService.Money(line.Sscl * share), Vat = PriceService.Money(line.Vat * share),
                            NetLkr = PriceService.Money(line.NetLkr * share), SsclLkr = PriceService.Money(line.SsclLkr * share), VatLkr = PriceService.Money(line.VatLkr * share)
                        });
                    }
                }
                if (note.Lines.Count == 0) { throw new BusinessException("Enter an amount to credit."); }
                note.Net = note.Lines.Sum(l => l.Net);
                note.Sscl = note.Lines.Sum(l => l.Sscl);
                note.Vat = note.Lines.Sum(l => l.Vat);
                note.Total = note.Net + note.Sscl + note.Vat;
                note.TotalLkr = note.Lines.Sum(l => l.NetLkr + l.SsclLkr + l.VatLkr);
                var unpaid = invoice.Total - invoice.Settled;
                if (note.Total > unpaid) { throw new BusinessException("Only " + unpaid.ToString("N2") + " of this invoice is unpaid. Void the receipt first, then match it again."); }
                note.Number = Numbers.Next(_db, "CN" + date.ToString("yy") + "-", 5);
                _db.CreditNotes.Add(note);
                invoice.Settled += note.Total;
                invoice.SettledLkr += note.TotalLkr;
                _db.Audit(user.Id, "creditnote.add", note.Number + " for " + invoice.Number + ": " + invoice.Currency + " " + note.Total.ToString("0.00") + ", " + reason);
                _db.SaveChanges();
                var entries = new List<JournalLine> { new JournalLine { AccountCode = Accounts.Receivables, CustomerId = invoice.PartyId, Credit = note.TotalLkr } };
                foreach (var l in note.Lines)
                {
                    var from = invoice.Lines.Single(x => x.Id == l.InvoiceLineId);
                    entries.Add(new JournalLine { AccountCode = from.IncomeAccount, JobId = from.JobId, CustomerId = invoice.PartyId, Details = from.Description, Debit = l.NetLkr });
                }
                entries.Add(new JournalLine { AccountCode = Accounts.Sscl, Debit = note.Lines.Sum(l => l.SsclLkr) });
                entries.Add(new JournalLine { AccountCode = Accounts.OutputVat, Debit = note.Lines.Sum(l => l.VatLkr) });
                _ledger.Post(user, date, "CreditNote", note.Id, note.Number, "Credit note " + note.Number + " for " + invoice.Number, entries);
                return note;
            });
        }

        public void VoidCredit(User user, int creditNoteId, string reason)
        {
            UserLevels.Demand(user, Permission.EditBilling);
            reason = LedgerService.Reason(reason);
            _db.Together(() =>
            {
                var note = _db.CreditNotes.Include(n => n.Invoice).SingleOrDefault(n => n.Id == creditNoteId);
                if (note == null || note.IsVoid) { throw new BusinessException("This credit note is already void."); }
                note.IsVoid = true;
                note.VoidReason = reason;
                note.Invoice.Settled -= note.Total;
                note.Invoice.SettledLkr -= note.TotalLkr;
                _ledger.ReverseDocument(user, "CreditNote", note.Id, reason);
                _db.Audit(user.Id, "creditnote.void", note.Number + ": " + reason);
                return note;
            });
        }

        /// <summary>What is left to credit on a line.</summary>
        public CreditNoteLine Left(InvoiceLine line)
        {
            var used = _db.CreditNoteLines.AsNoTracking().Where(l => l.InvoiceLineId == line.Id && !l.CreditNote.IsVoid).ToList();
            return new CreditNoteLine
            {
                InvoiceLineId = line.Id, Net = line.Net - used.Sum(l => l.Net), Sscl = line.Sscl - used.Sum(l => l.Sscl), Vat = line.Vat - used.Sum(l => l.Vat),
                NetLkr = line.NetLkr - used.Sum(l => l.NetLkr), SsclLkr = line.SsclLkr - used.Sum(l => l.SsclLkr), VatLkr = line.VatLkr - used.Sum(l => l.VatLkr)
            };
        }

        public static string State(IOpenDocument document)
        {
            if (document.IsVoid) { return "Void"; }
            if (document.Settled == document.Total) { return "Paid"; }
            if (document.DueOn < Clock.Now.Date) { return "Overdue"; }
            return document.Settled > 0 ? "Part paid" : "Open";
        }

        /// <summary>Exempt charges and money paid for the customer may not be on a tax invoice.</summary>
        private bool OnTaxInvoice(string vatTreatment)
        {
            return _db.Settings.VatTin != null && (vatTreatment == "Standard" || vatTreatment == "Zero");
        }

        private Invoice Open(int id)
        {
            var invoice = _db.Invoices.Include(i => i.Lines).SingleOrDefault(i => i.Id == id);
            if (invoice == null) { throw new BusinessException("Invoice not found."); }
            if (invoice.IsVoid) { throw new BusinessException("This invoice is void."); }
            return invoice;
        }

        /// <summary>Checks the heading of an invoice and fills in the usual values.</summary>
        private Invoice Draft(User user, InvoiceInput input)
        {
            var party = _db.Customers.AsNoTracking().SingleOrDefault(c => c.Id == input.PartyId && (c.IsCustomer || c.IsAgent));
            if (party == null) { throw new BusinessException("Choose a customer."); }
            var date = (input.Date ?? Clock.Now).Date;
            _ledger.CheckDate(date);
            var supply = (input.SupplyDate ?? date).Date;
            if (supply > date.AddDays(31) || supply < date.AddYears(-1)) { throw new BusinessException("Check the date of supply."); }
            var due = (input.DueDate ?? date.AddDays(party.BillingModel == "Cash" ? 0 : party.CreditDays)).Date;
            if (due < date || due > date.AddYears(1)) { throw new BusinessException("The due date must be on or after the invoice date, within a year."); }
            var currency = string.IsNullOrEmpty(input.Currency) ? party.BillingCurrency : input.Currency;
            var branch = input.BranchId ?? user.BranchId;
            var found = _db.Branches.AsNoTracking().Where(b => b.IsActive && (branch == null || b.Id == branch)).OrderBy(b => b.Id).FirstOrDefault();
            if (found == null) { throw new BusinessException("Choose a branch."); }
            var mode = string.IsNullOrEmpty(input.PaymentMode) ? PaymentModes[0] : input.PaymentMode;
            if (!PaymentModes.Contains(mode)) { throw new BusinessException("Choose a mode of payment."); }
            var notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
            if (notes != null && notes.Length > 500) { throw new BusinessException("The notes are too long."); }
            var settings = _db.Settings;
            var country = party.CountryCode == "LK" ? null : _db.Countries.Where(c => c.Code == party.CountryCode).Select(c => c.Name).Single();
            var address = string.Join(", ", new[] { party.Address, party.City, party.PostalCode, country }.Where(x => !string.IsNullOrWhiteSpace(x)));
            return new Invoice
            {
                PartyId = party.Id, PartyName = party.Name, PartyAddress = address.Length == 0 ? null : address, PartyTin = party.VatTin, BranchId = found.Id, PostedOn = date, SuppliedOn = supply, DueOn = due,
                Currency = currency, ExchangeRate = ChargeService.Rate(_db, currency, input.ExchangeRate), PaymentMode = mode, Notes = notes,
                // Tax is charged only with a registration number in the company settings.
                VatRate = settings.VatTin == null ? 0 : settings.VatRate, SsclRate = settings.SsclNumber == null ? 0 : settings.SsclRate, CreatedById = user.Id, CreatedAt = Clock.Now
            };
        }

        /// <summary>VAT is worked out on the value with SSCL.</summary>
        private static InvoiceLine Line(Invoice draft, int? jobId, string code, string account, string text, decimal quantity, decimal price, decimal net, string vat, bool addSscl)
        {
            var sscl = addSscl ? PriceService.Money(net * draft.SsclRate / 100) : 0;
            var tax = vat == "Standard" ? PriceService.Money((net + sscl) * draft.VatRate / 100) : 0;
            return new InvoiceLine
            {
                JobId = jobId, ChargeCode = code, IncomeAccount = account, Description = text, Quantity = quantity, UnitPrice = price, VatTreatment = vat, Net = net, Sscl = sscl, Vat = tax,
                NetLkr = PriceService.Money(net * draft.ExchangeRate), SsclLkr = PriceService.Money(sscl * draft.ExchangeRate), VatLkr = PriceService.Money(tax * draft.ExchangeRate)
            };
        }

        private Invoice Save(User user, Invoice draft, bool isTax, IList<InvoiceLine> lines)
        {
            var invoice = new Invoice
            {
                IsTaxInvoice = isTax, PartyId = draft.PartyId, PartyName = draft.PartyName, PartyAddress = draft.PartyAddress, PartyTin = draft.PartyTin, BranchId = draft.BranchId, PostedOn = draft.PostedOn,
                SuppliedOn = draft.SuppliedOn, DueOn = draft.DueOn, Currency = draft.Currency, ExchangeRate = draft.ExchangeRate, PaymentMode = draft.PaymentMode, Notes = draft.Notes,
                VatRate = draft.VatRate, SsclRate = draft.SsclRate, CreatedById = draft.CreatedById, CreatedAt = draft.CreatedAt
            };
            foreach (var line in lines) { invoice.Lines.Add(line); }
            invoice.Net = lines.Sum(l => l.Net);
            invoice.Sscl = lines.Sum(l => l.Sscl);
            invoice.Vat = lines.Sum(l => l.Vat);
            invoice.Total = invoice.Net + invoice.Sscl + invoice.Vat;
            invoice.TotalLkr = lines.Sum(l => l.NetLkr + l.SsclLkr + l.VatLkr);
            if (isTax)
            {
                // The form set by Inland Revenue: 26DEC_HO_00001. The last part carries on from month to month.
                var branch = _db.Branches.Where(b => b.Id == invoice.BranchId).Select(b => b.Code).Single();
                invoice.Number = invoice.PostedOn.ToString("yyMMM", CultureInfo.InvariantCulture).ToUpperInvariant() + "_" + branch.Replace("-", "") + "_" + Numbers.NextValue(_db, "TAX_" + branch).ToString("D5");
            }
            else { invoice.Number = Numbers.Next(_db, "INV" + invoice.PostedOn.ToString("yy") + "-", 5); }
            _db.Invoices.Add(invoice);
            _db.Audit(user.Id, "invoice.add", invoice.Number + ": " + invoice.PartyName + ", " + invoice.Currency + " " + invoice.Total.ToString("0.00"));
            _db.SaveChanges(); // gives the invoice its id
            var entries = new List<JournalLine> { new JournalLine { AccountCode = Accounts.Receivables, CustomerId = invoice.PartyId, Debit = invoice.TotalLkr } };
            entries.AddRange(lines.Select(l => new JournalLine { AccountCode = l.IncomeAccount, JobId = l.JobId, CustomerId = invoice.PartyId, Details = l.Description, Credit = l.NetLkr }));
            entries.Add(new JournalLine { AccountCode = Accounts.Sscl, Credit = lines.Sum(l => l.SsclLkr) });
            entries.Add(new JournalLine { AccountCode = Accounts.OutputVat, Credit = lines.Sum(l => l.VatLkr) });
            _ledger.Post(user, invoice.PostedOn, "Invoice", invoice.Id, invoice.Number, "Invoice " + invoice.Number + ", " + invoice.PartyName, entries);
            return invoice;
        }
    }
}
