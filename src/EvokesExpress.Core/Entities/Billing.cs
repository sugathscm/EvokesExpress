using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EvokesExpress.Core.Entities
{
    /// <summary>A document that money settles: a customer invoice or a supplier bill.</summary>
    public interface IOpenDocument
    {
        int Id { get; }
        string Number { get; }
        int PartyId { get; }
        DateTime PostedOn { get; }
        DateTime DueOn { get; }
        string Currency { get; }
        decimal Total { get; }
        decimal TotalLkr { get; }
        decimal ExchangeRate { get; }
        decimal Settled { get; set; }
        decimal SettledLkr { get; set; }
        bool IsVoid { get; }
    }

    public class Invoice : IOpenDocument
    {
        public Invoice() { Lines = new List<InvoiceLine>(); }

        public int Id { get; set; }
        public string Number { get; set; }
        /// <summary>False for exempt charges, money paid for the customer, and a company that is not registered for VAT.</summary>
        public bool IsTaxInvoice { get; set; }
        public int PartyId { get; set; }
        public virtual Customer Party { get; set; }
        public int BranchId { get; set; }
        public virtual Branch Branch { get; set; }
        public DateTime PostedOn { get; set; }
        public DateTime SuppliedOn { get; set; }
        public DateTime DueOn { get; set; }
        public string Currency { get; set; }
        public decimal ExchangeRate { get; set; }
        public string PaymentMode { get; set; }
        public string Notes { get; set; }
        public string PartyName { get; set; }
        public string PartyAddress { get; set; }
        public string PartyTin { get; set; }
        public decimal VatRate { get; set; }
        public decimal SsclRate { get; set; }
        public decimal Net { get; set; }
        public decimal Sscl { get; set; }
        public decimal Vat { get; set; }
        public decimal Total { get; set; }
        public decimal TotalLkr { get; set; }
        /// <summary>Paid and credited so far, in the invoice currency.</summary>
        public decimal Settled { get; set; }
        /// <summary>The same at the rate of the invoice.</summary>
        public decimal SettledLkr { get; set; }
        public bool IsVoid { get; set; }
        public string VoidReason { get; set; }
        public int CreatedById { get; set; }
        public virtual User CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
        public virtual ICollection<InvoiceLine> Lines { get; set; }
    }

    public class InvoiceLine
    {
        public int Id { get; set; }
        public int InvoiceId { get; set; }
        public virtual Invoice Invoice { get; set; }
        public int? JobId { get; set; }
        public virtual Job Job { get; set; }
        public string ChargeCode { get; set; }
        public string Description { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public string VatTreatment { get; set; }
        public string IncomeAccount { get; set; }
        public decimal Net { get; set; }
        public decimal Sscl { get; set; }
        public decimal Vat { get; set; }
        public decimal NetLkr { get; set; }
        public decimal SsclLkr { get; set; }
        public decimal VatLkr { get; set; }
    }

    public class CreditNote
    {
        public CreditNote() { Lines = new List<CreditNoteLine>(); }

        public int Id { get; set; }
        public string Number { get; set; }
        public int InvoiceId { get; set; }
        public virtual Invoice Invoice { get; set; }
        public DateTime PostedOn { get; set; }
        public string Reason { get; set; }
        public decimal Net { get; set; }
        public decimal Sscl { get; set; }
        public decimal Vat { get; set; }
        public decimal Total { get; set; }
        public decimal TotalLkr { get; set; }
        public bool IsVoid { get; set; }
        public string VoidReason { get; set; }
        public int CreatedById { get; set; }
        public virtual User CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
        public virtual ICollection<CreditNoteLine> Lines { get; set; }
    }

    public class CreditNoteLine
    {
        public int Id { get; set; }
        public int CreditNoteId { get; set; }
        public virtual CreditNote CreditNote { get; set; }
        public int InvoiceLineId { get; set; }
        public virtual InvoiceLine InvoiceLine { get; set; }
        public decimal Net { get; set; }
        public decimal Sscl { get; set; }
        public decimal Vat { get; set; }
        public decimal NetLkr { get; set; }
        public decimal SsclLkr { get; set; }
        public decimal VatLkr { get; set; }
    }

    /// <summary>Money received from a customer, or paid to a supplier.</summary>
    public class Payment
    {
        public Payment() { Matches = new List<PaymentMatch>(); }

        public int Id { get; set; }
        public string Number { get; set; }
        public bool IsReceipt { get; set; }
        public int PartyId { get; set; }
        public virtual Customer Party { get; set; }
        public int BranchId { get; set; }
        public DateTime PostedOn { get; set; }
        public string Currency { get; set; }
        public decimal ExchangeRate { get; set; }
        public decimal Amount { get; set; }
        /// <summary>Withholding tax kept back by whoever paid. It settles documents too.</summary>
        public decimal TaxWithheld { get; set; }
        public decimal TotalLkr { get; set; }
        public decimal Matched { get; set; }
        /// <summary>At the rate of the payment.</summary>
        public decimal MatchedLkr { get; set; }
        public string AccountCode { get; set; }
        [ForeignKey("AccountCode")] public virtual Account Account { get; set; }
        public string Method { get; set; }
        public string Reference { get; set; }
        public string Notes { get; set; }
        public bool IsVoid { get; set; }
        public string VoidReason { get; set; }
        public int CreatedById { get; set; }
        public virtual User CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
        public virtual ICollection<PaymentMatch> Matches { get; set; }
        [NotMapped] public decimal Unmatched { get { return Amount + TaxWithheld - Matched; } }
    }

    public class PaymentMatch
    {
        public int Id { get; set; }
        public int PaymentId { get; set; }
        public virtual Payment Payment { get; set; }
        public int? InvoiceId { get; set; }
        public virtual Invoice Invoice { get; set; }
        public int? BillId { get; set; }
        public virtual Bill Bill { get; set; }
        /// <summary>The invoice or the bill.</summary>
        [NotMapped] public IOpenDocument Document { get { return (IOpenDocument)Invoice ?? Bill; } }
        public decimal Amount { get; set; }
        public decimal AmountLkr { get; set; }
    }

    /// <summary>COD cash taken from a consignee. It belongs to the customer until it is paid over.</summary>
    public class CodCollection
    {
        public int Id { get; set; }
        public int JobId { get; set; }
        public virtual Job Job { get; set; }
        public int PartyId { get; set; }
        public virtual Customer Party { get; set; }
        public DateTime PostedOn { get; set; }
        public decimal Amount { get; set; }
        public int? RemittanceId { get; set; }
        public virtual CodRemittance Remittance { get; set; }
        public bool IsVoid { get; set; }
        public int CreatedById { get; set; }
        public DateTime CreatedAt { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
    }

    /// <summary>COD money paid over to a customer.</summary>
    public class CodRemittance
    {
        public int Id { get; set; }
        public string Number { get; set; }
        public int PartyId { get; set; }
        public virtual Customer Party { get; set; }
        public DateTime PostedOn { get; set; }
        public decimal Amount { get; set; }
        public string AccountCode { get; set; }
        public string Reference { get; set; }
        public bool IsVoid { get; set; }
        public string VoidReason { get; set; }
        public int CreatedById { get; set; }
        public DateTime CreatedAt { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
    }
}
