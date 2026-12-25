using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class PaymentInput
    {
        public int PartyId { get; set; }
        public DateTime? Date { get; set; }
        public string Currency { get; set; }
        public decimal? ExchangeRate { get; set; }
        public decimal Amount { get; set; }
        public decimal TaxWithheld { get; set; }
        public string AccountCode { get; set; }
        public string Method { get; set; }
        public string Reference { get; set; }
        public int? BranchId { get; set; }
        public string Notes { get; set; }
    }

    /// <summary>Money received from customers settles their invoices, and money paid to suppliers settles their bills, now or later.</summary>
    public class PaymentService
    {
        public static readonly string[] Methods = { "Bank transfer", "Cash", "Cheque", "Card", "Online payment" };
        private readonly EvokesExpressContext _db;
        private readonly LedgerService _ledger;

        public PaymentService(EvokesExpressContext db)
        {
            _db = db;
            _ledger = new LedgerService(db);
        }

        public static string Kind(bool isReceipt) { return isReceipt ? "Receipt" : "Payment"; }
        public static Permission See(bool isReceipt) { return isReceipt ? Permission.SeeBilling : Permission.SeePayables; }
        public static Permission Edit(bool isReceipt) { return isReceipt ? Permission.EditBilling : Permission.EditPayables; }

        /// <summary>The unpaid invoices or bills in one currency, oldest first.</summary>
        public IList<IOpenDocument> Open(bool isReceipt, int partyId, string currency)
        {
            if (!isReceipt) { return _db.Bills.Where(b => b.PartyId == partyId && b.Currency == currency && !b.IsVoid && b.Settled < b.Total).OrderBy(b => b.DueOn).ThenBy(b => b.Id).ToList<IOpenDocument>(); }
            return _db.Invoices.Where(i => i.PartyId == partyId && i.Currency == currency && !i.IsVoid && i.Settled < i.Total).OrderBy(i => i.DueOn).ThenBy(i => i.Id).ToList<IOpenDocument>();
        }

        /// <param name="matches">The amount to settle, by document id. The rest stays unmatched for later.</param>
        public Payment Add(User user, bool isReceipt, PaymentInput input, IDictionary<int, decimal> matches)
        {
            UserLevels.Demand(user, Edit(isReceipt));
            var date = (input.Date ?? Clock.Now).Date;
            _ledger.CheckDate(date);
            var party = _db.Customers.AsNoTracking().SingleOrDefault(c => c.Id == input.PartyId);
            if (party == null) { throw new BusinessException("Choose who from the list."); }
            if (!IsMoney(input.Amount) || input.Amount == 0) { throw new BusinessException("Enter the amount above zero, such as 2500.00."); }
            if (!IsMoney(input.TaxWithheld)) { throw new BusinessException("Enter the withholding tax as an amount."); }
            if (!_db.Accounts.Any(a => a.Code == input.AccountCode && a.IsActive && a.IsCashOrBank)) { throw new BusinessException("Choose a cash or bank account."); }
            if (!Methods.Contains(input.Method)) { throw new BusinessException("Choose a method."); }
            if ((input.Reference ?? "").Length > 60 || (input.Notes ?? "").Length > 255) { throw new BusinessException("The reference or notes are too long."); }
            var wantedBranch = input.BranchId ?? user.BranchId;
            var branch = _db.Branches.Where(b => b.IsActive && (wantedBranch == null || b.Id == wantedBranch)).OrderBy(b => b.Id).Select(b => (int?)b.Id).FirstOrDefault();
            if (branch == null) { throw new BusinessException("Choose a branch."); }
            var rate = ChargeService.Rate(_db, input.Currency, input.ExchangeRate);
            decimal money = PriceService.Money(input.Amount * rate), tax = PriceService.Money(input.TaxWithheld * rate);

            return _db.Together(() =>
            {
                var payment = new Payment
                {
                    IsReceipt = isReceipt, PartyId = party.Id, BranchId = branch.Value, PostedOn = date, Currency = input.Currency, ExchangeRate = rate, Amount = input.Amount, TaxWithheld = input.TaxWithheld,
                    TotalLkr = money + tax, AccountCode = input.AccountCode, Method = input.Method, Reference = Blank(input.Reference), Notes = Blank(input.Notes), CreatedById = user.Id, CreatedAt = Clock.Now,
                    Number = Numbers.Next(_db, (isReceipt ? "RCT" : "PAY") + date.ToString("yy") + "-", 5)
                };
                var gain = Settle(payment, matches);
                _db.Payments.Add(payment);
                _db.Audit(user.Id, Kind(isReceipt).ToLowerInvariant() + ".add", payment.Number + ": " + party.Name + ", " + payment.Currency + " " + payment.Amount.ToString("0.00"));
                _db.SaveChanges();
                _ledger.Post(user, date, Kind(isReceipt), payment.Id, payment.Number, Kind(isReceipt) + " " + payment.Number + ", " + party.Name, new[]
                {
                    Entry(payment, payment.AccountCode, money),
                    Entry(payment, isReceipt ? Accounts.TaxWithheldFromUs : Accounts.TaxWithheldByUs, tax),
                    Entry(payment, isReceipt ? Accounts.Receivables : Accounts.Payables, -(payment.TotalLkr - gain)),
                    Entry(payment, Accounts.ExchangeGain, -gain)
                });
                return payment;
            });
        }

        /// <summary>Settles more documents with money that was not matched yet.</summary>
        public void Match(User user, int paymentId, IDictionary<int, decimal> matches)
        {
            _db.Together(() =>
            {
                var payment = Load(user, paymentId);
                var gain = Settle(payment, matches);
                if (matches.Values.All(v => v == 0)) { throw new BusinessException("Enter an amount to match."); }
                if (gain != 0)
                {
                    _ledger.Post(user, Clock.Now, Kind(payment.IsReceipt), payment.Id, payment.Number, "Exchange difference, " + payment.Number, new[]
                    {
                        Entry(payment, payment.IsReceipt ? Accounts.Receivables : Accounts.Payables, gain), Entry(payment, Accounts.ExchangeGain, -gain)
                    });
                }
                _db.Audit(user.Id, Kind(payment.IsReceipt).ToLowerInvariant() + ".match", payment.Number + ": " + payment.Currency + " " + matches.Values.Sum().ToString("0.00"));
                return payment;
            });
        }

        /// <summary>Cancels a payment. Its documents become unpaid again.</summary>
        public void Void(User user, int paymentId, string reason)
        {
            reason = LedgerService.Reason(reason);
            _db.Together(() =>
            {
                var payment = Load(user, paymentId);
                payment.IsVoid = true;
                payment.VoidReason = reason;
                foreach (var match in payment.Matches)
                {
                    var document = match.Document;
                    document.Settled -= match.Amount;
                    document.SettledLkr -= match.AmountLkr;
                }
                _ledger.ReverseDocument(user, Kind(payment.IsReceipt), payment.Id, reason);
                _db.Audit(user.Id, Kind(payment.IsReceipt).ToLowerInvariant() + ".void", payment.Number + ": " + reason);
                return payment;
            });
        }

        /// <summary>Returns how many more rupees the money is worth than the documents it settles, because the rates differ.</summary>
        private decimal Settle(Payment payment, IDictionary<int, decimal> matches)
        {
            decimal gain = 0;
            var open = Open(payment.IsReceipt, payment.PartyId, payment.Currency);
            foreach (var pair in matches.Where(m => m.Value != 0))
            {
                var document = open.SingleOrDefault(d => d.Id == pair.Key);
                if (document == null) { throw new BusinessException("One of these documents was just paid or changed. Open the page again."); }
                var amount = pair.Value;
                var unpaid = document.Total - document.Settled;
                if (!IsMoney(amount) || amount > unpaid) { throw new BusinessException(document.Number + ": enter up to " + unpaid.ToString("N2") + "."); }
                if (amount > payment.Unmatched) { throw new BusinessException("The matched amounts are more than the money. Lower them, or check the amount."); }
                // The last part takes whatever is left, so that no cents stay behind.
                var atDocument = amount == unpaid ? document.TotalLkr - document.SettledLkr : PriceService.Money(amount * document.ExchangeRate);
                var atPayment = amount == payment.Unmatched ? payment.TotalLkr - payment.MatchedLkr : PriceService.Money(amount * payment.ExchangeRate);
                document.Settled += amount;
                document.SettledLkr += atDocument;
                payment.Matched += amount;
                payment.MatchedLkr += atPayment;
                payment.Matches.Add(new PaymentMatch { InvoiceId = payment.IsReceipt ? document.Id : (int?)null, BillId = payment.IsReceipt ? (int?)null : document.Id, Amount = amount, AmountLkr = atDocument });
                gain += atPayment - atDocument;
            }
            return gain;
        }

        /// <summary>A plus amount is a debit for money in, and a credit for money out.</summary>
        private static JournalLine Entry(Payment payment, string account, decimal amount)
        {
            if (!payment.IsReceipt) { amount = -amount; }
            return new JournalLine { AccountCode = account, CustomerId = payment.PartyId, Debit = amount > 0 ? amount : 0, Credit = amount < 0 ? -amount : 0 };
        }

        private Payment Load(User user, int id)
        {
            var payment = _db.Payments.Include(p => p.Matches.Select(m => m.Invoice)).Include(p => p.Matches.Select(m => m.Bill)).SingleOrDefault(p => p.Id == id);
            if (payment == null) { throw new BusinessException("Not found."); }
            UserLevels.Demand(user, Edit(payment.IsReceipt));
            if (payment.IsVoid) { throw new BusinessException(payment.Number + " is already void."); }
            return payment;
        }

        private static bool IsMoney(decimal value) { return value >= 0 && value <= 99999999999m && decimal.Round(value, 2) == value; }
        private static string Blank(string text) { return string.IsNullOrWhiteSpace(text) ? null : text.Trim(); }
    }
}
