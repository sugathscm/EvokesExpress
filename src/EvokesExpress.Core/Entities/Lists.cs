using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EvokesExpress.Core.Entities
{
    /// <summary>One row, with Id 1.</summary>
    public class CompanySettings
    {
        [DatabaseGenerated(DatabaseGeneratedOption.None)] public int Id { get; set; }
        public string CompanyName { get; set; }
        public string Address { get; set; }
        public string Phone { get; set; }
        public string Email { get; set; }
        public string RegistrationNumber { get; set; }
        public string VatTin { get; set; }
        public string SsclNumber { get; set; }
        public string BankDetails { get; set; }
        public string WaybillTerms { get; set; }
        public string InvoiceTerms { get; set; }
        public string JobNumberPrefix { get; set; }
        public decimal VatRate { get; set; }
        public decimal SsclRate { get; set; }
        /// <summary>Nothing can be posted on or before this date.</summary>
        public DateTime? BooksLockedTo { get; set; }
        public int YearStartMonth { get; set; }
    }

    public class Country
    {
        [Key] public string Code { get; set; }
        public string Name { get; set; }
        public string Continent { get; set; }
        /// <summary>The price zone for international services.</summary>
        public string Zone { get; set; }
        public bool IsActive { get; set; }
    }

    public class District
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Province { get; set; }
        /// <summary>The price zone for domestic services.</summary>
        public string Zone { get; set; }
    }

    public class Town
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string NameSinhala { get; set; }
        public string NameTamil { get; set; }
        public string PostalCode { get; set; }
        public int DistrictId { get; set; }
        public virtual District District { get; set; }
        public int TransitDays { get; set; }
        public bool IsActive { get; set; }
    }

    public class Airport
    {
        [Key] public string Code { get; set; }
        public string Icao { get; set; }
        public string City { get; set; }
        public string Name { get; set; }
        public string CountryCode { get; set; }
        [ForeignKey("CountryCode")] public virtual Country Country { get; set; }
        public bool IsActive { get; set; }
    }

    public class Airline
    {
        [Key] public string Code { get; set; }
        public string Icao { get; set; }
        public string Name { get; set; }
        /// <summary>The first three digits of the airline's air waybill numbers.</summary>
        public string AwbPrefix { get; set; }
        public bool IsActive { get; set; }
    }

    public class Currency
    {
        [Key] public string Code { get; set; }
        public string Name { get; set; }
        /// <summary>Rupees for one unit. Null until someone enters it, and the currency cannot be used for prices before that.</summary>
        public decimal? RateToLkr { get; set; }
        public bool IsActive { get; set; }
    }

    public class Branch
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public string Address { get; set; }
        public string Phone { get; set; }
        public bool IsActive { get; set; }
    }

    public class StaffMember
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public string Position { get; set; }
        public string Nic { get; set; }
        public string Phone { get; set; }
        public int BranchId { get; set; }
        public virtual Branch Branch { get; set; }
        public bool IsActive { get; set; }
    }
}
