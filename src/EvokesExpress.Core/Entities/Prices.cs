using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EvokesExpress.Core.Entities
{
    public class ChargeCode
    {
        [Key] public string Code { get; set; }
        public string Name { get; set; }
        /// <summary>Standard, Zero, Exempt or Outside.</summary>
        public string VatTreatment { get; set; }
        public bool AddSscl { get; set; }
        public string IncomeAccount { get; set; }
        public string CostAccount { get; set; }
        public bool IsActive { get; set; }
    }

    public class RateCard
    {
        public RateCard() { Lines = new List<RateCardLine>(); Customers = new List<Customer>(); }

        public int Id { get; set; }
        public string Name { get; set; }
        public string ServiceCode { get; set; }
        public virtual ServiceType Service { get; set; }
        public string Currency { get; set; }
        public decimal FuelPercent { get; set; }
        /// <summary>Used for every customer without a special card for the service.</summary>
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
        public virtual ICollection<RateCardLine> Lines { get; set; }
        public virtual ICollection<Customer> Customers { get; set; }
    }

    /// <summary>One price for everything up to a weight. ExtraPerKg applies above the heaviest line of the zone.</summary>
    public class RateCardLine
    {
        public int Id { get; set; }
        public int RateCardId { get; set; }
        public virtual RateCard RateCard { get; set; }
        public string Zone { get; set; }
        public decimal UpToKg { get; set; }
        public decimal Price { get; set; }
        public decimal ExtraPerKg { get; set; }
    }

    public class JobCharge
    {
        public int Id { get; set; }
        public int JobId { get; set; }
        public virtual Job Job { get; set; }
        [Column("ChargeCode")] public string ChargeCodeId { get; set; }
        [ForeignKey("ChargeCodeId")] public virtual ChargeCode ChargeCode { get; set; }
        public string Description { get; set; }
        public int BillToId { get; set; }
        public virtual Customer BillTo { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public string Currency { get; set; }
        /// <summary>Rupees for one unit of the currency on the day the charge was added.</summary>
        public decimal ExchangeRate { get; set; }
        /// <summary>In the charge's own currency, before tax.</summary>
        public decimal Amount { get; set; }
        public string VatTreatment { get; set; }
        public bool AddSscl { get; set; }
        public bool FromRateCard { get; set; }
        /// <summary>Null until it is billed. Checked on every save, so that nothing is billed twice.</summary>
        [ConcurrencyCheck] public int? InvoiceId { get; set; }
        public virtual Invoice Invoice { get; set; }
        public int CreatedById { get; set; }
        public virtual User CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
