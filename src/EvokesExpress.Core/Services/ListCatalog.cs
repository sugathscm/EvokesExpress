using System;
using System.Collections.Generic;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public enum FieldKind { Text, LongText, Number, Date, YesNo, Choice }

    /// <summary>One field of a list: how it is shown, checked, imported and exported.</summary>
    public class ListField
    {
        public string Name { get; set; }
        public string Label { get; set; }
        public string Hint { get; set; }
        public FieldKind Kind { get; set; }
        public bool Required { get; set; }
        public int MaxLength { get; set; }
        public bool Upper { get; set; }
        /// <summary>Puts back zeros at the start, which spreadsheets remove.</summary>
        public int PadTo { get; set; }
        public string Pattern { get; set; }
        public string PatternError { get; set; }
        public decimal Min { get; set; }
        public decimal Max { get; set; }
        public int Decimals { get; set; }
        /// <summary>Can be set only on a new row.</summary>
        public bool Fixed { get; set; }
        /// <summary>Left out of the table, but still on the form and in the file.</summary>
        public bool FormOnly { get; set; }
        /// <summary>The choices, as saved value and shown text.</summary>
        public Func<EvokesExpressContext, IList<KeyValuePair<string, string>>> Choices { get; set; }
    }

    public class ListDefinition
    {
        public string Key { get; set; }
        public string Title { get; set; }
        public string Singular { get; set; }
        public string Group { get; set; }
        public Type Type { get; set; }
        public Permission Permission { get; set; }
        public string KeyName { get; set; }
        /// <summary>The fields that identify a row in an imported file.</summary>
        public string[] MatchOn { get; set; }
        public bool CanAdd { get; set; }
        /// <summary>One row only, such as the company settings.</summary>
        public bool Single { get; set; }
        /// <summary>Extra rule for a whole row. Returns a message, or null when the row is fine.</summary>
        public Func<object, string> Check { get; set; }
        public ListField[] Fields { get; set; }
    }

    /// <summary>Every simple list in the system. A new list needs an entry here, a class and a table.</summary>
    public static class ListCatalog
    {
        private static readonly string[] Continents = { "Africa", "Antarctica", "Asia", "Europe", "North America", "Oceania", "South America" };
        private static readonly string[] Months = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };

        public static readonly IList<ListDefinition> All = new List<ListDefinition>
        {
            new ListDefinition
            {
                Key = "towns", Title = "Towns", Singular = "town", Group = "Databases", Type = typeof(Town), KeyName = "Id", MatchOn = new[] { "Name", "DistrictId" },
                Fields = new[]
                {
                    Text("Name", "Town", 80, true),
                    Choice("DistrictId", "District", db => db.Districts.AsNoTracking().OrderBy(d => d.Name).ToList().Select(d => Pair(d.Id.ToString(), d.Name)).ToList()),
                    Digits("PostalCode", "Postal code", 5),
                    Number("TransitDays", "Days to deliver", 0, 60, 0),
                    FormOnly(Text("NameSinhala", "Name in Sinhala", 80, false)), FormOnly(Text("NameTamil", "Name in Tamil", 80, false)), Active()
                }
            },
            new ListDefinition
            {
                Key = "districts", Title = "Districts", Singular = "district", Group = "Databases", Type = typeof(District), KeyName = "Id", MatchOn = new[] { "Name" },
                Fields = new[] { Text("Name", "District", 40, true), Text("Province", "Province", 40, true), Zone(true) }
            },
            new ListDefinition
            {
                Key = "countries", Title = "Countries", Singular = "country", Group = "Databases", Type = typeof(Country), KeyName = "Code", MatchOn = new[] { "Code" },
                Fields = new[] { Code("Code", "Code", "[A-Z]{2}", "The country code has 2 letters."), Text("Name", "Country", 80, true), Choice("Continent", "Continent", Same(Continents)), Zone(false), Active() }
            },
            new ListDefinition
            {
                Key = "airports", Title = "Airports", Singular = "airport", Group = "Databases", Type = typeof(Airport), KeyName = "Code", MatchOn = new[] { "Code" },
                Fields = new[]
                {
                    Code("Code", "IATA code", "[A-Z]{3}", "The IATA code has 3 letters."), Optional("Icao", "ICAO code", "[A-Z0-9]{4}", "The ICAO code has 4 letters.", 4),
                    Text("City", "City", 80, true), Text("Name", "Airport", 120, true), Choice("CountryCode", "Country", Countries), Active()
                }
            },
            new ListDefinition
            {
                Key = "airlines", Title = "Airlines", Singular = "airline", Group = "Databases", Type = typeof(Airline), KeyName = "Code", MatchOn = new[] { "Code" },
                Fields = new[]
                {
                    Code("Code", "IATA code", "[A-Z0-9]{2}", "The IATA code has 2 letters or digits."), Optional("Icao", "ICAO code", "[A-Z]{3}", "The ICAO code has 3 letters.", 3),
                    Text("Name", "Airline", 120, true), Digits("AwbPrefix", "Air waybill prefix", 3), Active()
                }
            },
            new ListDefinition
            {
                Key = "staff", Title = "Staff", Singular = "staff member", Group = "Databases", Type = typeof(StaffMember), KeyName = "Id", MatchOn = new[] { "Code" },
                Fields = new[]
                {
                    Code("Code", "Staff number", "[A-Z0-9-]{1,12}", "Use up to 12 letters, digits or dashes for the staff number."), Text("Name", "Name", 120, true), Text("Position", "Position", 80, false),
                    Text("Phone", "Phone", 40, false), FormOnly(Optional("Nic", "NIC", "[0-9]{9}[VX]|[0-9]{12}", "Enter the NIC as 12 digits, or 9 digits and V or X.", 12)), Choice("BranchId", "Branch", Branches), Active()
                }
            },
            new ListDefinition
            {
                Key = "services", Title = "Services", Singular = "service", Group = "Setup", Type = typeof(ServiceType), KeyName = "Code", MatchOn = new[] { "Code" },
                Fields = new[]
                {
                    Code("Code", "Code", "[A-Z0-9-]{2,10}", "Use 2 to 10 letters, digits or dashes for the code."), Text("Name", "Service", 80, true),
                    Fixed(Choice("JobType", "Job type", db => new[] { Pair("O", "Outbound"), Pair("I", "Inbound"), Pair("D", "Domestic") })),
                    Hint(Number("VolumetricDivisor", "Volumetric divisor", 1, 100000, 0), "Cubic cm for each kg, such as 5000. Changing it does not change saved jobs."),
                    Number("RoundUpToKg", "Round weight up to (kg)", 0.01m, 100, 2), Active()
                }
            },
            new ListDefinition
            {
                Key = "statuses", Title = "Statuses", Singular = "status", Group = "Setup", Type = typeof(StatusType), KeyName = "Code", MatchOn = new[] { "Code" },
                Check = row => ((StatusType)row).IsActive || !new[] { "BOOKED", "DELIVERED" }.Contains(((StatusType)row).Code) ? null : "Booked and Delivered must stay active.",
                Fields = new[]
                {
                    Code("Code", "Code", "[A-Z0-9-]{2,12}", "Use 2 to 12 letters, digits or dashes for the code."), Text("Name", "Status", 80, true), Text("PublicText", "Text customers see", 120, true),
                    Number("SortOrder", "Order", 0, 9999, 0),
                    Hint(Fixed(Required(Optional("JobTypes", "Job types", "O?I?D?", "Use the letters O, I and D, in that order.", 3))), "O outbound, I inbound, D domestic."),
                    Fixed(Choice("Kind", "Kind", db => new[] { Pair("Open", "On the way"), Pair("Exception", "Problem"), Pair("Done", "Finished") })),
                    YesNo("ShowOnTracking", "Show on tracking page"), Active()
                }
            },
            new ListDefinition
            {
                Key = "currencies", Title = "Currencies", Singular = "currency", Group = "Setup", Type = typeof(Currency), KeyName = "Code", MatchOn = new[] { "Code" },
                Check = row => ((Currency)row).Code != "LKR" || (((Currency)row).RateToLkr == 1 && ((Currency)row).IsActive) ? null : "The rupee must stay active, with a rate of 1.",
                Fields = new[]
                {
                    Code("Code", "Code", "[A-Z]{3}", "The currency code has 3 letters."), Text("Name", "Currency", 60, true),
                    Hint(NotRequired(Number("RateToLkr", "Rupees for one", 0.000001m, 1000000, 6)), "Leave blank until you know the rate. The currency cannot be used for prices before that."), Active()
                }
            },
            new ListDefinition
            {
                Key = "branches", Title = "Branches", Singular = "branch", Group = "Setup", Type = typeof(Branch), KeyName = "Id", MatchOn = new[] { "Code" },
                Fields = new[]
                {
                    Code("Code", "Code", "[A-Z0-9]{1,6}", "Use up to 6 letters or digits for the code."), Text("Name", "Branch", 80, true), Text("Address", "Address", 255, false), Text("Phone", "Phone", 40, false), Active()
                }
            },
            new ListDefinition
            {
                Key = "company", Title = "Company settings", Singular = "company settings", Group = "Setup", Type = typeof(CompanySettings), KeyName = "Id", Single = true, Permission = Permission.ManageSettings,
                Fields = new[]
                {
                    Text("CompanyName", "Company name", 150, true), Text("Address", "Address", 255, false), Text("Phone", "Phone", 40, false), Text("Email", "Email", 150, false),
                    Text("RegistrationNumber", "Company registration number", 40, false), Digits("VatTin", "VAT TIN", 9), Text("SsclNumber", "SSCL registration number", 40, false),
                    Hint(Code("JobNumberPrefix", "Job number prefix", "[A-Z]{1,4}", "Use 1 to 4 letters for the job number prefix.", false), "New jobs only."),
                    Number("VatRate", "VAT rate %", 0, 100, 2), Number("SsclRate", "SSCL rate %", 0, 100, 2),
                    Choice("YearStartMonth", "Financial year starts in", db => Months.Select((m, i) => Pair((i + 1).ToString(), m)).ToList()),
                    Hint(new ListField { Name = "BooksLockedTo", Label = "Accounts locked up to", Kind = FieldKind.Date }, "Nothing can be posted on or before this date."),
                    Long("BankDetails", "Bank details for invoices", 500), Long("WaybillTerms", "Terms on waybills", 1000), Long("InvoiceTerms", "Terms on invoices", 1000)
                }
            }
        };

        static ListCatalog()
        {
            foreach (var list in All)
            {
                list.CanAdd = !list.Single;
                if (list.Permission == default(Permission)) { list.Permission = Permission.ManageLists; }
            }
        }

        public static ListDefinition Find(string key) { return All.SingleOrDefault(l => l.Key == key); }

        private static KeyValuePair<string, string> Pair(string value, string text) { return new KeyValuePair<string, string>(value, text); }

        private static Func<EvokesExpressContext, IList<KeyValuePair<string, string>>> Same(string[] values) { return db => values.Select(v => Pair(v, v)).ToList(); }

        private static IList<KeyValuePair<string, string>> Countries(EvokesExpressContext db)
        {
            return db.Countries.AsNoTracking().OrderBy(c => c.Name).ToList().Select(c => Pair(c.Code, c.Name)).ToList();
        }

        private static IList<KeyValuePair<string, string>> Branches(EvokesExpressContext db)
        {
            return db.Branches.AsNoTracking().OrderBy(b => b.Name).ToList().Select(b => Pair(b.Id.ToString(), b.Name)).ToList();
        }

        private static ListField Text(string name, string label, int max, bool required) { return new ListField { Name = name, Label = label, MaxLength = max, Required = required }; }
        private static ListField Long(string name, string label, int max) { return new ListField { Name = name, Label = label, MaxLength = max, Kind = FieldKind.LongText, FormOnly = true }; }
        private static ListField YesNo(string name, string label) { return new ListField { Name = name, Label = label, Kind = FieldKind.YesNo }; }
        private static ListField Active() { return YesNo("IsActive", "Active"); }

        private static ListField Code(string name, string label, string pattern, string error, bool isFixed = true)
        {
            return new ListField { Name = name, Label = label, Pattern = pattern, PatternError = error, Upper = true, Required = true, Fixed = isFixed, MaxLength = 12 };
        }

        private static ListField Optional(string name, string label, string pattern, string error, int max)
        {
            return new ListField { Name = name, Label = label, Pattern = pattern, PatternError = error, Upper = true, MaxLength = max };
        }

        private static ListField Digits(string name, string label, int length)
        {
            return new ListField { Name = name, Label = label, Pattern = "[0-9]{" + length + "}", PatternError = label + " has " + length + " digits.", MaxLength = length, PadTo = length };
        }

        private static ListField Number(string name, string label, decimal min, decimal max, int decimals)
        {
            return new ListField { Name = name, Label = label, Kind = FieldKind.Number, Min = min, Max = max, Decimals = decimals, Required = true };
        }

        private static ListField Choice(string name, string label, Func<EvokesExpressContext, IList<KeyValuePair<string, string>>> choices)
        {
            return new ListField { Name = name, Label = label, Kind = FieldKind.Choice, Choices = choices, Required = true };
        }

        private static ListField Zone(bool required)
        {
            return new ListField { Name = "Zone", Label = "Price zone", MaxLength = 5, Upper = true, Required = required, Pattern = "[A-Z0-9]{1,5}", PatternError = "Use up to 5 letters or digits for the price zone." };
        }

        private static ListField Fixed(ListField field) { field.Fixed = true; return field; }
        private static ListField FormOnly(ListField field) { field.FormOnly = true; return field; }
        private static ListField Required(ListField field) { field.Required = true; return field; }
        private static ListField NotRequired(ListField field) { field.Required = false; return field; }
        private static ListField Hint(ListField field, string hint) { field.Hint = hint; return field; }
    }
}
