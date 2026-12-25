using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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

        public IQueryable<Job> Search(User user, string text)
        {
            var jobs = VisibleTo(user);
            text = (text ?? "").Trim();
            if (text.Length > 0)
            {
                jobs = jobs.Where(j => j.JobNumber.Contains(text) || j.TrackingCode.Contains(text)
                    || j.ConsigneeName.Contains(text) || j.ConsigneePhone.Contains(text) || j.Customer.Name.Contains(text));
            }
            return jobs;
        }

        public Job Create(User user, NewJob input, string numberPrefix)
        {
            UserLevels.Demand(user, Permission.CreateJobs);
            var service = _db.ServiceTypes.SingleOrDefault(s => s.Code == input.ServiceCode);
            if (service == null) { throw new BusinessException("Choose a service."); }
            if (!_db.Customers.Any(c => c.Id == input.CustomerId && c.IsActive)) { throw new BusinessException("Choose a customer."); }
            if (input.CourierId.HasValue && !_db.Users.Any(u => u.Id == input.CourierId.Value && u.Role == UserLevels.Courier && u.IsActive))
            {
                throw new BusinessException("Choose a courier from the list.");
            }
            if (input.CodAmount < 0 || input.CodAmount > 9999999999m || decimal.Round(input.CodAmount, 2) != input.CodAmount)
            {
                throw new BusinessException("Enter COD as an amount, such as 4500.00.");
            }
            if (service.JobType == "O" && input.CodAmount > 0) { throw new BusinessException("COD is not available for outbound jobs."); }
            var weight = WeightCalculator.Calculate(input.Packages, service.VolumetricDivisor, service.RoundUpToKg);
            var now = Clock.Now;

            var job = new Job
            {
                TrackingCode = NewTrackingCode(), JobType = service.JobType, ServiceCode = service.Code,
                CustomerId = input.CustomerId, CourierId = input.CourierId, JobDate = now.Date,
                ShipperName = Text(input.ShipperName, "Shipper name", 150), Origin = Text(input.Origin, "From", 80),
                ConsigneeName = Text(input.ConsigneeName, "Consignee name", 150), ConsigneePhone = Text(input.ConsigneePhone, "Consignee phone", 40),
                ConsigneeAddress = Text(input.ConsigneeAddress, "Consignee address", 255), Destination = Text(input.Destination, "To", 80),
                Contents = Text(input.Contents, "Contents", 200), CodAmount = input.CodAmount,
                Pieces = weight.Pieces, ActualKg = weight.ActualKg, VolumetricKg = weight.VolumetricKg, ChargeableKg = weight.ChargeableKg,
                StatusCode = "BOOKED", CreatedById = user.Id, CreatedAt = now
            };
            foreach (var p in input.Packages)
            {
                job.Packages.Add(new JobPackage { Quantity = p.Quantity, LengthCm = p.LengthCm, WidthCm = p.WidthCm, HeightCm = p.HeightCm, WeightKg = p.WeightKg });
            }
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

        public void UpdateStatus(User user, int jobId, string statusCode, string location, string receivedBy, string note)
        {
            UserLevels.Demand(user, Permission.UpdateStatus);
            var job = VisibleTo(user).Include(j => j.Status).SingleOrDefault(j => j.Id == jobId);
            if (job == null) { throw new BusinessException("Job not found."); }
            if (job.Status.Kind == "Done") { throw new BusinessException("This job is closed."); }
            var status = _db.StatusTypes.SingleOrDefault(s => s.Code == statusCode);
            if (status == null || status.Code == "BOOKED" || !status.JobTypes.Contains(job.JobType)) { throw new BusinessException("Choose a status."); }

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

        public TrackingResult Track(string trackingCode)
        {
            var code = (trackingCode ?? "").Trim().ToUpperInvariant();
            var job = _db.Jobs.AsNoTracking().Where(j => j.TrackingCode == code)
                .Select(j => new { j.Id, j.TrackingCode, j.Origin, j.Destination, j.Pieces, j.ActualKg }).SingleOrDefault();
            if (job == null) { return null; }
            return new TrackingResult
            {
                TrackingCode = job.TrackingCode, Origin = job.Origin, Destination = job.Destination, Pieces = job.Pieces, ActualKg = job.ActualKg,
                Events = _db.JobEvents.AsNoTracking().Where(e => e.JobId == job.Id).OrderByDescending(e => e.Id)
                    .Select(e => new TrackingEvent { Text = e.Status.PublicText, HappenedAt = e.HappenedAt, Location = e.Location }).ToList()
            };
        }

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
