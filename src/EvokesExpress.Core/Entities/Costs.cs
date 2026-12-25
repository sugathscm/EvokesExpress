using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EvokesExpress.Core.Entities
{
    /// <summary>What a group of users may do.</summary>
    public class UserLevel
    {
        [Key] public string Name { get; set; }
        public string Description { get; set; }
        /// <summary>The largest request, in rupees, that this level can approve.</summary>
        public decimal ApprovalLimit { get; set; }
        /// <summary>Names of permissions, with spaces between them.</summary>
        public string Permissions { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
    }

    /// <summary>A cost on a settlement, a request or a bill.</summary>
    public class CostLine
    {
        public int Id { get; set; }
        public int? SettlementId { get; set; }
        public int? RequestId { get; set; }
        public int? BillId { get; set; }
        public string AccountCode { get; set; }
        [ForeignKey("AccountCode")] public virtual Account Account { get; set; }
        public int? JobId { get; set; }
        public virtual Job Job { get; set; }
        public string Description { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Net { get; set; }
        public decimal Vat { get; set; }
        public decimal NetLkr { get; set; }
        public decimal VatLkr { get; set; }
    }

    /// <summary>A cash advance to a staff member, in rupees.</summary>
    public class Iou
    {
        public Iou() { Settlements = new List<IouSettlement>(); }

        public int Id { get; set; }
        public string Number { get; set; }
        public int HolderId { get; set; }
        public virtual User Holder { get; set; }
        public decimal Amount { get; set; }
        public string Purpose { get; set; }
        public int? JobId { get; set; }
        public virtual Job Job { get; set; }
        public DateTime SettleBy { get; set; }
        /// <summary>Waiting, Approved, Rejected, Cancelled, Issued or Settled.</summary>
        public string Status { get; set; }
        public int RequestedById { get; set; }
        public virtual User RequestedBy { get; set; }
        public DateTime RequestedAt { get; set; }
        public int? DecidedById { get; set; }
        public virtual User DecidedBy { get; set; }
        public DateTime? DecidedAt { get; set; }
        public string DecisionNote { get; set; }
        public DateTime? IssuedOn { get; set; }
        public string IssuedFrom { get; set; }
        [ForeignKey("IssuedFrom")] public virtual Account IssuedAccount { get; set; }
        public decimal Settled { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
        public virtual ICollection<IouSettlement> Settlements { get; set; }
        /// <summary>Cash the holder still has to account for.</summary>
        [NotMapped] public decimal Balance { get { return IssuedOn.HasValue ? Amount - Settled : 0; } }
    }

    public class IouSettlement
    {
        public IouSettlement() { Lines = new List<CostLine>(); }

        public int Id { get; set; }
        public int IouId { get; set; }
        public virtual Iou Iou { get; set; }
        public DateTime PostedOn { get; set; }
        public decimal Bills { get; set; }
        /// <summary>Below zero when money was paid back to the holder.</summary>
        public decimal Returned { get; set; }
        public string AccountCode { get; set; }
        [ForeignKey("AccountCode")] public virtual Account Account { get; set; }
        public bool IsVoid { get; set; }
        public string VoidReason { get; set; }
        public int CreatedById { get; set; }
        public DateTime CreatedAt { get; set; }
        [ForeignKey("SettlementId")] public virtual ICollection<CostLine> Lines { get; set; }
    }

    /// <summary>A request to pay or buy something.</summary>
    public class PaymentRequest
    {
        public PaymentRequest() { Lines = new List<CostLine>(); }

        public int Id { get; set; }
        public string Number { get; set; }
        public bool IsPurchase { get; set; }
        /// <summary>Null for a one-off payee.</summary>
        public int? PartyId { get; set; }
        public virtual Customer Party { get; set; }
        public string PayTo { get; set; }
        public string Purpose { get; set; }
        public DateTime? NeededBy { get; set; }
        public string Currency { get; set; }
        public decimal ExchangeRate { get; set; }
        public int BranchId { get; set; }
        public decimal Net { get; set; }
        public decimal Vat { get; set; }
        public decimal Total { get; set; }
        public decimal TotalLkr { get; set; }
        /// <summary>Waiting, Approved, Rejected, Cancelled, Paid or Billed.</summary>
        public string Status { get; set; }
        public int RequestedById { get; set; }
        public virtual User RequestedBy { get; set; }
        public DateTime RequestedAt { get; set; }
        public int? DecidedById { get; set; }
        public virtual User DecidedBy { get; set; }
        public DateTime? DecidedAt { get; set; }
        public string DecisionNote { get; set; }
        public DateTime? PaidOn { get; set; }
        public string PaidFrom { get; set; }
        [ForeignKey("PaidFrom")] public virtual Account PaidAccount { get; set; }
        public string PaidReference { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
        [ForeignKey("RequestId")] public virtual ICollection<CostLine> Lines { get; set; }
    }

    /// <summary>A supplier's or agent's bill to us.</summary>
    public class Bill : IOpenDocument
    {
        public Bill() { Lines = new List<CostLine>(); }

        public int Id { get; set; }
        public string Number { get; set; }
        public int PartyId { get; set; }
        public virtual Customer Party { get; set; }
        /// <summary>The number the supplier gave it.</summary>
        public string SupplierNumber { get; set; }
        public int? RequestId { get; set; }
        public virtual PaymentRequest Request { get; set; }
        public int BranchId { get; set; }
        public DateTime PostedOn { get; set; }
        public DateTime DueOn { get; set; }
        public string Currency { get; set; }
        public decimal ExchangeRate { get; set; }
        public string Notes { get; set; }
        public decimal Net { get; set; }
        public decimal Vat { get; set; }
        public decimal Total { get; set; }
        public decimal TotalLkr { get; set; }
        public decimal Settled { get; set; }
        public decimal SettledLkr { get; set; }
        public bool IsVoid { get; set; }
        public string VoidReason { get; set; }
        public int CreatedById { get; set; }
        public virtual User CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
        [ForeignKey("BillId")] public virtual ICollection<CostLine> Lines { get; set; }
    }

    /// <summary>What a job is expected to cost, before the bills arrive.</summary>
    public class JobEstimate
    {
        public int Id { get; set; }
        public int JobId { get; set; }
        public virtual Job Job { get; set; }
        public string AccountCode { get; set; }
        [ForeignKey("AccountCode")] public virtual Account Account { get; set; }
        public int? PartyId { get; set; }
        public virtual Customer Party { get; set; }
        public string Description { get; set; }
        public string Currency { get; set; }
        public decimal ExchangeRate { get; set; }
        public decimal Amount { get; set; }
        public decimal AmountLkr { get; set; }
        public int CreatedById { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
