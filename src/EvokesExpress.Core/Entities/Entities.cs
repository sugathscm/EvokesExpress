using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EvokesExpress.Core.Entities
{
    public class User
    {
        public int Id { get; set; }
        public string Username { get; set; }
        public string FullName { get; set; }
        /// <summary>The name of the user level.</summary>
        public string Role { get; set; }
        /// <summary>Must be loaded, or the user may do nothing.</summary>
        [ForeignKey("Role")] public virtual UserLevel Level { get; set; }
        public string PasswordHash { get; set; }
        /// <summary>Changes with the password, which signs out every other session.</summary>
        public string SecurityStamp { get; set; }
        public bool MustChangePassword { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public int? BranchId { get; set; }
        public virtual Branch Branch { get; set; }
        public int? StaffId { get; set; }
        public virtual StaffMember Staff { get; set; }
    }

    public class LoginAttempt
    {
        public int Id { get; set; }
        public string Username { get; set; }
        public string IpAddress { get; set; }
        public DateTime AttemptedAtUtc { get; set; }
    }

    /// <summary>A customer, an overseas agent or a supplier. One company can be all three.</summary>
    public class Customer
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Phone { get; set; }
        public string Email { get; set; }
        public string Address { get; set; }
        public string VatTin { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public string Code { get; set; }
        public string ContactPerson { get; set; }
        public string Mobile { get; set; }
        public string City { get; set; }
        public string PostalCode { get; set; }
        public string CountryCode { get; set; }
        public string RegistrationNumber { get; set; }
        public string BillingCurrency { get; set; }
        /// <summary>Credit or Cash.</summary>
        public string BillingModel { get; set; }
        /// <summary>In rupees. Zero means there is no limit.</summary>
        public decimal CreditLimit { get; set; }
        public int CreditDays { get; set; }
        public string Network { get; set; }
        public string MainAirport { get; set; }
        public string BankDetails { get; set; }
        public string Notes { get; set; }
        public bool IsCustomer { get; set; }
        public bool IsAgent { get; set; }
        public bool IsSupplier { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
    }

    public class ServiceType
    {
        [Key] public string Code { get; set; }
        public string Name { get; set; }
        public string JobType { get; set; }
        public int VolumetricDivisor { get; set; }
        public decimal RoundUpToKg { get; set; }
        public bool IsActive { get; set; }
    }

    public class StatusType
    {
        [Key] public string Code { get; set; }
        public int SortOrder { get; set; }
        public string Name { get; set; }
        public string PublicText { get; set; }
        /// <summary>Letters of the job types that use this status: O, I, D.</summary>
        public string JobTypes { get; set; }
        public string Kind { get; set; }
        public bool ShowOnTracking { get; set; }
        public bool IsActive { get; set; }
    }

    public class Job
    {
        public Job()
        {
            Packages = new List<JobPackage>();
            Events = new List<JobEvent>();
        }

        public int Id { get; set; }
        public string JobNumber { get; set; }
        public string TrackingCode { get; set; }
        public string JobType { get; set; }
        public string ServiceCode { get; set; }
        public virtual ServiceType Service { get; set; }
        public int CustomerId { get; set; }
        public virtual Customer Customer { get; set; }
        public DateTime JobDate { get; set; }
        public string ShipperName { get; set; }
        public string Origin { get; set; }
        public string ConsigneeName { get; set; }
        public string ConsigneePhone { get; set; }
        public string ConsigneeAddress { get; set; }
        public string Destination { get; set; }
        public string Contents { get; set; }
        public decimal CodAmount { get; set; }
        public int BranchId { get; set; }
        public virtual Branch Branch { get; set; }
        public string CustomerReference { get; set; }
        /// <summary>Credit account, Cash from the shipper, or Collect from the consignee.</summary>
        public string PaymentType { get; set; }
        public string ShipperPhone { get; set; }
        public string ShipperAddress { get; set; }
        public string ShipperCountry { get; set; }
        /// <summary>Set when Origin is a town from the list, which gives the price zone.</summary>
        public int? OriginTownId { get; set; }
        public virtual Town OriginTown { get; set; }
        public string ConsigneeCountry { get; set; }
        public string ConsigneePostalCode { get; set; }
        public int? DestinationTownId { get; set; }
        public virtual Town DestinationTown { get; set; }
        public string OriginAirport { get; set; }
        public string DestinationAirport { get; set; }
        /// <summary>Airline prefix, dash, 8 digits.</summary>
        public string MasterAwb { get; set; }
        public string AirlineCode { get; set; }
        public string FlightNumber { get; set; }
        public DateTime? FlightDate { get; set; }
        public int? AgentId { get; set; }
        public virtual Customer Agent { get; set; }
        /// <summary>The overseas agent's own air waybill or tracking number.</summary>
        public string AgentReference { get; set; }
        public string CusDecNumber { get; set; }
        public string HsCode { get; set; }
        public string Incoterm { get; set; }
        public string ContentsType { get; set; }
        public decimal DeclaredValue { get; set; }
        public string DeclaredCurrency { get; set; }
        public string Remarks { get; set; }
        public int? CourierId { get; set; }
        public virtual User Courier { get; set; }
        public int Pieces { get; set; }
        public decimal ActualKg { get; set; }
        public decimal VolumetricKg { get; set; }
        public decimal ChargeableKg { get; set; }
        public string StatusCode { get; set; }
        public virtual StatusType Status { get; set; }
        public string ReceivedBy { get; set; }
        public int CreatedById { get; set; }
        public virtual User CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        [Timestamp] public byte[] RowVersion { get; set; }
        public virtual ICollection<JobPackage> Packages { get; set; }
        public virtual ICollection<JobEvent> Events { get; set; }
    }

    public class JobPackage
    {
        public int Id { get; set; }
        public int JobId { get; set; }
        public virtual Job Job { get; set; }
        public int Quantity { get; set; }
        public decimal LengthCm { get; set; }
        public decimal WidthCm { get; set; }
        public decimal HeightCm { get; set; }
        public decimal WeightKg { get; set; }
        public string Description { get; set; }
    }

    public class JobEvent
    {
        public int Id { get; set; }
        public int JobId { get; set; }
        public virtual Job Job { get; set; }
        public string StatusCode { get; set; }
        public virtual StatusType Status { get; set; }
        public DateTime HappenedAt { get; set; }
        public string Location { get; set; }
        public string Note { get; set; }
        public int UserId { get; set; }
        public virtual User User { get; set; }
    }

    public class AuditEntry
    {
        public int Id { get; set; }
        public DateTime HappenedAt { get; set; }
        public int? UserId { get; set; }
        public virtual User User { get; set; }
        public string Action { get; set; }
        public string Detail { get; set; }
        public string IpAddress { get; set; }
    }
}
