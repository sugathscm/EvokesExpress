using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Web.Mvc;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;

namespace EvokesExpress.Web.Models
{
    public class LoginModel
    {
        [Required, StringLength(50)] public string Username { get; set; }
        [Required, StringLength(128)] public string Password { get; set; }
    }

    public class PasswordModel
    {
        [Required, StringLength(128), Display(Name = "Current password")] public string Current { get; set; }
        [Required, StringLength(128), Display(Name = "New password")] public string Replacement { get; set; }
        [Required, Display(Name = "New password again")]
        [System.ComponentModel.DataAnnotations.Compare("Replacement", ErrorMessage = "The two new passwords are different.")]
        public string ReplacementAgain { get; set; }
    }

    public class SetupModel
    {
        [Required, Display(Name = "Setup key")] public string SetupKey { get; set; }
        [Required, StringLength(50)] public string Username { get; set; }
        [Required, StringLength(120), Display(Name = "Your name")] public string FullName { get; set; }
        [Required, StringLength(128)] public string Password { get; set; }
    }

    public class UserCreateModel
    {
        [Required, StringLength(50)] public string Username { get; set; }
        [Required, StringLength(120), Display(Name = "Full name")] public string FullName { get; set; }
        [Required, Display(Name = "User level")] public string Role { get; set; }
        [Required, StringLength(128), Display(Name = "First password")] public string FirstPassword { get; set; }
        public IEnumerable<SelectListItem> RoleChoices { get; set; }
    }

    public class UserEditModel
    {
        public string Username { get; set; }
        public bool IsSelf { get; set; }
        [Required, StringLength(120), Display(Name = "Full name")] public string FullName { get; set; }
        [Required, Display(Name = "User level")] public string Role { get; set; }
        public int? BranchId { get; set; }
        public int? StaffId { get; set; }
        [StringLength(128), Display(Name = "New first password")] public string NewPassword { get; set; }
        public IEnumerable<SelectListItem> RoleChoices { get; set; }
        public IEnumerable<SelectListItem> BranchChoices { get; set; }
        public IEnumerable<SelectListItem> StaffChoices { get; set; }
    }

    public class ListModel
    {
        public ListDefinition List { get; set; }
        public string Search { get; set; }
        public int Page { get; set; }
        public int Total { get; set; }
        public bool HasNext { get; set; }
        public IList<ListRow> Rows { get; set; }
        public IList<ListField> Fields { get; set; }
        public bool CanEdit { get; set; }
    }

    public class ListEditModel
    {
        public ListDefinition List { get; set; }
        /// <summary>Blank for a new row.</summary>
        public string Key { get; set; }
        public byte[] RowVersion { get; set; }
        public IList<ListField> Fields { get; set; }
        public bool CanEdit { get; set; }
        public IDictionary<string, string> Values { get; set; }
        public IDictionary<string, IList<SelectListItem>> Choices { get; set; }
    }

    public class ActivityModel
    {
        public string Search { get; set; }
        public int? UserId { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int Page { get; set; }
        public bool HasNext { get; set; }
        public IEnumerable<SelectListItem> UserChoices { get; set; }
        public IList<AuditEntry> Entries { get; set; }
    }

    public class PackageRow
    {
        public int? Quantity { get; set; }
        public decimal? LengthCm { get; set; }
        public decimal? WidthCm { get; set; }
        public decimal? HeightCm { get; set; }
        public decimal? WeightKg { get; set; }
        [StringLength(100)] public string Description { get; set; }

        public bool IsBlank
        {
            get { return Quantity == null && LengthCm == null && WidthCm == null && HeightCm == null && WeightKg == null; }
        }
    }

    /// <summary>The booking form. JobService checks what each job type needs. Names match NewJob and Job, so the values can be copied.</summary>
    public class JobCreateModel
    {
        public JobCreateModel() { Packages = new List<PackageRow>(); }

        /// <summary>O, I or D.</summary>
        public string JobType { get; set; }
        [Required, Display(Name = "Service")] public string ServiceCode { get; set; }
        [Required, Display(Name = "Customer to bill")] public int? CustomerId { get; set; }
        [Display(Name = "Courier")] public int? CourierId { get; set; }
        [Display(Name = "Date")] public DateTime? JobDate { get; set; }
        [Display(Name = "Branch")] public int? BranchId { get; set; }
        public string CustomerReference { get; set; }
        public string PaymentType { get; set; }
        public string ShipperName { get; set; }
        public string ShipperPhone { get; set; }
        public string ShipperAddress { get; set; }
        public string ShipperCountry { get; set; }
        public string Origin { get; set; }
        public string ConsigneeName { get; set; }
        public string ConsigneePhone { get; set; }
        public string ConsigneeAddress { get; set; }
        public string ConsigneeCountry { get; set; }
        public string ConsigneePostalCode { get; set; }
        public string Destination { get; set; }
        public string OriginAirport { get; set; }
        public string DestinationAirport { get; set; }
        public string MasterAwb { get; set; }
        public string AirlineCode { get; set; }
        public string FlightNumber { get; set; }
        [Display(Name = "Flight date")] public DateTime? FlightDate { get; set; }
        public int? AgentId { get; set; }
        public string AgentReference { get; set; }
        public string CusDecNumber { get; set; }
        public string HsCode { get; set; }
        public string Incoterm { get; set; }
        public string ContentsType { get; set; }
        public string Contents { get; set; }
        [Display(Name = "Declared value")] public decimal? DeclaredValue { get; set; }
        public string DeclaredCurrency { get; set; }
        [Display(Name = "COD to collect (LKR)")] public decimal? CodAmount { get; set; }
        public string Remarks { get; set; }
        public bool Inches { get; set; }
        public bool Pounds { get; set; }
        public List<PackageRow> Packages { get; set; }

        public JobChoices Choices { get; set; }
    }

    /// <summary>Everything the booking form offers to choose from.</summary>
    public class JobChoices
    {
        public IEnumerable<SelectListItem> Services { get; set; }
        public IEnumerable<SelectListItem> Customers { get; set; }
        public IEnumerable<SelectListItem> Agents { get; set; }
        public IEnumerable<SelectListItem> Couriers { get; set; }
        public IEnumerable<SelectListItem> Branches { get; set; }
        public IEnumerable<SelectListItem> Countries { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; }
        public IEnumerable<string> Towns { get; set; }
        /// <summary>Code and shown text.</summary>
        public IEnumerable<SelectListItem> Airports { get; set; }
        public IEnumerable<SelectListItem> Airlines { get; set; }
    }

    public class JobEditModel : JobCreateModel
    {
        public int Id { get; set; }
        /// <summary>Stops one person from overwriting another's change.</summary>
        public byte[] RowVersion { get; set; }
    }

    public class StatusUpdateModel
    {
        [Required, Display(Name = "New status")] public string StatusCode { get; set; }
        [Required, StringLength(120)] public string Location { get; set; }
        [StringLength(120), Display(Name = "Received by")] public string ReceivedBy { get; set; }
        [StringLength(255)] public string Note { get; set; }
        [Display(Name = "Date and time")] public DateTime? HappenedAt { get; set; }
    }

    public class BulkStatusModel
    {
        [Required, StringLength(10000), Display(Name = "Jobs")] public string Codes { get; set; }
        [Required, Display(Name = "New status")] public string StatusCode { get; set; }
        [Required, StringLength(120)] public string Location { get; set; }
        [StringLength(255)] public string Note { get; set; }
        [Display(Name = "Date and time")] public DateTime? HappenedAt { get; set; }
        public IEnumerable<SelectListItem> StatusChoices { get; set; }
        public IList<ScanResult> Results { get; set; }
    }

    public class ConverterModel
    {
        public ConverterModel()
        {
            Packages = new List<PackageRow>();
            Divisor = 5000;
            RoundUpToKg = 0.5m;
        }

        public bool Inches { get; set; }
        public bool Pounds { get; set; }
        [Range(1, 100000)] public int Divisor { get; set; }
        [Range(0.001, 1000), Display(Name = "Round up to (kg)")] public decimal RoundUpToKg { get; set; }
        public List<PackageRow> Packages { get; set; }
        public WeightResult Result { get; set; }
        public decimal CubicMetres { get; set; }
    }

    public class LabelsModel
    {
        public Job Job { get; set; }
        /// <summary>One entry for each box, in order.</summary>
        public IList<JobPackage> Boxes { get; set; }
    }

    public class OverviewModel
    {
        public DateTime Today { get; set; }
        public int ActiveCount { get; set; }
        public int BookedToday { get; set; }
        public int Problems { get; set; }
        public int OutForDelivery { get; set; }
        /// <summary>Null for couriers, who see only their own jobs.</summary>
        public int? NotAssigned { get; set; }
        public int DeliveredToday { get; set; }
        public IList<Figure> Figures { get; set; }
        public IList<ToDo> Waiting { get; set; }
        public IList<JobEvent> Latest { get; set; }
        /// <summary>The oldest job with a problem, or else the oldest without a courier.</summary>
        public Job Next { get; set; }
        public IList<Job> Jobs { get; set; }
    }

    public class JobListModel
    {
        public string Search { get; set; }
        public string Status { get; set; }
        /// <summary>A courier's user id, or 0 for jobs without a courier.</summary>
        public int? Courier { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string Show { get; set; }
        /// <summary>O, I or D, or blank for all.</summary>
        public string Type { get; set; }
        public IEnumerable<SelectListItem> StatusChoices { get; set; }
        /// <summary>Null for couriers, who see only their own jobs.</summary>
        public IEnumerable<SelectListItem> CourierChoices { get; set; }
        public int Page { get; set; }
        public bool HasNext { get; set; }
        public IList<Job> Jobs { get; set; }
    }

    public class JobDetailsModel
    {
        public Job Job { get; set; }
        public IList<JobEvent> Events { get; set; }
        public StatusUpdateModel Update { get; set; }
        public IEnumerable<SelectListItem> StatusChoices { get; set; }
        public bool CanUpdate { get; set; }
        public bool CanEdit { get; set; }
        /// <summary>Null for people who may not see prices.</summary>
        public ChargesModel Charges { get; set; }
        /// <summary>Null for people who may not see costs.</summary>
        public JobCostModel Costing { get; set; }
    }

    public class ChargesModel
    {
        public int JobId { get; set; }
        public int CustomerId { get; set; }
        public bool CanBill { get; set; }
        public bool CanEdit { get; set; }
        public IList<JobCharge> Charges { get; set; }
        /// <summary>Set when the rate card now gives another price than the freight on the job.</summary>
        public string Warning { get; set; }
        public IEnumerable<SelectListItem> Codes { get; set; }
        public IEnumerable<SelectListItem> BillTo { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; }
    }

    public class RateCardModel
    {
        public RateCardModel() { Lines = new List<RateLineInput>(); }

        public int Id { get; set; }
        [Required] public string Name { get; set; }
        [Required, Display(Name = "Service")] public string ServiceCode { get; set; }
        [Required] public string Currency { get; set; }
        [Display(Name = "Fuel surcharge")] public decimal FuelPercent { get; set; }
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; }
        public byte[] RowVersion { get; set; }
        public List<RateLineInput> Lines { get; set; }
        public IEnumerable<SelectListItem> Services { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; }
        /// <summary>Zones in use, with the places in each.</summary>
        public IList<KeyValuePair<string, string>> Zones { get; set; }
        public IList<Customer> SpecialFor { get; set; }
        public IEnumerable<SelectListItem> Customers { get; set; }
    }

    public class QuoteModel
    {
        public string ServiceCode { get; set; }
        public int? CustomerId { get; set; }
        public string Country { get; set; }
        public string Town { get; set; }
        public int? Quantity { get; set; }
        [Display(Name = "Length")] public decimal? LengthCm { get; set; }
        [Display(Name = "Width")] public decimal? WidthCm { get; set; }
        [Display(Name = "Height")] public decimal? HeightCm { get; set; }
        [Display(Name = "Weight")] public decimal? WeightKg { get; set; }
        public Quote Result { get; set; }
        public WeightResult Weight { get; set; }
        public IEnumerable<SelectListItem> Services { get; set; }
        public IEnumerable<SelectListItem> Customers { get; set; }
        public IEnumerable<SelectListItem> Countries { get; set; }
        public IEnumerable<string> Towns { get; set; }
    }

    public class TrackModel
    {
        public string Code { get; set; }
        public TrackingResult Result { get; set; }
    }

    /// <summary>A period, for pages that show one.</summary>
    public class PeriodModel
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }

        /// <summary>Fills in this month when a date is missing or cannot be used.</summary>
        public void Complete()
        {
            var today = Clock.Now.Date;
            To = To.HasValue && To.Value.Year > 1999 && To.Value.Year < 2100 ? To.Value.Date : today;
            From = From.HasValue && From.Value.Year > 1999 && From <= To ? From.Value.Date : new DateTime(To.Value.Year, To.Value.Month, 1);
        }
    }

    public class JournalListModel : PeriodModel
    {
        public string Search { get; set; }
        public IList<Journal> Journals { get; set; }
        /// <summary>The ids of the journals that were reversed.</summary>
        public ISet<int> Reversed { get; set; }
        public bool IsCut { get; set; }
    }

    public class LedgerModel : PeriodModel
    {
        public string Account { get; set; }
        public LedgerPage Page { get; set; }
        public IEnumerable<SelectListItem> Accounts { get; set; }
    }

    public class JournalModel
    {
        public JournalModel() { Lines = new List<JournalLineInput>(); }

        [Required] public DateTime? Date { get; set; }
        [Required] public string Details { get; set; }
        public string Reference { get; set; }
        public List<JournalLineInput> Lines { get; set; }
        public IEnumerable<SelectListItem> Accounts { get; set; }
    }

    /// <summary>An amount for one row of a table, such as a payment for an invoice.</summary>
    public class AmountRow
    {
        public int Id { get; set; }
        public decimal? Amount { get; set; }
    }

    public class DocumentListModel : PeriodModel
    {
        public const int MostShown = 300;

        public string Search { get; set; }
        /// <summary>Unpaid, Overdue, Paid or Void.</summary>
        public string State { get; set; }
        public bool IsCut { get; set; }
    }

    public class InvoiceListModel : DocumentListModel { public IList<Invoice> Rows { get; set; } }
    public class CreditNoteListModel : DocumentListModel { public IList<CreditNote> Rows { get; set; } }
    public class PaymentListModel : DocumentListModel
    {
        public bool IsReceipt { get; set; }
        public IList<Payment> Rows { get; set; }
    }

    public class UnbilledRow
    {
        public int PartyId { get; set; }
        public string Name { get; set; }
        public int Jobs { get; set; }
        public DateTime Oldest { get; set; }
        public decimal AmountLkr { get; set; }
    }

    /// <summary>The heading of a new invoice, with either ticked charges or typed lines.</summary>
    public class InvoiceFormModel
    {
        public InvoiceFormModel()
        {
            Input = new InvoiceInput();
            Lines = new List<InvoiceLineInput>();
            Ticked = new List<int>();
        }

        public InvoiceInput Input { get; set; }
        public List<InvoiceLineInput> Lines { get; set; }
        public List<int> Ticked { get; set; }
        public Customer Party { get; set; }
        public IList<JobCharge> Charges { get; set; }
        public IEnumerable<SelectListItem> Customers { get; set; }
        public IEnumerable<SelectListItem> Codes { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; }
        public IEnumerable<SelectListItem> Branches { get; set; }
    }

    public class SettledBy
    {
        public string Text { get; set; }
        public string Controller { get; set; }
        public int Id { get; set; }
        public DateTime Date { get; set; }
        public decimal Amount { get; set; }
    }

    public class InvoiceModel
    {
        public Invoice Invoice { get; set; }
        public IList<SettledBy> SettledBy { get; set; }
        /// <summary>What is left to credit, by line.</summary>
        public IDictionary<int, decimal> Left { get; set; }
        public bool CanEdit { get; set; }
    }

    public class PaymentFormModel
    {
        public PaymentFormModel()
        {
            Input = new PaymentInput();
            Matches = new List<AmountRow>();
        }

        public bool IsReceipt { get; set; }
        public PaymentInput Input { get; set; }
        public List<AmountRow> Matches { get; set; }
        /// <summary>Null until a customer and currency are chosen.</summary>
        public IList<IOpenDocument> Open { get; set; }
        public Customer Party { get; set; }
        public IEnumerable<SelectListItem> Parties { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; }
        public IEnumerable<SelectListItem> AccountChoices { get; set; }
        public IEnumerable<SelectListItem> Branches { get; set; }
    }

    public class PaymentModel
    {
        public Payment Payment { get; set; }
        public IList<IOpenDocument> Open { get; set; }
        public bool CanEdit { get; set; }
    }

    public class StatementRow
    {
        public DateTime Date { get; set; }
        public string Document { get; set; }
        public string Details { get; set; }
        public decimal Charged { get; set; }
        public decimal Paid { get; set; }
        public decimal Balance { get; set; }
    }

    public class StatementModel : PeriodModel
    {
        public int? PartyId { get; set; }
        public Customer Party { get; set; }
        public decimal Opening { get; set; }
        public IList<StatementRow> Rows { get; set; }
        public decimal Closing { get; set; }
        public IEnumerable<SelectListItem> Customers { get; set; }
    }

    public class CodModel
    {
        public IList<Job> ToCollect { get; set; }
        public IList<CodCollection> ToRemit { get; set; }
        public IList<CodRemittance> Remittances { get; set; }
        public IEnumerable<SelectListItem> AccountChoices { get; set; }
        public bool CanEdit { get; set; }
    }

    public class IouListModel : DocumentListModel
    {
        public IList<Iou> Rows { get; set; }
        /// <summary>Cash that staff still hold, on all the advances the person may see.</summary>
        public decimal WithStaff { get; set; }
    }

    public class IouFormModel
    {
        public IouFormModel() { Input = new IouInput(); }

        public IouInput Input { get; set; }
        public IEnumerable<SelectListItem> Holders { get; set; }
    }

    public class IouSettleModel
    {
        public IouSettleModel() { Lines = new List<CostLineInput>(); }

        public Iou Iou { get; set; }
        public DateTime? Date { get; set; }
        public decimal? Returned { get; set; }
        public string AccountCode { get; set; }
        public List<CostLineInput> Lines { get; set; }
        public IEnumerable<SelectListItem> AccountChoices { get; set; }
    }

    public class RequestListModel : DocumentListModel { public IList<PaymentRequest> Rows { get; set; } }

    public class RequestFormModel
    {
        public RequestFormModel()
        {
            Input = new RequestInput();
            Lines = new List<CostLineInput>();
        }

        public RequestInput Input { get; set; }
        public List<CostLineInput> Lines { get; set; }
        public IEnumerable<SelectListItem> Suppliers { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; }
        public IEnumerable<SelectListItem> Branches { get; set; }
    }

    public class RequestModel
    {
        public PaymentRequest Request { get; set; }
        public Bill Bill { get; set; }
        public IEnumerable<SelectListItem> AccountChoices { get; set; }
    }

    public class BillListModel : DocumentListModel { public IList<Bill> Rows { get; set; } }

    public class BillFormModel
    {
        public BillFormModel()
        {
            Input = new BillInput();
            Lines = new List<CostLineInput>();
        }

        public BillInput Input { get; set; }
        public List<CostLineInput> Lines { get; set; }
        public IEnumerable<SelectListItem> Suppliers { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; }
        public IEnumerable<SelectListItem> Branches { get; set; }
    }

    public class BillModel
    {
        public Bill Bill { get; set; }
        public IList<SettledBy> SettledBy { get; set; }
        public bool CanEdit { get; set; }
    }

    public class CostingListModel : PeriodModel
    {
        public string Type { get; set; }
        public int? PartyId { get; set; }
        public IEnumerable<SelectListItem> Customers { get; set; }
        public IList<JobCostRow> Rows { get; set; }
    }

    /// <summary>The costing section of a job.</summary>
    public class JobCostModel
    {
        public Job Job { get; set; }
        public JobCostRow Totals { get; set; }
        public IList<JobEstimate> Estimates { get; set; }
        public IList<JournalLine> Actual { get; set; }
        public bool CanEdit { get; set; }
        public bool CanRequest { get; set; }
        public IEnumerable<SelectListItem> Suppliers { get; set; }
        public IEnumerable<SelectListItem> Currencies { get; set; }
    }

    public class LevelModel
    {
        public bool IsNew { get; set; }
        public LevelInput Input { get; set; }
    }
}
