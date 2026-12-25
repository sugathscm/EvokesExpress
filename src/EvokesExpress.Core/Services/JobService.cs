using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>What a booking form holds. Fields that a job type does not use are ignored.</summary>
    public class NewJob
    {
        public string ServiceCode { get; set; }
        public int CustomerId { get; set; }
        public int? CourierId { get; set; }
        /// <summary>Blank means today.</summary>
        public DateTime? JobDate { get; set; }
        /// <summary>Blank means the user's own branch, or else the first one.</summary>
        public int? BranchId { get; set; }
        public string CustomerReference { get; set; }
        public string PaymentType { get; set; }
        public string ShipperName { get; set; }
        public string ShipperPhone { get; set; }
        public string ShipperAddress { get; set; }
        public string ShipperCountry { get; set; }
        /// <summary>The pickup town. For inbound jobs it comes from the airport.</summary>
        public string Origin { get; set; }
        public string ConsigneeName { get; set; }
        public string ConsigneePhone { get; set; }
        public string ConsigneeAddress { get; set; }
        public string ConsigneeCountry { get; set; }
        public string ConsigneePostalCode { get; set; }
        /// <summary>The delivery town. For outbound jobs it comes from the airport.</summary>
        public string Destination { get; set; }
        public string OriginAirport { get; set; }
        public string DestinationAirport { get; set; }
        public string MasterAwb { get; set; }
        public string AirlineCode { get; set; }
        public string FlightNumber { get; set; }
        public DateTime? FlightDate { get; set; }
        public int? AgentId { get; set; }
        public string AgentReference { get; set; }
        public string CusDecNumber { get; set; }
        public string HsCode { get; set; }
        public string Incoterm { get; set; }
        public string ContentsType { get; set; }
        public string Contents { get; set; }
        public decimal DeclaredValue { get; set; }
        public string DeclaredCurrency { get; set; }
        public decimal CodAmount { get; set; }
        public string Remarks { get; set; }
        public IList<PackageInput> Packages { get; set; }
    }

    public class JobFilter
    {
        public string Text { get; set; }
        public string StatusCode { get; set; }
        /// <summary>A courier's user id, or 0 for jobs without a courier.</summary>
        public int? CourierId { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        /// <summary>"Active" for jobs not finished yet, "Problem" for jobs with a problem, or blank for all.</summary>
        public string Show { get; set; }
        /// <summary>O, I or D, or blank for all.</summary>
        public string JobType { get; set; }
    }

    public class ScanResult
    {
        public string Code { get; set; }
        public string JobNumber { get; set; }
        /// <summary>Null when the job was updated.</summary>
        public string Problem { get; set; }
    }

    /// <summary>What the public may see: no names, phone numbers, addresses, COD or notes.</summary>
    public class TrackingResult
    {
        public string TrackingCode { get; set; }
        public string Origin { get; set; }
        public string Destination { get; set; }
        public int Pieces { get; set; }
        public decimal ActualKg { get; set; }
        public IList<TrackingEvent> Events { get; set; }
    }

    public class TrackingEvent
    {
        public string Text { get; set; }
        public DateTime HappenedAt { get; set; }
        public string Location { get; set; }
    }

    public class JobService
    {
        // 32 characters, without 0, O, 1 and I, which people misread.
        private const string CodeAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        private const int MaxScans = 300;
        /// <summary>Saved value and shown text.</summary>
        public static readonly IDictionary<string, string> JobTypes = new Dictionary<string, string> { { "O", "Outbound" }, { "I", "Inbound" }, { "D", "Domestic" } };
        public static readonly IDictionary<string, string> PaymentTypes = new Dictionary<string, string> { { "Credit", "Credit account" }, { "Cash", "Cash from shipper" }, { "Collect", "Collect from consignee" } };
        public static readonly IDictionary<string, string> ContentsTypes = new Dictionary<string, string> { { "Parcel", "Parcel" }, { "Document", "Documents" } };
        public static readonly string[] Incoterms = { "EXW", "FCA", "FAS", "FOB", "CFR", "CIF", "CPT", "CIP", "DAP", "DPU", "DDP" };
        private readonly EvokesExpressContext _db;

        public JobService(EvokesExpressContext db) { _db = db; }

        /// <summary>Every job query starts here, so couriers only ever get jobs assigned to them.</summary>
        public IQueryable<Job> VisibleTo(User user)
        {
            UserLevels.Demand(user, Permission.SeeJobs);
            IQueryable<Job> jobs = _db.Jobs;
            if (!UserLevels.Can(user, Permission.SeeAllJobs))
            {
                var userId = user.Id;
                jobs = jobs.Where(j => j.CourierId == userId);
            }
            return jobs;
        }

        public IQueryable<Job> Search(User user, JobFilter filter)
        {
            var jobs = VisibleTo(user);
            var text = (filter.Text ?? "").Trim();
            if (text.Length > 0)
            {
                jobs = jobs.Where(j => j.JobNumber.Contains(text) || j.TrackingCode.Contains(text)
                    || j.ConsigneeName.Contains(text) || j.ConsigneePhone.Contains(text) || j.Customer.Name.Contains(text)
                    || j.MasterAwb.Contains(text) || j.AgentReference.Contains(text) || j.CustomerReference.Contains(text));
            }
            if (!string.IsNullOrEmpty(filter.StatusCode)) { jobs = jobs.Where(j => j.StatusCode == filter.StatusCode); }
            if (filter.CourierId == 0) { jobs = jobs.Where(j => j.CourierId == null); }
            else if (filter.CourierId.HasValue) { jobs = jobs.Where(j => j.CourierId == filter.CourierId); }
            if (filter.From.HasValue) { jobs = jobs.Where(j => j.JobDate >= filter.From); }
            if (filter.To.HasValue) { jobs = jobs.Where(j => j.JobDate <= filter.To); }
            if (!string.IsNullOrEmpty(filter.JobType)) { jobs = jobs.Where(j => j.JobType == filter.JobType); }
            if (filter.Show == "Active") { jobs = jobs.Where(j => j.Status.Kind != "Done"); }
            else if (filter.Show == "Problem") { jobs = jobs.Where(j => j.Status.Kind == "Exception"); }
            return jobs;
        }

        public Job Create(User user, NewJob input, string numberPrefix)
        {
            UserLevels.Demand(user, Permission.CreateJobs);
            var service = CheckedService(input, null, null, null);
            CheckCredit(input);
            var weight = WeightCalculator.Calculate(input.Packages, service.VolumetricDivisor, service.RoundUpToKg);
            var now = Clock.Now;

            var job = new Job
            {
                TrackingCode = NewTrackingCode(), JobType = service.JobType, JobDate = now.Date, BranchId = HomeBranch(user),
                StatusCode = "BOOKED", CreatedById = user.Id, CreatedAt = now
            };
            Fill(job, input, service, weight);
            AddPackages(job, input.Packages);
            job.Events.Add(new JobEvent { StatusCode = "BOOKED", HappenedAt = now, Location = job.Origin, UserId = user.Id });

            using (var transaction = _db.Database.BeginTransaction())
            {
                job.JobNumber = Numbers.Next(_db, numberPrefix + service.JobType + now.ToString("yyMM"), 5);
                _db.Jobs.Add(job);
                _db.Audit(user.Id, "job.create", job.JobNumber);
                _db.SaveChanges();
                transaction.Commit();
            }
            return job;
        }

        /// <summary>Corrects a job that is still open. Whoever may book may also edit. The row version stops one person from overwriting another's change.</summary>
        public void Update(User user, int jobId, NewJob input, byte[] rowVersion)
        {
            UserLevels.Demand(user, Permission.CreateJobs);
            var job = VisibleTo(user).Include(j => j.Status).Include(j => j.Packages).SingleOrDefault(j => j.Id == jobId);
            if (job == null) { throw new BusinessException("Job not found."); }
            if (job.Status.Kind == "Done") { throw new BusinessException("This job is closed."); }
            var service = CheckedService(input, job.ServiceCode, job.CustomerId, job.CourierId);
            if (service.JobType != job.JobType)
            {
                throw new BusinessException("The job number shows the job type, so choose a service of the same type.");
            }
            var weight = WeightCalculator.Calculate(input.Packages, service.VolumetricDivisor, service.RoundUpToKg);

            var entry = _db.Entry(job);
            entry.Property(j => j.RowVersion).OriginalValue = rowVersion ?? new byte[8];
            var oldCourierId = job.CourierId;
            var oldCustomerId = job.CustomerId;
            if (input.CustomerId != job.CustomerId || (input.PaymentType ?? "Credit") != job.PaymentType) { CheckCredit(input); }
            var oldCod = job.CodAmount;
            Fill(job, input, service, weight);
            _db.ChangeTracker.DetectChanges();
            if (job.CustomerId != oldCustomerId)
            {
                // Charges not billed yet follow the job to its new customer.
                foreach (var charge in _db.JobCharges.Where(c => c.JobId == jobId && c.BillToId == oldCustomerId && c.InvoiceId == null)) { charge.BillToId = job.CustomerId; }
            }
            if (job.CodAmount != oldCod && _db.CodCollections.Any(c => c.JobId == jobId && !c.IsVoid)) { throw new BusinessException("The COD cash of this job is already recorded, so the amount cannot change."); }
            var changes = EditLabels.Where(l => entry.Property(l.Key).IsModified).Select(l => l.Value).ToList();
            if (job.CourierId != oldCourierId) { changes.Insert(0, "courier " + CourierName(oldCourierId) + " to " + CourierName(job.CourierId)); }
            if (job.CodAmount != oldCod) { changes.Insert(0, "COD " + Money(oldCod) + " to " + Money(job.CodAmount)); }
            if (!SamePackages(job.Packages, input.Packages))
            {
                changes.Add("packages");
                _db.JobPackages.RemoveRange(job.Packages.ToList());
                AddPackages(job, input.Packages);
            }

            // Saved even when only the packages changed, so that the row version is always checked.
            entry.Property(j => j.Contents).IsModified = true;
            if (changes.Count > 0) { _db.Audit(user.Id, "job.edit", job.JobNumber + ": " + string.Join(", ", changes)); }
            try { _db.SaveChanges(); }
            catch (DbUpdateConcurrencyException) { throw new BusinessException("Someone else just updated this job. Open it again and repeat your change."); }
        }

        /// <param name="happenedAt">When it happened, or null for now.</param>
        public void UpdateStatus(User user, int jobId, string statusCode, string location, string receivedBy, string note, DateTime? happenedAt = null)
        {
            UserLevels.Demand(user, Permission.UpdateStatus);
            var job = VisibleTo(user).Include(j => j.Status).SingleOrDefault(j => j.Id == jobId);
            if (job == null) { throw new BusinessException("Job not found."); }
            if (job.Status.Kind == "Done") { throw new BusinessException("This job is closed."); }
            var status = _db.StatusTypes.SingleOrDefault(s => s.Code == statusCode);
            if (status == null || !status.IsActive || status.Code == "BOOKED" || !status.JobTypes.Contains(job.JobType)) { throw new BusinessException("Choose a status."); }

            // There is no default location: a guess would be shown to the customer.
            var place = Text(location, "Location", 120);
            var delivered = status.Code == "DELIVERED";
            var receiver = delivered ? Text(receivedBy, "Received by", 120) : null;
            var cleanNote = string.IsNullOrWhiteSpace(note) ? null : Text(note, "Note", 255);

            if (happenedAt.HasValue && (happenedAt > Clock.Now.AddMinutes(1) || happenedAt < job.JobDate)) { throw new BusinessException("The date and time must be after the job was booked, and not in the future."); }

            job.StatusCode = status.Code;
            job.Status = status;
            job.ReceivedBy = receiver;
            _db.JobEvents.Add(new JobEvent { JobId = job.Id, StatusCode = status.Code, HappenedAt = happenedAt ?? Clock.Now, Location = place, Note = cleanNote, UserId = user.Id });
            _db.Audit(user.Id, "job.status", job.JobNumber + " " + status.Code);
            try { _db.SaveChanges(); }
            catch (DbUpdateConcurrencyException) { throw new BusinessException("Someone else just updated this job. Open it again and check."); }
        }

        /// <summary>
        /// Moves many jobs to one status. Takes job numbers, tracking codes, box barcodes and air waybills, one per line.
        /// A master air waybill moves every job on it.
        /// A problem with one job does not stop the others.
        /// </summary>
        public IList<ScanResult> UpdateMany(User user, string scanned, string statusCode, string location, string note, DateTime? happenedAt = null)
        {
            UserLevels.Demand(user, Permission.UpdateStatus);
            var codes = (scanned ?? "").Split('\r', '\n').Select(c => c.Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct().ToList();
            if (codes.Count == 0) { throw new BusinessException("Scan or type at least one job."); }
            if (codes.Count > MaxScans) { throw new BusinessException("Update up to " + MaxScans + " codes at a time."); }
            var status = _db.StatusTypes.AsNoTracking().SingleOrDefault(s => s.Code == statusCode);
            if (status == null || !status.IsActive || status.Code == "BOOKED") { throw new BusinessException("Choose a status."); }
            if (status.Code == "DELIVERED") { throw new BusinessException("Mark deliveries on the job itself, with the receiver's name."); }
            Text(location, "Location", 120);
            if (!string.IsNullOrWhiteSpace(note)) { Text(note, "Note", 255); }

            var wanted = codes.Concat(codes.Select(WithoutBoxNumber)).Concat(codes.Select(AsMasterAwb)).Distinct().ToList();
            var jobs = VisibleTo(user).AsNoTracking()
                .Where(j => wanted.Contains(j.JobNumber) || wanted.Contains(j.TrackingCode) || wanted.Contains(j.MasterAwb) || wanted.Contains(j.AgentReference))
                .Select(j => new { j.Id, j.JobNumber, j.TrackingCode, j.MasterAwb, j.AgentReference, j.JobType, j.StatusCode, Closed = j.Status.Kind == "Done" }).ToList();
            var results = new List<ScanResult>();
            var done = new HashSet<int>();
            foreach (var code in codes)
            {
                var found = jobs.Where(j => j.JobNumber == code || j.TrackingCode == code).ToList();
                if (found.Count == 0) { found = jobs.Where(j => j.JobNumber == WithoutBoxNumber(code)).ToList(); }
                // Air waybill numbers can come back years later, so they reach open jobs only.
                if (found.Count == 0) { found = jobs.Where(j => !j.Closed && (j.MasterAwb == AsMasterAwb(code) || string.Equals(j.AgentReference, code, StringComparison.OrdinalIgnoreCase))).ToList(); }
                if (found.Count == 0)
                {
                    results.Add(new ScanResult { Code = code, Problem = "Not found." });
                    continue;
                }
                foreach (var job in found.Where(j => done.Add(j.Id))) // the same job can be scanned as several boxes
                {
                    var result = new ScanResult { Code = code, JobNumber = job.JobNumber };
                    results.Add(result);
                    if (job.StatusCode == status.Code) { result.Problem = "Already at this status."; }
                    else if (!status.JobTypes.Contains(job.JobType)) { result.Problem = "This status is not used for this type of job."; }
                    else
                    {
                        try { UpdateStatus(user, job.Id, status.Code, location, null, note, happenedAt); }
                        catch (BusinessException error)
                        {
                            result.Problem = error.Message;
                            ForgetChanges();
                        }
                    }
                }
            }
            return results;
        }

        /// <summary>The barcode on one box: the job number and the number of the box.</summary>
        public static string BoxCode(string jobNumber, int box)
        {
            return jobNumber + "-" + box.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Scanners read air waybills with or without the dash.</summary>
        private static string AsMasterAwb(string code)
        {
            var digits = code.Replace("-", "").Replace(" ", "");
            return digits.Length == 11 && digits.All(char.IsDigit) ? digits.Substring(0, 3) + "-" + digits.Substring(3) : code;
        }

        private static string WithoutBoxNumber(string code) { return Regex.Replace(code, @"-[0-9]{1,6}\z", ""); }

        /// <summary>Stops a failed update from being saved again with the next job.</summary>
        private void ForgetChanges()
        {
            foreach (var entry in _db.ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged).ToList())
            {
                entry.State = EntityState.Detached;
            }
        }

        public TrackingResult Track(string trackingCode)
        {
            var code = (trackingCode ?? "").Trim().ToUpperInvariant();
            var job = _db.Jobs.AsNoTracking().Where(j => j.TrackingCode == code)
                .Select(j => new { j.Id, j.TrackingCode, j.Origin, j.Destination, j.Pieces, j.ActualKg }).SingleOrDefault();
            if (job == null) { return null; }
            return new TrackingResult
            {
                TrackingCode = job.TrackingCode, Origin = job.Origin, Destination = job.Destination, Pieces = job.Pieces, ActualKg = job.ActualKg,
                Events = _db.JobEvents.AsNoTracking().Where(e => e.JobId == job.Id && e.Status.ShowOnTracking).OrderByDescending(e => e.HappenedAt).ThenByDescending(e => e.Id)
                    .Select(e => new TrackingEvent { Text = e.Status.PublicText, HappenedAt = e.HappenedAt, Location = e.Location }).ToList()
            };
        }

        /// <summary>COD and courier are listed separately, with their old and new values.</summary>
        private static readonly Dictionary<string, string> EditLabels = new Dictionary<string, string>
        {
            { "ServiceCode", "service" }, { "CustomerId", "customer" }, { "ShipperName", "shipper name" }, { "Origin", "from" },
            { "ConsigneeName", "consignee name" }, { "ConsigneePhone", "consignee phone" }, { "ConsigneeAddress", "consignee address" },
            { "Destination", "to" }, { "Contents", "contents" }, { "JobDate", "date" }, { "BranchId", "branch" }, { "CustomerReference", "customer reference" }, { "PaymentType", "payment" },
            { "ShipperPhone", "shipper phone" }, { "ShipperAddress", "shipper address" }, { "ShipperCountry", "shipper country" }, { "ConsigneeCountry", "consignee country" },
            { "ConsigneePostalCode", "consignee postal code" }, { "OriginAirport", "origin airport" }, { "DestinationAirport", "destination airport" }, { "MasterAwb", "master AWB" },
            { "AirlineCode", "airline" }, { "FlightNumber", "flight number" }, { "FlightDate", "flight date" }, { "AgentId", "agent" }, { "AgentReference", "agent AWB" }, { "CusDecNumber", "CusDec number" },
            { "HsCode", "HS code" }, { "Incoterm", "incoterm" }, { "ContentsType", "contents type" }, { "DeclaredValue", "declared value" }, { "DeclaredCurrency", "declared currency" }, { "Remarks", "remarks" }
        };

        /// <summary>The service, customer and courier already on a job stay valid after they are switched off.</summary>
        private ServiceType CheckedService(NewJob input, string currentService, int? currentCustomerId, int? currentCourierId)
        {
            var service = _db.ServiceTypes.SingleOrDefault(s => s.Code == input.ServiceCode);
            if (service == null || (!service.IsActive && service.Code != currentService)) { throw new BusinessException("Choose a service."); }
            if (input.CustomerId != currentCustomerId && !_db.Customers.Any(c => c.Id == input.CustomerId && c.IsActive && (c.IsCustomer || c.IsAgent)))
            {
                throw new BusinessException("Choose a customer.");
            }
            if (input.CourierId.HasValue && input.CourierId != currentCourierId
                && !_db.Users.Any(u => u.Id == input.CourierId.Value && u.Role == UserLevels.Courier && u.IsActive))
            {
                throw new BusinessException("Choose a courier from the list.");
            }
            if (input.CodAmount < 0 || input.CodAmount > 9999999999m || decimal.Round(input.CodAmount, 2) != input.CodAmount)
            {
                throw new BusinessException("Enter COD as an amount, such as 4500.00.");
            }
            if (service.JobType == "O" && input.CodAmount > 0) { throw new BusinessException("COD is not available for outbound jobs."); }
            return service;
        }

        private void Fill(Job job, NewJob input, ServiceType service, WeightResult weight)
        {
            var places = new PlaceFinder(_db);
            var date = input.JobDate.HasValue ? input.JobDate.Value.Date : job.JobDate;
            if (date != job.JobDate && (date < Clock.Now.Date.AddDays(-60) || date > Clock.Now.Date.AddDays(30))) { throw new BusinessException("The date must be within the last 60 days or the next 30."); }
            job.JobDate = date;
            if (input.BranchId.HasValue && input.BranchId != job.BranchId)
            {
                if (!_db.Branches.Any(b => b.Id == input.BranchId && b.IsActive)) { throw new BusinessException("Choose a branch from the list."); }
                job.BranchId = input.BranchId.Value;
            }
            job.ServiceCode = service.Code;
            job.CustomerId = input.CustomerId;
            job.CourierId = input.CourierId;
            job.CustomerReference = Optional(input.CustomerReference, "Customer reference", 60);
            job.PaymentType = OneOf(input.PaymentType ?? "Credit", PaymentTypes.Keys, "Payment");
            job.ShipperName = Text(input.ShipperName, "Shipper name", 150);
            job.ShipperPhone = Optional(input.ShipperPhone, "Shipper phone", 40);
            job.ShipperAddress = Optional(input.ShipperAddress, "Shipper address", 255);
            job.ConsigneeName = Text(input.ConsigneeName, "Consignee name", 150);
            job.ConsigneePhone = Text(input.ConsigneePhone, "Consignee phone", 40);
            job.ConsigneeAddress = Text(input.ConsigneeAddress, "Consignee address", 255);
            job.ConsigneePostalCode = Optional(input.ConsigneePostalCode, "Consignee postal code", 20);
            job.ShipperCountry = service.JobType == "I" ? Country(input.ShipperCountry, "Shipper country") : null;
            job.ConsigneeCountry = service.JobType == "O" ? Country(input.ConsigneeCountry, "Consignee country") : null;

            var from = service.JobType == "D" ? null : places.Airport(input.OriginAirport, "Origin airport");
            var to = service.JobType == "D" ? null : places.Airport(input.DestinationAirport, "Destination airport");
            if (from != null && from.Code == to.Code) { throw new BusinessException("The origin and destination airports are the same."); }
            job.OriginAirport = from == null ? null : from.Code;
            job.DestinationAirport = to == null ? null : to.Code;
            job.Origin = service.JobType == "I" ? from.City + " (" + from.Code + ")" : Text(input.Origin, "Pickup town", 80);
            job.Destination = service.JobType == "O" ? to.City + " (" + to.Code + ")" : Text(input.Destination, "Delivery town", 80);
            var pickup = service.JobType == "I" ? null : places.Town(input.Origin);
            var delivery = service.JobType == "O" ? null : places.Town(input.Destination);
            job.OriginTownId = pickup == null ? (int?)null : pickup.Id;
            job.DestinationTownId = delivery == null ? (int?)null : delivery.Id;

            var flies = service.JobType != "D";
            job.MasterAwb = flies ? PlaceFinder.MasterAwb(input.MasterAwb) : null;
            job.AirlineCode = flies ? Airline(input.AirlineCode, job.MasterAwb) : null;
            job.FlightNumber = flies ? Upper(Optional(input.FlightNumber, "Flight number", 10)) : null;
            job.FlightDate = flies ? input.FlightDate : null;
            if (flies && input.AgentId.HasValue && input.AgentId != job.AgentId && !_db.Customers.Any(c => c.Id == input.AgentId && c.IsActive && c.IsAgent)) { throw new BusinessException("Choose an agent from the list."); }
            job.AgentId = flies ? input.AgentId : null;
            job.AgentReference = flies ? Upper(Optional(input.AgentReference, "Agent AWB", 40)) : null;
            job.CusDecNumber = flies ? Optional(input.CusDecNumber, "CusDec number", 40) : null;
            job.HsCode = flies ? Optional(input.HsCode, "HS code", 12) : null;
            if (job.HsCode != null && !Regex.IsMatch(job.HsCode, @"\A[0-9][0-9.]{3,11}\z")) { throw new BusinessException("Enter the HS code as digits, such as 0902.10."); }
            job.Incoterm = flies && !string.IsNullOrWhiteSpace(input.Incoterm) ? OneOf(input.Incoterm, Incoterms, "Incoterm") : null;

            job.ContentsType = OneOf(input.ContentsType ?? "Parcel", ContentsTypes.Keys, "Contents type");
            job.Contents = Text(input.Contents, "Contents", 200);
            if (input.DeclaredValue < 0 || input.DeclaredValue > 99999999999m || decimal.Round(input.DeclaredValue, 2) != input.DeclaredValue) { throw new BusinessException("Enter the declared value as an amount, such as 160.00."); }
            job.DeclaredValue = input.DeclaredValue;
            var currency = input.DeclaredCurrency ?? "LKR";
            if (currency != job.DeclaredCurrency && !_db.Currencies.Any(c => c.Code == currency && c.IsActive)) { throw new BusinessException("Choose a declared currency."); }
            job.DeclaredCurrency = currency;
            job.Remarks = Optional(input.Remarks, "Remarks", 500);
            job.CodAmount = input.CodAmount;
            job.Pieces = weight.Pieces;
            job.ActualKg = weight.ActualKg;
            job.VolumetricKg = weight.VolumetricKg;
            job.ChargeableKg = weight.ChargeableKg;
        }

        /// <summary>Stops new credit jobs for a customer who already owes the credit limit or more.</summary>
        private void CheckCredit(NewJob input)
        {
            if ((input.PaymentType ?? "Credit") != "Credit") { return; }
            var customer = _db.Customers.AsNoTracking().SingleOrDefault(c => c.Id == input.CustomerId);
            if (customer != null && customer.CreditLimit > 0 && BillingService.Owed(_db, customer.Id) >= customer.CreditLimit)
            {
                throw new BusinessException(customer.Name + " has reached the credit limit. Take cash, or ask an accountant or manager.");
            }
        }

        private int HomeBranch(User user)
        {
            return user.BranchId ?? _db.Branches.Where(b => b.IsActive).OrderBy(b => b.Id).Select(b => (int?)b.Id).FirstOrDefault() ?? throw new BusinessException("Add a branch first.");
        }

        private string Country(string code, string label)
        {
            if (string.IsNullOrEmpty(code) || !_db.Countries.Any(c => c.Code == code)) { throw new BusinessException("Choose: " + label + "."); }
            return code;
        }

        /// <summary>The first three digits of the master air waybill name the airline.</summary>
        private string Airline(string code, string masterAwb)
        {
            code = Upper(Optional(code, "Airline", 2));
            var prefix = masterAwb == null ? null : masterAwb.Substring(0, 3);
            if (code == null) { return prefix == null ? null : _db.Airlines.Where(a => a.AwbPrefix == prefix).Select(a => a.Code).SingleOrDefault(); }
            var airline = _db.Airlines.AsNoTracking().SingleOrDefault(a => a.Code == code);
            if (airline == null) { throw new BusinessException("Airline: use the 2-letter code of an airline in the list, such as UL."); }
            if (prefix != null && airline.AwbPrefix != null && airline.AwbPrefix != prefix) { throw new BusinessException("Master AWB " + masterAwb + " does not belong to " + airline.Name + "."); }
            return code;
        }

        private static string Upper(string text) { return text == null ? null : text.ToUpperInvariant(); }

        private static string OneOf(string value, IEnumerable<string> allowed, string label)
        {
            if (!allowed.Contains(value)) { throw new BusinessException("Choose from the list: " + label + "."); }
            return value;
        }

        private static string Optional(string value, string label, int maxLength)
        {
            return string.IsNullOrWhiteSpace(value) ? null : Text(value, label, maxLength);
        }

        private static void AddPackages(Job job, IEnumerable<PackageInput> packages)
        {
            foreach (var p in packages)
            {
                job.Packages.Add(new JobPackage { Quantity = p.Quantity, LengthCm = p.LengthCm, WidthCm = p.WidthCm, HeightCm = p.HeightCm, WeightKg = p.WeightKg, Description = Optional(p.Description, "Package description", 100) });
            }
        }

        private static bool SamePackages(IEnumerable<JobPackage> saved, IEnumerable<PackageInput> input)
        {
            return saved.OrderBy(p => p.Id).Select(p => Tuple.Create(p.Quantity, p.LengthCm, p.WidthCm, p.HeightCm, p.WeightKg, (p.Description ?? "").Trim()))
                .SequenceEqual(input.Select(p => Tuple.Create(p.Quantity, p.LengthCm, p.WidthCm, p.HeightCm, p.WeightKg, (p.Description ?? "").Trim())));
        }

        private string CourierName(int? id)
        {
            return id.HasValue ? _db.Users.Where(u => u.Id == id.Value).Select(u => u.Username).Single() : "none";
        }

        private static string Money(decimal amount) { return amount.ToString("0.00", CultureInfo.InvariantCulture); }

        private static string NewTrackingCode()
        {
            var bytes = new byte[12];
            using (var random = RandomNumberGenerator.Create()) { random.GetBytes(bytes); }
            var code = new StringBuilder(12);
            foreach (var b in bytes) { code.Append(CodeAlphabet[b % 32]); }
            return code.ToString();
        }

        private static string Text(string value, string label, int maxLength)
        {
            value = (value ?? "").Trim();
            if (value.Length == 0) { throw new BusinessException("Enter: " + label + "."); }
            if (value.Length > maxLength) { throw new BusinessException(label + " is too long."); }
            return value;
        }
    }
}
