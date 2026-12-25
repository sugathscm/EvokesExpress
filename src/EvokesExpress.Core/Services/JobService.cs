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
    public class NewJob
    {
        public string ServiceCode { get; set; }
        public int CustomerId { get; set; }
        public int? CourierId { get; set; }
        public string ShipperName { get; set; }
        public string Origin { get; set; }
        public string ConsigneeName { get; set; }
        public string ConsigneePhone { get; set; }
        public string ConsigneeAddress { get; set; }
        public string Destination { get; set; }
        public string Contents { get; set; }
        public decimal CodAmount { get; set; }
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
                    || j.ConsigneeName.Contains(text) || j.ConsigneePhone.Contains(text) || j.Customer.Name.Contains(text));
            }
            if (!string.IsNullOrEmpty(filter.StatusCode)) { jobs = jobs.Where(j => j.StatusCode == filter.StatusCode); }
            if (filter.CourierId == 0) { jobs = jobs.Where(j => j.CourierId == null); }
            else if (filter.CourierId.HasValue) { jobs = jobs.Where(j => j.CourierId == filter.CourierId); }
            if (filter.From.HasValue) { jobs = jobs.Where(j => j.JobDate >= filter.From); }
            if (filter.To.HasValue) { jobs = jobs.Where(j => j.JobDate <= filter.To); }
            if (filter.Show == "Active") { jobs = jobs.Where(j => j.Status.Kind != "Done"); }
            else if (filter.Show == "Problem") { jobs = jobs.Where(j => j.Status.Kind == "Exception"); }
            return jobs;
        }

        public Job Create(User user, NewJob input, string numberPrefix)
        {
            UserLevels.Demand(user, Permission.CreateJobs);
            var service = CheckedService(input, null, null, null);
            var weight = WeightCalculator.Calculate(input.Packages, service.VolumetricDivisor, service.RoundUpToKg);
            var now = Clock.Now;

            var job = new Job
            {
                TrackingCode = NewTrackingCode(), JobType = service.JobType, JobDate = now.Date,
                StatusCode = "BOOKED", CreatedById = user.Id, CreatedAt = now
            };
            Fill(job, input, service, weight);
            AddPackages(job, input.Packages);
            job.Events.Add(new JobEvent { StatusCode = "BOOKED", HappenedAt = now, Location = job.Origin, UserId = user.Id });

            using (var transaction = _db.Database.BeginTransaction())
            {
                job.JobNumber = NextNumber(numberPrefix + service.JobType + now.ToString("yyMM"));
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
            var oldCod = job.CodAmount;
            Fill(job, input, service, weight);
            _db.ChangeTracker.DetectChanges();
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

        public void UpdateStatus(User user, int jobId, string statusCode, string location, string receivedBy, string note)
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

            job.StatusCode = status.Code;
            job.Status = status;
            job.ReceivedBy = receiver;
            _db.JobEvents.Add(new JobEvent { JobId = job.Id, StatusCode = status.Code, HappenedAt = Clock.Now, Location = place, Note = cleanNote, UserId = user.Id });
            _db.Audit(user.Id, "job.status", job.JobNumber + " " + status.Code);
            try { _db.SaveChanges(); }
            catch (DbUpdateConcurrencyException) { throw new BusinessException("Someone else just updated this job. Open it again and check."); }
        }

        /// <summary>
        /// Moves many jobs to one status. Takes job numbers, tracking codes and box barcodes, one per line.
        /// A problem with one job does not stop the others.
        /// </summary>
        public IList<ScanResult> UpdateMany(User user, string scanned, string statusCode, string location, string note)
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

            var wanted = codes.Concat(codes.Select(WithoutBoxNumber)).Distinct().ToList();
            var jobs = VisibleTo(user).AsNoTracking().Where(j => wanted.Contains(j.JobNumber) || wanted.Contains(j.TrackingCode))
                .Select(j => new { j.Id, j.JobNumber, j.TrackingCode, j.JobType, j.StatusCode }).ToList();
            var results = new List<ScanResult>();
            var done = new HashSet<int>();
            foreach (var code in codes)
            {
                var job = jobs.FirstOrDefault(j => j.JobNumber == code || j.TrackingCode == code)
                    ?? jobs.FirstOrDefault(j => j.JobNumber == WithoutBoxNumber(code));
                if (job == null)
                {
                    results.Add(new ScanResult { Code = code, Problem = "Not found." });
                    continue;
                }
                if (!done.Add(job.Id)) { continue; } // another box of the same job
                var result = new ScanResult { Code = code, JobNumber = job.JobNumber };
                results.Add(result);
                if (job.StatusCode == status.Code) { result.Problem = "Already at this status."; }
                else if (!status.JobTypes.Contains(job.JobType)) { result.Problem = "This status is not used for this type of job."; }
                else
                {
                    try { UpdateStatus(user, job.Id, status.Code, location, null, note); }
                    catch (BusinessException error)
                    {
                        result.Problem = error.Message;
                        ForgetChanges();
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
                Events = _db.JobEvents.AsNoTracking().Where(e => e.JobId == job.Id && e.Status.ShowOnTracking).OrderByDescending(e => e.Id)
                    .Select(e => new TrackingEvent { Text = e.Status.PublicText, HappenedAt = e.HappenedAt, Location = e.Location }).ToList()
            };
        }

        /// <summary>COD and courier are listed separately, with their old and new values.</summary>
        private static readonly Dictionary<string, string> EditLabels = new Dictionary<string, string>
        {
            { "ServiceCode", "service" }, { "CustomerId", "customer" }, { "ShipperName", "shipper name" }, { "Origin", "from" },
            { "ConsigneeName", "consignee name" }, { "ConsigneePhone", "consignee phone" }, { "ConsigneeAddress", "consignee address" },
            { "Destination", "to" }, { "Contents", "contents" }
        };

        /// <summary>The service, customer and courier already on a job stay valid after they are switched off.</summary>
        private ServiceType CheckedService(NewJob input, string currentService, int? currentCustomerId, int? currentCourierId)
        {
            var service = _db.ServiceTypes.SingleOrDefault(s => s.Code == input.ServiceCode);
            if (service == null || (!service.IsActive && service.Code != currentService)) { throw new BusinessException("Choose a service."); }
            if (input.CustomerId != currentCustomerId && !_db.Customers.Any(c => c.Id == input.CustomerId && c.IsActive))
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

        private static void Fill(Job job, NewJob input, ServiceType service, WeightResult weight)
        {
            job.ServiceCode = service.Code;
            job.CustomerId = input.CustomerId;
            job.CourierId = input.CourierId;
            job.ShipperName = Text(input.ShipperName, "Shipper name", 150);
            job.Origin = Text(input.Origin, "From", 80);
            job.ConsigneeName = Text(input.ConsigneeName, "Consignee name", 150);
            job.ConsigneePhone = Text(input.ConsigneePhone, "Consignee phone", 40);
            job.ConsigneeAddress = Text(input.ConsigneeAddress, "Consignee address", 255);
            job.Destination = Text(input.Destination, "To", 80);
            job.Contents = Text(input.Contents, "Contents", 200);
            job.CodAmount = input.CodAmount;
            job.Pieces = weight.Pieces;
            job.ActualKg = weight.ActualKg;
            job.VolumetricKg = weight.VolumetricKg;
            job.ChargeableKg = weight.ChargeableKg;
        }

        private static void AddPackages(Job job, IEnumerable<PackageInput> packages)
        {
            foreach (var p in packages)
            {
                job.Packages.Add(new JobPackage { Quantity = p.Quantity, LengthCm = p.LengthCm, WidthCm = p.WidthCm, HeightCm = p.HeightCm, WeightKg = p.WeightKg });
            }
        }

        private static bool SamePackages(IEnumerable<JobPackage> saved, IEnumerable<PackageInput> input)
        {
            return saved.OrderBy(p => p.Id).Select(p => Tuple.Create(p.Quantity, p.LengthCm, p.WidthCm, p.HeightCm, p.WeightKg))
                .SequenceEqual(input.Select(p => Tuple.Create(p.Quantity, p.LengthCm, p.WidthCm, p.HeightCm, p.WeightKg)));
        }

        private string CourierName(int? id)
        {
            return id.HasValue ? _db.Users.Where(u => u.Id == id.Value).Select(u => u.Username).Single() : "none";
        }

        private static string Money(decimal amount) { return amount.ToString("0.00", CultureInfo.InvariantCulture); }

        /// <summary>The lock is held until the transaction ends, so two bookings cannot share a number.</summary>
        private string NextNumber(string series)
        {
            const string sql = @"MERGE dbo.NumberSeries WITH (HOLDLOCK) AS target
USING (SELECT @p0 AS Name) AS source ON target.Name = source.Name
WHEN MATCHED THEN UPDATE SET LastNumber = target.LastNumber + 1
WHEN NOT MATCHED THEN INSERT (Name, LastNumber) VALUES (source.Name, 1)
OUTPUT inserted.LastNumber;";
            var number = _db.Database.SqlQuery<int>(sql, series).ToList().Single();
            return series + number.ToString("D5");
        }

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
