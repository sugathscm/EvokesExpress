using System;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;

namespace EvokesExpress.Tests
{
    /// <summary>Runs the real script and services on a throwaway SQL Server database.</summary>
    [TestClass]
    public class DatabaseTests
    {
        private const string Password = "Password-123";
        private static readonly string Server = Environment.GetEnvironmentVariable("TEST_SQL_SERVER") ?? @"(localdb)\MSSQLLocalDB";
        private static readonly string Name = "EvokesExpressTest_" + Guid.NewGuid().ToString("N");
        private static User _admin, _operations, _accountant, _manager, _rider, _otherRider;
        private static int _customerId;
        private EvokesExpressContext _db;

        private static string Connection(string database)
        {
            return "Data Source=" + Server + ";Initial Catalog=" + database + ";Integrated Security=True";
        }

        private static void Run(string database, string sql)
        {
            using (var connection = new SqlConnection(Connection(database)))
            using (var command = new SqlCommand(sql, connection))
            {
                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        [ClassInitialize]
        public static void CreateDatabase(TestContext context)
        {
            Run("master", "CREATE DATABASE [" + Name + "]");
            Run("master", "ALTER DATABASE [" + Name + "] SET COMPATIBILITY_LEVEL = 150"); // SQL Server 2019
            foreach (var script in Directory.GetFiles(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "database"), "*.sql").OrderBy(f => f)) { Run(Name, File.ReadAllText(script)); }
            using (var db = new EvokesExpressContext(Connection(Name)))
            {
                var users = new UserService(db);
                _admin = users.CreateFirstAdministrator("admin", "Admin", Password);
                _operations = users.Create(_admin, "ops1", "Operations", "Operations", Password);
                _accountant = users.Create(_admin, "acc1", "Accounts", "Accountant", Password);
                _manager = users.Create(_admin, "mgr1", "Manager", "Manager", Password);
                _rider = users.Create(_admin, "rider1", "Rider One", UserLevels.Courier, Password);
                _otherRider = users.Create(_admin, "rider2", "Rider Two", UserLevels.Courier, Password);
                var customer = new Customer { Name = "Test Store", Code = "TEST", CountryCode = "LK", BillingCurrency = "LKR", BillingModel = "Credit", IsCustomer = true, IsActive = true, CreatedAt = Clock.Now };
                db.Customers.Add(customer);
                db.SaveChanges();
                _customerId = customer.Id;
            }
        }

        [ClassCleanup]
        public static void DropDatabase()
        {
            SqlConnection.ClearAllPools();
            Run("master", "ALTER DATABASE [" + Name + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + Name + "]");
        }

        [TestInitialize] public void Open() { _db = new EvokesExpressContext(Connection(Name)); }
        [TestCleanup] public void Close() { _db.Dispose(); }

        private static NewJob Input(string service = "DOM-STD")
        {
            return new NewJob
            {
                ServiceCode = service, CustomerId = _customerId, CourierId = _rider.Id, ShipperName = "Test Store", Origin = "Colombo",
                ConsigneeName = "S. Fernando", ConsigneePhone = "0770000000", ConsigneeAddress = "21 Lake Road", Destination = "Kandy",
                Contents = "Books", CodAmount = 4500, ShipperCountry = "AE", ConsigneeCountry = "AE", OriginAirport = service.EndsWith("IN") ? "DXB" : "CMB", DestinationAirport = service.EndsWith("IN") ? "CMB" : "DXB", Packages = new[] { WeightTests.Pack(1, 30, 20, 15, 1.255m) }
            };
        }

        private static void Refused(Action action) { Assert.ThrowsException<BusinessException>(action); }

        [TestMethod]
        public void Every_table_matches_its_class()
        {
            _db.Users.Take(1).ToList(); _db.LoginAttempts.Take(1).ToList(); _db.Customers.Take(1).ToList();
            _db.Jobs.Take(1).ToList(); _db.JobPackages.Take(1).ToList(); _db.JobEvents.Take(1).ToList(); _db.AuditEntries.Take(1).ToList();
            Assert.AreEqual(6, _db.ServiceTypes.Count());
            Assert.AreEqual(20, _db.StatusTypes.Count());
            foreach (var list in ListCatalog.All) { Assert.IsTrue(new ListService(_db).Rows(_admin, list, null).Count > 0 || new[] { "staff", "agents", "suppliers" }.Contains(list.Key), list.Key); }
        }

        [TestMethod]
        public void Job_numbers_follow_each_other()
        {
            var jobs = new JobService(_db);
            var first = jobs.Create(_operations, Input(), "EX").JobNumber;
            var second = jobs.Create(_operations, Input(), "EX").JobNumber;
            StringAssert.StartsWith(first, "EXD" + Clock.Now.ToString("yy"));
            Assert.AreEqual(int.Parse(first.Substring(7)) + 1, int.Parse(second.Substring(7)));
        }

        [TestMethod]
        public void Weights_keep_three_decimals()
        {
            var id = new JobService(_db).Create(_operations, Input(), "EX").Id;
            using (var fresh = new EvokesExpressContext(Connection(Name)))
            {
                Assert.AreEqual(1.255m, fresh.Jobs.Single(j => j.Id == id).ActualKg);
                Assert.AreEqual(1.255m, fresh.JobPackages.Single(p => p.JobId == id).WeightKg);
            }
        }

        [TestMethod]
        public void Booking_rules_are_enforced()
        {
            var jobs = new JobService(_db);
            Refused(() => jobs.Create(_accountant, Input(), "EX"));
            Refused(() => jobs.Create(_operations, Input("IEX-OUT"), "EX")); // COD on outbound
            var notCourier = Input();
            notCourier.CourierId = _accountant.Id;
            Refused(() => jobs.Create(_operations, notCourier, "EX"));
        }

        [TestMethod]
        public void Couriers_see_only_their_own_jobs()
        {
            var jobs = new JobService(_db);
            var id = jobs.Create(_operations, Input(), "EX").Id;
            Assert.IsTrue(jobs.VisibleTo(_rider).Any(j => j.Id == id));
            Assert.IsFalse(jobs.VisibleTo(_otherRider).Any());
            Refused(() => jobs.UpdateStatus(_otherRider, id, "OFD", "Kandy", null, null));
        }

        [TestMethod]
        public void Status_rules_and_public_tracking()
        {
            var jobs = new JobService(_db);
            var job = jobs.Create(_operations, Input(), "EX");
            Refused(() => jobs.UpdateStatus(_rider, job.Id, "OFD", "", null, null));
            Refused(() => jobs.UpdateStatus(_rider, job.Id, "ARRIVED", "Kandy", null, null)); // flight status on a domestic job
            Refused(() => jobs.UpdateStatus(_rider, job.Id, "DELIVERED", "Kandy", "", null));
            jobs.UpdateStatus(_rider, job.Id, "DELIVERED", "Kandy", "S. Fernando", "Left with guard");
            Refused(() => jobs.UpdateStatus(_rider, job.Id, "OFD", "Kandy", null, null));

            Assert.IsNull(jobs.Track(job.JobNumber));
            var tracked = jobs.Track(job.TrackingCode.ToLowerInvariant());
            Assert.AreEqual("Delivered", tracked.Events[0].Text);
            Assert.AreEqual(2, tracked.Events.Count);
        }

        [TestMethod]
        public void Editing_corrects_a_job_and_logs_what_changed()
        {
            var jobs = new JobService(_db);
            var input = Input();
            input.CourierId = null;
            var job = jobs.Create(_operations, input, "EX");
            input.CourierId = _rider.Id;
            input.CodAmount = 5000;
            input.ConsigneePhone = "0771111111";
            input.Packages = new[] { WeightTests.Pack(2, 30, 20, 15, 1.5m), WeightTests.Pack(1, 10, 10, 10, 4) };
            jobs.Update(_operations, job.Id, input, job.RowVersion);

            using (var fresh = new EvokesExpressContext(Connection(Name)))
            {
                var saved = fresh.Jobs.Single(j => j.Id == job.Id);
                Assert.AreEqual(_rider.Id, saved.CourierId);
                Assert.AreEqual(5000m, saved.CodAmount);
                Assert.AreEqual("0771111111", saved.ConsigneePhone);
                Assert.AreEqual(3, saved.Pieces);
                Assert.AreEqual(7m, saved.ChargeableKg);
                Assert.AreEqual(2, fresh.JobPackages.Count(p => p.JobId == job.Id));
                var log = fresh.AuditEntries.Single(a => a.Action == "job.edit" && a.Detail.StartsWith(job.JobNumber));
                Assert.AreEqual(job.JobNumber + ": COD 4500.00 to 5000.00, courier none to rider1, consignee phone, packages", log.Detail);
            }
        }

        [TestMethod]
        public void Editing_rules_are_enforced()
        {
            var jobs = new JobService(_db);
            var job = jobs.Create(_operations, Input(), "EX");
            Refused(() => jobs.Update(_accountant, job.Id, Input(), job.RowVersion));
            Refused(() => jobs.Update(_rider, job.Id, Input(), job.RowVersion));
            Refused(() => jobs.Update(_operations, job.Id, Input("IEX-IN"), job.RowVersion)); // another job type
            jobs.UpdateStatus(_rider, job.Id, "DELIVERED", "Kandy", "S. Fernando", null);
            Refused(() => jobs.Update(_operations, job.Id, Input(), job.RowVersion)); // closed
        }

        [TestMethod]
        public void Editing_an_outdated_copy_is_refused()
        {
            var job = new JobService(_db).Create(_operations, Input(), "EX");
            var opened = job.RowVersion;
            new JobService(_db).UpdateStatus(_rider, job.Id, "OFD", "Kandy", null, null);
            using (var other = new EvokesExpressContext(Connection(Name)))
            {
                var changed = Input();
                changed.Packages = new[] { WeightTests.Pack(1, 15, 20, 30, 1.255m) }; // the totals stay the same
                Refused(() => new JobService(other).Update(_operations, job.Id, changed, opened));
            }
            Assert.AreEqual(30m, _db.JobPackages.AsNoTracking().Single(p => p.JobId == job.Id).LengthCm);
        }

        [TestMethod]
        public void Switched_off_couriers_stay_on_their_jobs()
        {
            var users = new UserService(_db);
            var leaver = users.Create(_admin, "leaver", "Leaver", UserLevels.Courier, Password);
            var jobs = new JobService(_db);
            var input = Input();
            input.CourierId = leaver.Id;
            var job = jobs.Create(_operations, input, "EX");
            var unassigned = jobs.Create(_operations, Input(), "EX");
            users.SetActive(_admin, leaver.Id, false);
            input.Contents = "Toys";
            jobs.Update(_operations, job.Id, input, job.RowVersion);
            Refused(() => jobs.Update(_operations, unassigned.Id, input, unassigned.RowVersion));
        }

        [TestMethod]
        public void Bulk_status_updates_each_job_once_and_reports_problems()
        {
            var jobs = new JobService(_db);
            var first = jobs.Create(_operations, Input(), "EX");
            var second = jobs.Create(_operations, Input(), "EX");
            var closed = jobs.Create(_operations, Input(), "EX");
            jobs.UpdateStatus(_rider, closed.Id, "DELIVERED", "Kandy", "S. Fernando", null);
            var scanned = first.JobNumber + "-1\r\n" + first.JobNumber + "-2\n" + second.TrackingCode.ToLowerInvariant() + "\n\nNOPE\n" + closed.JobNumber;

            var results = jobs.UpdateMany(_operations, scanned, "OFD", "Kandy", null);
            Assert.AreEqual(4, results.Count);
            Assert.AreEqual(2, results.Count(r => r.Problem == null));
            Assert.AreEqual("Not found.", results.Single(r => r.Code == "NOPE").Problem);
            Assert.AreEqual("This job is closed.", results.Single(r => r.JobNumber == closed.JobNumber).Problem);
            using (var fresh = new EvokesExpressContext(Connection(Name)))
            {
                Assert.AreEqual("OFD", fresh.Jobs.Single(j => j.Id == first.Id).StatusCode);
                Assert.AreEqual("OFD", fresh.Jobs.Single(j => j.Id == second.Id).StatusCode);
                Assert.AreEqual("DELIVERED", fresh.Jobs.Single(j => j.Id == closed.Id).StatusCode);
                Assert.AreEqual(2, fresh.JobEvents.Count(e => e.JobId == first.Id));
            }
            Assert.AreEqual("Already at this status.", jobs.UpdateMany(_operations, first.JobNumber, "OFD", "Kandy", null).Single().Problem);
        }

        [TestMethod]
        public void Bulk_status_rules_are_enforced()
        {
            var jobs = new JobService(_db);
            var number = jobs.Create(_operations, Input(), "EX").JobNumber;
            Refused(() => jobs.UpdateMany(_accountant, number, "OFD", "Kandy", null));
            Refused(() => jobs.UpdateMany(_operations, " \n ", "OFD", "Kandy", null));
            Refused(() => jobs.UpdateMany(_operations, number, "OFD", "", null));
            Refused(() => jobs.UpdateMany(_operations, number, "DELIVERED", "Kandy", null));
            Refused(() => jobs.UpdateMany(_operations, string.Join("\n", Enumerable.Range(1, 301)), "OFD", "Kandy", null));
            Assert.AreEqual("Not found.", jobs.UpdateMany(_otherRider, number, "OFD", "Kandy", null).Single().Problem);
            Assert.IsNotNull(jobs.UpdateMany(_operations, number, "ARRIVED", "Kandy", null).Single().Problem); // flight status on a domestic job
        }

        [TestMethod]
        public void Job_list_filters()
        {
            var jobs = new JobService(_db);
            var input = Input();
            input.CourierId = null;
            var id = jobs.Create(_operations, input, "EX").Id;
            Func<JobFilter, bool> finds = f => jobs.Search(_operations, f).Any(j => j.Id == id);
            Assert.IsTrue(finds(new JobFilter()));
            Assert.IsTrue(finds(new JobFilter { CourierId = 0, StatusCode = "BOOKED", From = Clock.Now.Date, To = Clock.Now.Date }));
            Assert.IsFalse(finds(new JobFilter { CourierId = _rider.Id }));
            Assert.IsFalse(finds(new JobFilter { StatusCode = "OFD" }));
            Assert.IsFalse(finds(new JobFilter { From = Clock.Now.Date.AddDays(1) }));
            Assert.IsFalse(finds(new JobFilter { To = Clock.Now.Date.AddDays(-1) }));
            Assert.IsFalse(jobs.Search(_rider, new JobFilter()).Any(j => j.Id == id));
            Assert.IsTrue(finds(new JobFilter { Show = "Active" }));
            Assert.IsFalse(finds(new JobFilter { Show = "Problem" }));
            jobs.UpdateStatus(_operations, id, "ATTEMPT", "Kandy", null, null);
            Assert.IsTrue(finds(new JobFilter { Show = "Active" }) && finds(new JobFilter { Show = "Problem" }));
            jobs.UpdateStatus(_operations, id, "DELIVERED", "Kandy", "S. Fernando", null);
            Assert.IsFalse(finds(new JobFilter { Show = "Active" }) || finds(new JobFilter { Show = "Problem" }));
        }

        [TestMethod]
        public void Usernames_may_be_email_addresses()
        {
            var users = new UserService(_db);
            var admin = _db.Users.First(u => u.Role == UserLevels.Administrator);
            var user = users.Create(admin, " Office@Example.com ", "Office", UserLevels.Administrator, "Example-pass-1");
            Assert.AreEqual("office@example.com", user.Username);
            foreach (var bad in new[] { "ab", "a b@example.com", "office@", "@example.com", "a@b@example.com", "office@example", new string('a', 45) + "@a.com" })
            {
                Refused(() => users.Create(admin, bad, "Office", UserLevels.Administrator, "Example-pass-1"));
            }
        }

        [TestMethod]
        public void Only_administrators_manage_users()
        {
            var users = new UserService(_db);
            Refused(() => users.Create(_operations, "someone", "Someone", "Manager", Password));
            Refused(() => users.Create(_admin, "weakling", "Weak", "Manager", "short1"));
            Refused(() => users.CreateFirstAdministrator("second", "Second", Password));
            Refused(() => users.SetActive(_admin, _admin.Id, false));
        }

        [TestMethod]
        public void Sign_in_locks_after_five_failures()
        {
            var users = new UserService(_db);
            Assert.AreEqual("ops1", users.SignIn(" OPS1 ", Password, "10.0.0.2").Username);
            for (var i = 0; i < 5; i++) { Refused(() => users.SignIn("acc1", "wrong", "10.0.0.1")); }
            Refused(() => users.SignIn("acc1", Password, "10.0.0.3"));
        }

        private static System.Collections.Generic.Dictionary<string, string> Values(params string[] pairs)
        {
            return Enumerable.Range(0, pairs.Length / 2).ToDictionary(i => pairs[i * 2], i => pairs[i * 2 + 1]);
        }

        [TestMethod]
        public void Lists_check_what_is_saved()
        {
            var lists = new ListService(_db);
            var airlines = ListCatalog.Find("airlines");
            Refused(() => lists.Save(_operations, airlines, null, Values("Code", "ZZ", "Name", "Test")));
            Refused(() => lists.Save(_admin, airlines, null, Values("Code", "ZZZ", "Name", "Test")));
            Refused(() => lists.Save(_admin, airlines, null, Values("Code", "ZZ")));
            lists.Save(_admin, airlines, null, Values("Code", "zz", "Name", "Test", "AwbPrefix", "7"));
            Refused(() => lists.Save(_admin, airlines, null, Values("Code", "ZZ", "Name", "Again")));
            lists.Save(_admin, airlines, "ZZ", Values("Code", "YY", "Name", "Renamed", "IsActive", ""));
            var saved = new EvokesExpressContext(Connection(Name)).Airlines.Single(a => a.Code == "ZZ");
            Assert.AreEqual("Renamed", saved.Name);
            Assert.AreEqual("007", saved.AwbPrefix);
            Assert.IsFalse(saved.IsActive);
            Refused(() => lists.Save(_admin, ListCatalog.Find("statuses"), "BOOKED", Values("IsActive", "")));
            Refused(() => lists.Save(_admin, ListCatalog.Find("company"), null, Values("CompanyName", "Second")));
            Assert.IsTrue(_db.AuditEntries.Any(a => a.Action == "list.edit" && a.Detail.Contains("Renamed")));
        }

        [TestMethod]
        public void Lists_import_all_rows_or_none()
        {
            var lists = new ListService(_db);
            var towns = ListCatalog.Find("towns");
            var before = _db.Towns.Count();
            Refused(() => lists.Import(_admin, towns, "Town,District,Days to deliver\nGood Town,Kandy,2\nBad Town,Atlantis,2"));
            Assert.AreEqual(before, _db.Towns.Count());
            var result = lists.Import(_admin, towns, "Town,District,Postal code,Days to deliver\r\n\"Good Town, East\",kandy,700,2\r\nKandy,Kandy,20000,3\r\n");
            StringAssert.StartsWith(result, "1 added, 1 already");
            using (var fresh = new EvokesExpressContext(Connection(Name)))
            {
                Assert.AreEqual("00700", fresh.Towns.Single(t => t.Name == "Good Town, East").PostalCode);
                Assert.AreEqual(3, fresh.Towns.Single(t => t.Name == "Kandy").TransitDays);
            }
            var file = Csv.Write(lists.Export(_admin, towns, null));
            StringAssert.StartsWith(lists.Import(_admin, towns, file), "0 added, " + (before + 1) + " already");
        }

        [TestMethod]
        public void Inactive_and_hidden_choices_are_respected()
        {
            var lists = new ListService(_db);
            var jobs = new JobService(_db);
            lists.Save(_admin, ListCatalog.Find("services"), null, Values("Code", "TEST", "Name", "Test", "JobType", "D", "VolumetricDivisor", "5000", "RoundUpToKg", "1"));
            var job = jobs.Create(_operations, Input("TEST"), "EX");
            lists.Save(_admin, ListCatalog.Find("services"), "TEST", Values("IsActive", ""));
            Refused(() => jobs.Create(_operations, Input("TEST"), "EX"));
            jobs.Update(_operations, job.Id, Input("TEST"), job.RowVersion);
            jobs.UpdateStatus(_operations, job.Id, "DAMAGED", "Kandy", null, null);
            Assert.AreEqual(1, jobs.Track(job.TrackingCode).Events.Count);
        }

        [TestMethod]
        public void Administrators_edit_other_users()
        {
            var users = new UserService(_db);
            var user = users.Create(_admin, "edited1", "Edited", "Operations", Password);
            var stamp = user.SecurityStamp;
            var branch = _db.Branches.First().Id;
            users.Update(_admin, user.Id, "Edited Name", "Operations", branch, null, null);
            Assert.AreEqual(stamp, user.SecurityStamp);
            users.Update(_admin, user.Id, "Edited Name", "Manager", branch, null, "Another-456");
            Assert.AreNotEqual(stamp, user.SecurityStamp);
            Assert.IsTrue(user.MustChangePassword);
            Refused(() => users.Update(_operations, user.Id, "X", "Operations", null, null, null));
            Refused(() => users.Update(_admin, _admin.Id, "Admin", "Operations", null, null, null));
        }

        [TestMethod]
        public void Flight_jobs_need_airports_and_a_valid_air_waybill()
        {
            var jobs = new JobService(_db);
            var input = Input("IEX-OUT");
            input.CodAmount = 0;
            input.Origin = "Kandy";
            input.MasterAwb = "60312345675";
            input.DeclaredValue = 160;
            input.DeclaredCurrency = "USD";
            var job = jobs.Create(_operations, input, "EX");
            Assert.AreEqual("Dubai (DXB)", job.Destination);
            Assert.AreEqual("603-12345675", job.MasterAwb);
            Assert.AreEqual("UL", job.AirlineCode);
            Assert.AreEqual("Kandy", _db.Towns.Single(t => t.Id == job.OriginTownId).Name);
            input.MasterAwb = "603-12345674"; // wrong check digit
            Refused(() => jobs.Create(_operations, input, "EX"));
            input.MasterAwb = "603-12345675";
            input.AirlineCode = "EK";
            Refused(() => jobs.Create(_operations, input, "EX"));
            input.AirlineCode = null;
            input.DestinationAirport = "XXX";
            Refused(() => jobs.Create(_operations, input, "EX"));
            input.DestinationAirport = "CMB";
            Refused(() => jobs.Create(_operations, input, "EX"));
        }

        [TestMethod]
        public void Domestic_jobs_drop_flight_details_and_accept_unlisted_towns()
        {
            var jobs = new JobService(_db);
            var input = Input();
            input.MasterAwb = "603-12345675";
            input.Destination = "A Small Village";
            var job = jobs.Create(_operations, input, "EX");
            Assert.IsNull(job.MasterAwb);
            Assert.IsNull(job.DestinationTownId);
            Assert.AreEqual("A Small Village", job.Destination);
            input.JobDate = Clock.Now.Date.AddDays(-90);
            Refused(() => jobs.Create(_operations, input, "EX"));
        }

        [TestMethod]
        public void A_master_air_waybill_moves_every_open_job_on_it()
        {
            var jobs = new JobService(_db);
            var input = Input("ICG-IN");
            input.MasterAwb = "176-00000022";
            var first = jobs.Create(_operations, input, "EX");
            var second = jobs.Create(_operations, input, "EX");
            input.AgentReference = "gpx1";
            var third = jobs.Create(_operations, input, "EX");
            jobs.UpdateStatus(_operations, second.Id, "CANCELLED", "Colombo", null, null);
            var results = jobs.UpdateMany(_operations, "17600000022", "ARRIVED", "Colombo", null);
            CollectionAssert.AreEquivalent(new[] { first.JobNumber, third.JobNumber }, results.Where(x => x.Problem == null).Select(x => x.JobNumber).ToList());
            Assert.AreEqual(third.JobNumber, jobs.UpdateMany(_operations, "GPX1", "IMP-CUS", "Colombo", null).Single().JobNumber);
        }

        [TestMethod]
        public void Status_updates_can_be_backdated_but_not_to_the_future()
        {
            var jobs = new JobService(_db);
            var job = jobs.Create(_operations, Input(), "EX");
            Refused(() => jobs.UpdateStatus(_operations, job.Id, "PICKED", "Kandy", null, null, Clock.Now.AddHours(2)));
            Refused(() => jobs.UpdateStatus(_operations, job.Id, "PICKED", "Kandy", null, null, Clock.Now.AddDays(-3)));
            var when = job.JobDate;
            jobs.UpdateStatus(_operations, job.Id, "PICKED", "Kandy", null, null, when);
            Assert.IsTrue(_db.JobEvents.Any(e => e.JobId == job.Id && e.StatusCode == "PICKED" && e.HappenedAt == when));
        }

        private static RateLineInput Price(string zone, decimal upTo, decimal price, decimal extra = 0) { return new RateLineInput { Zone = zone, UpToKg = upTo, Price = price, ExtraPerKg = extra }; }

        [TestMethod]
        public void Rate_cards_price_a_job_and_special_cards_win()
        {
            var prices = new PriceService(_db);
            var zone = _db.Towns.Where(t => t.Name == "Kandy").Select(t => t.District.Zone).Single();
            var card = prices.SaveCard(_accountant, 0, "Domestic test", "DOM-STD", "LKR", 10, true, true, new[] { Price(zone, 1, 300), Price(zone, 5, 500, 40), new RateLineInput() }, null);
            var special = prices.SaveCard(_accountant, 0, "Domestic special", "DOM-STD", "LKR", 0, false, true, new[] { Price(zone, 100, 111) }, null);
            var kandy = _db.Towns.Single(t => t.Name == "Kandy").Id;
            var quote = prices.Quote(_admin, null, "DOM-STD", null, kandy, 7);
            Assert.AreEqual(580m, quote.Freight); // 500 + 2 kg at 40
            Assert.AreEqual(58m, quote.Fuel);
            prices.SetCustomer(_accountant, special.Id, _customerId, true);
            Assert.AreEqual(111m, prices.Quote(_admin, _customerId, "DOM-STD", null, kandy, 7).Total);
            prices.SetCustomer(_accountant, special.Id, _customerId, false);

            var job = new JobService(_db).Create(_operations, Input(), "EX");
            var charges = new ChargeService(_db);
            charges.AddFreight(_accountant, job.Id);
            charges.AddFreight(_accountant, job.Id); // replaces, does not double
            var saved = charges.For(_accountant, job.Id);
            Assert.AreEqual(2, saved.Count);
            Assert.AreEqual(prices.Quote(_admin, null, "DOM-STD", null, kandy, job.ChargeableKg).Total, saved.Sum(c => c.Amount));

            // A new default replaces the old one, and an old copy of a card is refused.
            prices.SaveCard(_accountant, 0, "Domestic newer", "DOM-STD", "LKR", 0, true, true, new[] { Price(zone, 1, 1) }, null);
            using (var fresh = new EvokesExpressContext(Connection(Name)))
            {
                Assert.AreEqual("Domestic newer", fresh.RateCards.Single(c => c.ServiceCode == "DOM-STD" && c.IsDefault).Name);
                Refused(() => new PriceService(fresh).SaveCard(_accountant, card.Id, "Old copy", "DOM-STD", "LKR", 0, false, true, new RateLineInput[0], new byte[8]));
            }
        }

        [TestMethod]
        public void Rate_card_rules_are_enforced()
        {
            var prices = new PriceService(_db);
            Refused(() => prices.SaveCard(_operations, 0, "X", "DOM-EXP", "LKR", 0, false, true, new RateLineInput[0], null));
            Refused(() => prices.SaveCard(_admin, 0, "X", "DOM-EXP", "LKR", 0, false, true, new[] { Price("L1", 1, 5), Price("l1", 1, 6) }, null));
            Refused(() => prices.SaveCard(_admin, 0, "X", "DOM-EXP", "LKR", 0, true, false, new RateLineInput[0], null));
            Refused(() => prices.Quote(_rider, null, "DOM-STD", null, 1, 1));
            Refused(() => prices.Quote(_admin, null, "DOM-STD", null, null, 1)); // town not in the list
            Refused(() => prices.Quote(_admin, null, "IEX-OUT", "AE", null, 1)); // no zone yet
            Assert.IsNull(PriceService.Freight(new[] { new RateCardLine { UpToKg = 5, Price = 10 } }, 6));
        }

        [TestMethod]
        public void Charges_need_a_rate_and_the_right_to_add_them()
        {
            var job = new JobService(_db).Create(_operations, Input(), "EX");
            var charges = new ChargeService(_db);
            Refused(() => charges.For(_rider, job.Id));
            Refused(() => charges.Add(_accountant, job.Id, new ChargeInput { ChargeCode = "PACK", Quantity = 1, UnitPrice = 5, Currency = "EUR" }));
            Refused(() => charges.Add(_accountant, job.Id, new ChargeInput { ChargeCode = "PACK", Quantity = 1, UnitPrice = 5, Currency = "EUR", ExchangeRate = 0 }));
            Refused(() => charges.Add(_accountant, job.Id, new ChargeInput { ChargeCode = "PACK", Quantity = 0, UnitPrice = 5, Currency = "LKR" }));
            Refused(() => charges.Add(_accountant, job.Id, new ChargeInput { ChargeCode = "NONE", Quantity = 1, UnitPrice = 5, Currency = "LKR" }));
            charges.Add(_accountant, job.Id, new ChargeInput { ChargeCode = "PACK", Quantity = 2.5m, UnitPrice = 5, Currency = "EUR", ExchangeRate = 350.123456m });
            var charge = charges.For(_admin, job.Id).Single();
            Assert.AreEqual(12.5m, charge.Amount);
            Assert.AreEqual(350.123456m, charge.ExchangeRate);
            Assert.AreEqual("Standard", charge.VatTreatment);
            charges.Remove(_accountant, job.Id, charge.Id);
            Assert.AreEqual(0, charges.For(_admin, job.Id).Count);
        }

        [TestMethod]
        public void Agents_and_suppliers_are_numbered_and_bank_details_are_guarded()
        {
            var lists = new ListService(_db);
            var suppliers = ListCatalog.Find("suppliers");
            var bank = new System.Collections.Generic.Dictionary<string, string> { { "Name", "Fuel shop" }, { "BankDetails", "Bank 1" } };
            Refused(() => lists.Save(_operations, suppliers, null, bank));
            lists.Save(_accountant, suppliers, null, bank);
            var saved = _db.Customers.AsNoTracking().Single(c => c.Name == "Fuel shop");
            StringAssert.StartsWith(saved.Code, "S");
            Assert.IsTrue(saved.IsSupplier && !saved.IsCustomer && saved.IsActive);
            Assert.IsTrue(_db.AuditEntries.Any(a => a.Detail.Contains("Fuel shop")));
            Assert.IsNull(lists.Find(_admin, ListCatalog.Find("agents"), saved.Id.ToString()));
            Refused(() => lists.Save(_accountant, suppliers, saved.Id.ToString(), new System.Collections.Generic.Dictionary<string, string> { { "Name", "Stale" } }, new byte[8]));
            // A supplier cannot be billed for a job.
            var input = Input();
            input.CustomerId = saved.Id;
            Refused(() => new JobService(_db).Create(_operations, input, "EX"));
        }

        private static JournalLineInput Line(string account, decimal debit, decimal credit) { return new JournalLineInput { AccountCode = account, Debit = debit == 0 ? (decimal?)null : debit, Credit = credit == 0 ? (decimal?)null : credit }; }

        [TestMethod]
        public void Journals_balance_and_are_corrected_by_a_reversal()
        {
            var ledger = new LedgerService(_db);
            var today = Clock.Now.Date;
            var before = ledger.Read(_admin, "1510", today, today).Lines.Count;
            var journal = ledger.PostManual(_accountant, today, "New printer", "INV 7", new[] { Line("1510", 100.25m, 0), Line("1110", 0, 100.25m), new JournalLineInput() });
            StringAssert.StartsWith(journal.Number, "JV" + today.ToString("yy") + "-");
            Refused(() => ledger.ReverseManual(_accountant, journal.Id, "x"));
            var reversal = ledger.ReverseManual(_accountant, journal.Id, "Bought twice");
            Refused(() => ledger.ReverseManual(_accountant, journal.Id, "Bought twice"));
            Refused(() => ledger.ReverseManual(_accountant, reversal.Id, "Bought twice"));
            var page = ledger.Read(_admin, "1510", today, today);
            Assert.AreEqual(before + 2, page.Lines.Count);
            Assert.AreEqual(0m, page.Opening + page.Lines.Sum(l => l.Debit - l.Credit));
        }

        [TestMethod]
        public void Journal_rules_are_enforced()
        {
            var ledger = new LedgerService(_db);
            var today = Clock.Now.Date;
            var good = new[] { Line("6030", 10, 0), Line("1010", 0, 10) };
            Refused(() => ledger.PostManual(_operations, today, "Rent", null, good));
            Refused(() => ledger.PostManual(_accountant, today, "", null, good));
            Refused(() => ledger.PostManual(_accountant, today.AddDays(1), "Rent", null, good));
            Refused(() => ledger.PostManual(_accountant, today, "Rent", null, new[] { Line("6030", 10, 0), Line("1010", 0, 9.99m) }));
            Refused(() => ledger.PostManual(_accountant, today, "Rent", null, new[] { Line("6030", 10, 10), Line("1010", 0, 10) }));
            Refused(() => ledger.PostManual(_accountant, today, "Rent", null, new[] { Line("6030", 10.001m, 0), Line("1010", 0, 10.001m) }));
            Refused(() => ledger.PostManual(_accountant, today, "Rent", null, new[] { Line("1200", 10, 0), Line("1010", 0, 10) })); // customers owe through invoices only
            Refused(() => ledger.PostManual(_accountant, today, "Rent", null, new[] { new JournalLineInput { AccountCode = "6030", Debit = 10, JobNumber = "NOPE" }, Line("1010", 0, 10) }));
            _db.Database.ExecuteSqlCommand("UPDATE CompanySettings SET BooksLockedTo = {0}", new DateTime(2026, 1, 31));
            Refused(() => ledger.PostManual(_accountant, new DateTime(2026, 1, 31), "Rent", null, good));
            ledger.PostManual(_accountant, new DateTime(2026, 2, 1), "Rent", null, good);
            Assert.AreEqual(10m, ledger.Read(_admin, "6030", new DateTime(2026, 3, 1), new DateTime(2026, 3, 31)).Opening);
            Assert.AreEqual(0m, ledger.Read(_admin, "6030", new DateTime(2026, 4, 1), new DateTime(2026, 4, 30)).Opening); // a new financial year
        }

        [TestMethod]
        public void The_database_refuses_changes_to_posted_journals()
        {
            var journal = new LedgerService(_db).PostManual(_accountant, Clock.Now, "Cash to bank", null, new[] { Line("1110", 5, 0), Line("1010", 0, 5) });
            Assert.ThrowsException<SqlException>(() => _db.Database.ExecuteSqlCommand("UPDATE JournalLines SET Debit = Debit + 1 WHERE Debit > 0 AND JournalId = {0}", journal.Id));
            Assert.ThrowsException<SqlException>(() => _db.Database.ExecuteSqlCommand("DELETE FROM JournalLines WHERE JournalId = {0}", journal.Id));
            Refused(() => new ListService(_db).Save(_accountant, ListCatalog.Find("accounts"), "1200", new System.Collections.Generic.Dictionary<string, string> { { "Name", "Trade receivables" }, { "GroupName", "Receivables" }, { "IsActive", "false" } }));
        }

        private Customer NewCustomer(string name, decimal limit = 0)
        {
            var customer = _db.Customers.Add(new Customer { Name = name, Code = "T" + Guid.NewGuid().ToString("N").Substring(0, 8), CountryCode = "LK", BillingCurrency = "LKR", BillingModel = "Credit", CreditLimit = limit, CreditDays = 30, IsCustomer = true, IsActive = true, CreatedAt = Clock.Now });
            _db.SaveChanges();
            return customer;
        }

        private Job JobFor(Customer customer, params ChargeInput[] charges)
        {
            var input = Input();
            input.CustomerId = customer.Id;
            var job = new JobService(_db).Create(_operations, input, "EX");
            foreach (var c in charges) { new ChargeService(_db).Add(_accountant, job.Id, c); }
            return job;
        }

        private static ChargeInput Charge(string code, decimal price, string currency = "LKR", decimal? rate = null) { return new ChargeInput { ChargeCode = code, Quantity = 1, UnitPrice = price, Currency = currency, ExchangeRate = rate }; }

        private int[] Unbilled(Customer customer) { return _db.JobCharges.Where(c => c.BillToId == customer.Id && c.InvoiceId == null).Select(c => c.Id).ToArray(); }

        /// <summary>What the ledger says a customer owes. It must always match the open documents.</summary>
        private decimal Owes(Customer customer, string account = "1200")
        {
            return _db.JournalLines.Where(l => l.AccountCode == account && l.CustomerId == customer.Id).Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0;
        }

        private void RegisterForTax() { _db.Database.ExecuteSqlCommand("UPDATE CompanySettings SET VatTin = '123456789', SsclNumber = 'S1', VatRate = 18, SsclRate = 2.5"); }

        [TestMethod]
        public void Invoices_split_tax_and_plain_charges_and_can_be_voided()
        {
            RegisterForTax();
            var customer = NewCustomer("Billing one");
            JobFor(customer, Charge("HANDLE", 1000), Charge("FRT-OUT", 500), Charge("DUTY", 300));
            var billing = new BillingService(_db);
            Refused(() => billing.BillCharges(_operations, new InvoiceInput { PartyId = customer.Id }, Unbilled(customer)));
            var made = billing.BillCharges(_accountant, new InvoiceInput { PartyId = customer.Id }, Unbilled(customer));
            Assert.AreEqual(2, made.Count);
            var tax = made[0];
            Assert.IsTrue(tax.IsTaxInvoice);
            StringAssert.Matches(tax.Number, new System.Text.RegularExpressions.Regex("^[0-9]{2}[A-Z]{3}_[A-Z0-9]+_[0-9]{5}$"));
            Assert.AreEqual(1500m, tax.Net);
            Assert.AreEqual(25m, tax.Sscl);
            Assert.AreEqual(184.5m, tax.Vat); // 18% of 1,025
            Assert.IsFalse(made[1].IsTaxInvoice);
            Assert.AreEqual(300m, made[1].Total);
            Assert.AreEqual(tax.Total + 300, Owes(customer));
            Assert.AreEqual(Clock.Now.Date.AddDays(30), tax.DueOn);
            Refused(() => billing.BillCharges(_accountant, new InvoiceInput { PartyId = customer.Id }, _db.JobCharges.Where(c => c.InvoiceId == tax.Id).Select(c => c.Id).ToArray())); // already billed
            Refused(() => billing.Void(_accountant, tax.Id, "x"));
            billing.Void(_accountant, tax.Id, "Wrong customer");
            Assert.AreEqual(300m, Owes(customer));
            Assert.AreEqual(2, Unbilled(customer).Length);
            var again = billing.BillCharges(_accountant, new InvoiceInput { PartyId = customer.Id }, Unbilled(customer)).Single();
            Assert.AreEqual(int.Parse(tax.Number.Split('_')[2]) + 1, int.Parse(again.Number.Split('_')[2]));
        }

        [TestMethod]
        public void Receipts_and_credit_notes_settle_an_invoice()
        {
            RegisterForTax();
            var customer = NewCustomer("Billing two");
            JobFor(customer, Charge("HANDLE", 1000));
            var billing = new BillingService(_db);
            var payments = new PaymentService(_db);
            var invoice = billing.BillCharges(_accountant, new InvoiceInput { PartyId = customer.Id }, Unbilled(customer)).Single(); // 1,209.50
            var line = invoice.Lines.Single();
            Refused(() => billing.Credit(_accountant, invoice.Id, Clock.Now, "Agreed discount", Amounts(line.Id, 1000.01m)));
            var note = billing.Credit(_accountant, invoice.Id, Clock.Now, "Agreed discount", Amounts(line.Id, 100));
            Assert.AreEqual(120.95m, note.Total);
            var input = new PaymentInput { PartyId = customer.Id, Currency = "LKR", Amount = 1000, TaxWithheld = 50, AccountCode = "1110", Method = "Cheque" };
            Refused(() => payments.Add(_accountant, true, input, Amounts(invoice.Id, 1050.01m))); // more than the money
            var receipt = payments.Add(_accountant, true, input, Amounts(invoice.Id, 1050));
            Assert.AreEqual(38.55m, Owes(customer));
            Refused(() => billing.Credit(_accountant, invoice.Id, Clock.Now, "Agreed discount", Amounts(line.Id, 100))); // more than is unpaid
            Refused(() => billing.Void(_accountant, invoice.Id, "Wrong customer"));
            payments.Void(_accountant, receipt.Id, "Cheque returned");
            Assert.AreEqual(1088.55m, Owes(customer));
            billing.VoidCredit(_accountant, note.Id, "Not agreed after all");
            // Crediting in two parts must leave no cents behind.
            billing.Credit(_accountant, invoice.Id, Clock.Now, "Agreed discount", Amounts(line.Id, 333.33m));
            billing.Credit(_accountant, invoice.Id, Clock.Now, "Agreed discount", Amounts(line.Id, 666.67m));
            Assert.AreEqual(0m, Owes(customer));
            Assert.AreEqual("Paid", BillingService.State(_db.Invoices.AsNoTracking().Single(i => i.Id == invoice.Id)));
        }

        private static System.Collections.Generic.Dictionary<int, decimal> Amounts(int id, decimal amount) { return new System.Collections.Generic.Dictionary<int, decimal> { { id, amount } }; }

        [TestMethod]
        public void Exchange_differences_leave_nothing_owed()
        {
            RegisterForTax();
            var customer = NewCustomer("Billing three");
            JobFor(customer, Charge("FRT-OUT", 100.01m, "USD", 300.123456m));
            var billing = new BillingService(_db);
            var payments = new PaymentService(_db);
            var invoice = billing.BillCharges(_accountant, new InvoiceInput { PartyId = customer.Id, Currency = "USD", ExchangeRate = 300.123456m }, Unbilled(customer)).Single();
            Assert.AreEqual(100.01m, invoice.Total);
            Assert.AreEqual(30015.35m, invoice.TotalLkr);
            var input = new PaymentInput { PartyId = customer.Id, Currency = "USD", ExchangeRate = 310, Amount = 150, AccountCode = "1120", Method = "Bank transfer" };
            var receipt = payments.Add(_accountant, true, input, Amounts(invoice.Id, 40));
            payments.Match(_accountant, receipt.Id, Amounts(invoice.Id, 60.01m));
            Assert.AreEqual(-(49.99m * 310), Owes(customer)); // only the part on account is left
            Refused(() => payments.Match(_accountant, receipt.Id, Amounts(invoice.Id, 1)));
            payments.Void(_accountant, receipt.Id, "Entered twice");
            Assert.AreEqual(30015.35m, Owes(customer));
        }

        [TestMethod]
        public void Credit_limit_stops_new_credit_jobs()
        {
            var customer = NewCustomer("Billing four", 1000);
            JobFor(customer, Charge("OTHER", 1000));
            Refused(() => JobFor(customer));
            var cash = Input();
            cash.CustomerId = customer.Id;
            cash.PaymentType = "Cash";
            new JobService(_db).Create(_operations, cash, "EX");
        }

        [TestMethod]
        public void Cod_is_owed_to_the_customer_until_it_is_paid_over()
        {
            var customer = NewCustomer("Billing five");
            var job = JobFor(customer);
            var cod = new CodService(_db);
            Refused(() => cod.Collect(_accountant, new[] { job.Id }, Clock.Now)); // not delivered
            new JobService(_db).UpdateStatus(_operations, job.Id, "DELIVERED", "Kandy", "S. Fernando", null);
            Refused(() => cod.Collect(_operations, new[] { job.Id }, Clock.Now));
            cod.Collect(_accountant, new[] { job.Id }, Clock.Now);
            Assert.AreEqual(-4500m, Owes(customer, "2020"));
            Refused(() => cod.Collect(_accountant, new[] { job.Id }, Clock.Now));
            var cash = cod.ToRemit().Single(c => c.PartyId == customer.Id).Id;
            var paid = cod.Remit(_accountant, customer.Id, new[] { cash }, Clock.Now, "1110", null);
            Assert.AreEqual(0m, Owes(customer, "2020"));
            Refused(() => cod.UndoCollect(_accountant, cash, "Entered twice"));
            cod.VoidRemittance(_accountant, paid.Id, "Bank returned it");
            cod.UndoCollect(_accountant, cash, "Entered twice");
            Assert.AreEqual(0m, Owes(customer, "2020"));
            Assert.IsTrue(cod.ToCollect().Any(j => j.Id == job.Id));
        }

        private static CostLineInput[] Costs(string cost, decimal price, decimal vat = 0, string job = null) { return new[] { new CostLineInput(), new CostLineInput { Cost = cost, UnitPrice = price, Vat = vat, JobNumber = job } }; }

        private Customer NewSupplier(string name)
        {
            var supplier = NewCustomer(name);
            supplier.IsCustomer = false;
            supplier.IsSupplier = true;
            _db.SaveChanges();
            return supplier;
        }

        /// <summary>What the ledger says an account holds.</summary>
        private decimal Balance(string account, Func<JournalLine, bool> which) { return _db.JournalLines.AsNoTracking().Where(l => l.AccountCode == account).ToList().Where(which).Sum(l => l.Debit - l.Credit); }

        [TestMethod]
        public void Cash_advances_are_approved_by_someone_else_and_settled()
        {
            var ious = new IouService(_db);
            var job = JobFor(NewCustomer("Costs one"));
            var input = new IouInput { HolderId = _operations.Id, Amount = 10000, Purpose = "Airport handling", JobNumber = job.JobNumber, SettleBy = Clock.Now.Date.AddDays(2) };
            Refused(() => ious.Request(_rider, input));
            var iou = ious.Request(_operations, input);
            Refused(() => ious.Decide(_operations, iou.Id, true, null)); // has no approval
            Refused(() => ious.Decide(_accountant, iou.Id, true, null));
            Refused(() => ious.Issue(_accountant, iou.Id, Clock.Now, "1020")); // not approved yet
            Refused(() => ious.Decide(_manager, iou.Id, false, "no")); // a rejection needs a reason
            ious.Decide(_manager, iou.Id, true, null);
            Refused(() => ious.Decide(_manager, iou.Id, true, null)); // only once
            ious.Issue(_accountant, iou.Id, Clock.Now, "1020");
            Func<decimal> held = () => Balance(Accounts.StaffAdvances, l => l.UserId == _operations.Id);
            Assert.AreEqual(10000m, held());
            Refused(() => ious.Cancel(_operations, iou.Id));
            Refused(() => ious.Settle(_accountant, iou.Id, Clock.Now, Costs("C:HANDLE", 4000, 0, job.JobNumber), 7000, "1020")); // more than the balance
            var first = ious.Settle(_accountant, iou.Id, Clock.Now, Costs("C:HANDLE", 4000, 0, job.JobNumber), 1000, "1020");
            Assert.AreEqual(5000m, held());
            ious.VoidSettlement(_accountant, first.Id, "Wrong job number");
            Assert.AreEqual(10000m, held());
            ious.Settle(_accountant, iou.Id, Clock.Now, Costs("C:HANDLE", 12500, 0, job.JobNumber), 0, "1020"); // 2,500 is paid back
            Assert.AreEqual(0m, held());
            Assert.AreEqual("Settled", _db.Ious.AsNoTracking().Single(i => i.Id == iou.Id).Status);
            Assert.AreEqual(12500m, new CostingService(_db).Rows(_accountant, _db.Jobs.Where(j => j.Id == job.Id)).Single().Cost);
            Refused(() => ious.Settle(_accountant, iou.Id, Clock.Now, Costs("C:HANDLE", 1), 0, "1020"));
        }

        [TestMethod]
        public void Nobody_approves_their_own_request_or_above_their_limit()
        {
            var ious = new IouService(_db);
            var requests = new RequestService(_db);
            var input = new IouInput { HolderId = _admin.Id, Amount = 100, Purpose = "Van fuel", SettleBy = Clock.Now.Date };
            var forAdmin = ious.Request(_operations, input);
            Refused(() => ious.Decide(_admin, forAdmin.Id, true, null)); // the administrator would receive the cash
            input.HolderId = _operations.Id;
            var byAdmin = ious.Request(_admin, input);
            Refused(() => ious.Decide(_admin, byAdmin.Id, true, null));
            Refused(() => ious.Decide(_admin, byAdmin.Id, false, "Changed my mind"));
            ious.Cancel(_admin, byAdmin.Id);

            var big = requests.Add(_operations, new RequestInput { PayTo = "Landlord", Purpose = "Rent", Currency = "LKR" }, Costs("A:6030", 100000.01m));
            Refused(() => requests.Decide(_manager, big.Id, true, null)); // the limit is 100,000
            requests.Decide(_admin, big.Id, true, null);
            var own = requests.Add(_admin, new RequestInput { PayTo = "Landlord", Purpose = "Rent", Currency = "LKR" }, Costs("A:6030", 1));
            Refused(() => requests.Decide(_admin, own.Id, true, null));
            Assert.IsFalse(requests.For(_operations).Any(r => r.Id == own.Id)); // people without the permission see only their own
        }

        [TestMethod]
        public void Requests_are_paid_or_become_bills()
        {
            RegisterForTax();
            var requests = new RequestService(_db);
            var bills = new BillService(_db);
            var supplier = NewSupplier("Costs two");
            var input = new RequestInput { PartyId = supplier.Id, Purpose = "Label rolls", Currency = "LKR" };
            Refused(() => requests.Add(_operations, new RequestInput { PartyId = supplier.Id, PayTo = "Someone", Purpose = "Label rolls", Currency = "LKR" }, Costs("C:PACK", 100)));
            Refused(() => requests.Add(_operations, input, Costs("A:1200", 100))); // only documents change receivables
            Refused(() => requests.Add(_operations, input, Costs("C:PACK", 100, 0, "NO-SUCH-JOB")));
            var request = requests.Add(_operations, input, Costs("C:PACK", 1000, 180));
            Assert.AreEqual(1180m, request.TotalLkr);
            Refused(() => requests.Pay(_accountant, request.Id, Clock.Now, "1110", null));
            requests.Decide(_manager, request.Id, true, null);
            requests.Pay(_accountant, request.Id, Clock.Now, "1110", "CHQ 1");
            Assert.AreEqual(180m, Balance(Accounts.InputVat, l => l.CustomerId == supplier.Id));
            Refused(() => bills.FromRequest(_accountant, request.Id, "A1", null, null)); // already paid
            requests.UndoPay(_accountant, request.Id, "Cheque was cancelled");
            Assert.AreEqual(0m, Balance("1110", l => l.CustomerId == supplier.Id));
            var bill = bills.FromRequest(_accountant, request.Id, "A1", null, null);
            Assert.AreEqual(-1180m, Balance(Accounts.Payables, l => l.CustomerId == supplier.Id));
            Refused(() => requests.Pay(_accountant, request.Id, Clock.Now, "1110", null));
            bills.Void(_accountant, bill.Id, "Entered too early");
            Assert.AreEqual("Approved", _db.PaymentRequests.AsNoTracking().Single(r => r.Id == request.Id).Status);
            bills.FromRequest(_accountant, request.Id, "A1", null, null); // a void bill does not block its number
        }

        [TestMethod]
        public void Bills_are_paid_and_cost_their_jobs()
        {
            RegisterForTax();
            var bills = new BillService(_db);
            var payments = new PaymentService(_db);
            var supplier = NewSupplier("Costs three");
            var job = JobFor(NewCustomer("Costs four"), Charge("HANDLE", 5000));
            var input = new BillInput { PartyId = supplier.Id, SupplierNumber = "INV-9", Currency = "USD", ExchangeRate = 300.123456m };
            Refused(() => bills.Add(_operations, input, Costs("C:FRT-OUT", 10)));
            var bill = bills.Add(_accountant, input, Costs("C:FRT-OUT", 10.01m, 0, job.JobNumber));
            Refused(() => bills.Add(_accountant, input, Costs("C:FRT-OUT", 10.01m))); // same number again
            Assert.AreEqual(Clock.Now.Date.AddDays(30), bill.DueOn);
            var money = new PaymentInput { PartyId = supplier.Id, Currency = "USD", ExchangeRate = 310, Amount = 9, TaxWithheld = 1.01m, AccountCode = "1120", Method = "Bank transfer" };
            Refused(() => payments.Add(_manager, false, money, Amounts(bill.Id, 10.01m)));
            var payment = payments.Add(_accountant, false, money, Amounts(bill.Id, 10.01m));
            Assert.AreEqual(0m, Balance(Accounts.Payables, l => l.CustomerId == supplier.Id));
            Assert.AreEqual(-2790m, Balance("1120", l => l.CustomerId == supplier.Id));
            Assert.AreEqual(-313.10m, Balance(Accounts.TaxWithheldByUs, l => l.CustomerId == supplier.Id));
            Assert.AreEqual(98.86m, Balance(Accounts.ExchangeGain, l => l.CustomerId == supplier.Id)); // a loss: 3,103.10 paid for 3,004.24
            Refused(() => bills.Void(_accountant, bill.Id, "Wrong supplier"));
            payments.Void(_accountant, payment.Id, "Entered twice");
            Assert.AreEqual(-3004.24m, Balance(Accounts.Payables, l => l.CustomerId == supplier.Id));

            var costing = new CostingService(_db);
            costing.AddEstimate(_operations, job.Id, new EstimateInput { Cost = "C:FRT-OUT", Amount = 2500, Currency = "LKR" });
            Refused(() => costing.AddEstimate(_rider, job.Id, new EstimateInput { Cost = "C:FRT-OUT", Amount = 2500, Currency = "LKR" }));
            var row = costing.Rows(_operations, _db.Jobs.Where(j => j.Id == job.Id)).Single();
            Assert.AreEqual(5000m, row.ExpectedIncome);
            Assert.AreEqual(0m, row.Income); // nothing is billed yet
            Assert.AreEqual(2500m, row.ExpectedCost);
            Assert.AreEqual(3004.24m, row.Cost);
        }

        [TestMethod]
        public void User_levels_decide_what_people_may_do()
        {
            var levels = new LevelService(_db);
            var input = new LevelInput { Name = "Cashier", ApprovalLimit = 0, Permissions = new System.Collections.Generic.List<Permission> { Permission.PayRequests, Permission.ManageUsers } };
            Refused(() => levels.Save(_manager, true, input));
            levels.Save(_admin, true, input);
            Refused(() => levels.Save(_admin, true, input));
            Refused(() => levels.Save(_admin, false, new LevelInput { Name = "Administrator" }));
            var cashier = new UserService(_db).Create(_admin, "cashier1", "Cashier", "Cashier", Password);
            Assert.IsTrue(UserLevels.Can(cashier, Permission.PayRequests));
            Assert.IsTrue(UserLevels.Can(cashier, Permission.SeeAllRequests)); // comes with paying them
            Assert.IsFalse(UserLevels.Can(cashier, Permission.ManageUsers)); // only for administrators
            Assert.IsFalse(UserLevels.Can(cashier, Permission.SeePrices));
            Refused(() => new UserService(_db).Create(_admin, "ghost1", "Ghost", "No such level", Password));
            Assert.IsFalse(UserLevels.Can(new User { IsActive = true, Role = "Manager" }, Permission.SeeJobs)); // a level that is not loaded gives nothing
        }

        private static decimal Cell(Report report, string first, int column) { return report.Rows.Where(r => Equals(r.Cells[0], first)).Sum(r => (decimal?)r.Cells[column] ?? 0); }

        [TestMethod]
        public void Reports_agree_with_the_ledger()
        {
            RegisterForTax();
            var customer = NewCustomer("Report customer");
            var supplier = NewSupplier("Report supplier");
            var job = JobFor(customer, Charge("HANDLE", 1000), Charge("FRT-OUT", 500), Charge("DUTY", 300));
            var billing = new BillingService(_db);
            var reports = new ReportService(_db);
            var today = Clock.Now.Date;
            Func<string, Report> read = key => reports.Read(_accountant, key, today, today);
            var before = read("vat-and-sscl");
            var profitBefore = Cell(read("profit-and-loss"), "Net profit before income tax", 1);

            var made = billing.BillCharges(_accountant, new InvoiceInput { PartyId = customer.Id }, Unbilled(customer)); // tax 1,709.50 and plain 300
            var receipt = new PaymentService(_db).Add(_accountant, true, new PaymentInput { PartyId = customer.Id, Currency = "LKR", Amount = 2000, AccountCode = "1110", Method = "Cheque" }, Amounts(made[0].Id, 1000));
            billing.Credit(_accountant, made[0].Id, today, "Agreed discount", Amounts(made[0].Lines.First(l => l.ChargeCode == "HANDLE").Id, 100)); // VAT 18.45, SSCL 2.50
            new BillService(_db).Add(_accountant, new BillInput { PartyId = supplier.Id, SupplierNumber = "R1", Currency = "LKR" }, Costs("C:HANDLE", 400, 72, job.JobNumber));

            var receivables = read("receivables");
            Assert.IsNull(receivables.Warning);
            Assert.AreEqual(1009.50m - 1000 - 120.95m + 1000, Cell(receivables, "Report customer", 1)); // 588.55 of the tax invoice and 300 of the plain one
            Assert.AreEqual(-1000m, Cell(receivables, "Report customer", 6));
            Assert.AreEqual(Owes(customer), Cell(receivables, "Report customer", 7));
            var payables = read("payables");
            Assert.IsNull(payables.Warning);
            Assert.AreEqual(472m, Cell(payables, "Report supplier", 7));
            Assert.IsNull(read("open-ious").Warning);
            Assert.IsNull(read("cod").Warning);
            foreach (var key in new[] { "trial-balance", "balance-sheet" }) { Assert.IsNull(read(key).Warning, key); }
            // Income 1,500 less the credit of 100, less the cost of 400. Duty is neither.
            Assert.AreEqual(1000m, Cell(read("profit-and-loss"), "Net profit before income tax", 1) - profitBefore);
            Assert.AreEqual(1400m, Cell(read("sales"), "Report customer", 3));

            var tax = read("vat-and-sscl");
            Assert.AreEqual(184.50m - 18.45m, Cell(tax, "Total output", 7) - Cell(before, "Total output", 7));
            Assert.AreEqual(22.50m, Cell(tax, "Total output", 6) - Cell(before, "Total output", 6));
            Assert.AreEqual(500m, Cell(tax, "Total output", 5) - Cell(before, "Total output", 5));
            Assert.AreEqual(1422.50m, Cell(tax, "Total output", 4) - Cell(before, "Total output", 4));
            Assert.AreEqual(72m, Cell(tax, "Total input", 7) - Cell(before, "Total input", 7));
            Assert.AreEqual(400m, Cell(tax, "Total input", 4) - Cell(before, "Total input", 4));

            Refused(() => reports.Read(_operations, "balance-sheet", null, null));
            Refused(() => reports.Read(_rider, "shipments", null, null));
            Assert.AreEqual(1, reports.Read(_operations, "shipments", null, null).Rows.Count(r => r.Style == "total"));
        }

        [TestMethod]
        public void Profit_of_earlier_years_moves_to_equity()
        {
            var ledger = new LedgerService(_db);
            var reports = new ReportService(_db);
            var year = LedgerService.YearStart(Clock.Now.Date, _db.Settings.YearStartMonth);
            Func<string, decimal> rent = first => Cell(reports.Read(_accountant, "profit-and-loss", year.AddDays(-1), year.AddDays(-1)), first, 1);
            decimal before = Cell(reports.Read(_accountant, "balance-sheet", null, null), "Profit of earlier years", 1), rentBefore = rent("6030 Rent");
            ledger.PostManual(_accountant, year.AddDays(-1), "Rent of last year", null, new[] { new JournalLineInput { AccountCode = "6030", Debit = 70 }, new JournalLineInput { AccountCode = "1020", Credit = 70 } });
            Assert.AreEqual(before - 70, Cell(reports.Read(_accountant, "balance-sheet", null, null), "Profit of earlier years", 1));
            var trial = reports.Read(_accountant, "trial-balance", null, null);
            Assert.IsNull(trial.Warning);
            Assert.AreEqual(70 - before, trial.Rows.Single(r => Equals(r.Cells[1], "Profit of earlier years")).Cells[2]);
            Assert.AreEqual(rentBefore + 70, rent("6030 Rent"));
        }

        [TestMethod]
        public void The_first_page_lists_what_waits_for_each_person()
        {
            var ious = new IouService(_db);
            var reports = new ReportService(_db);
            var iou = ious.Request(_operations, new IouInput { HolderId = _operations.Id, Amount = 100001, Purpose = "Large advance", SettleBy = Clock.Now.Date });
            Func<User, string> task = user => reports.Waiting(user).Where(t => t.Number == iou.Number).Select(t => t.Task).SingleOrDefault();
            Assert.AreEqual("Approve cash advance", task(_admin));
            Assert.IsNull(task(_manager)); // above the limit
            Assert.IsNull(task(_operations));
            ious.Decide(_admin, iou.Id, true, null);
            Assert.AreEqual("Hand out cash", task(_accountant));
            ious.Issue(_accountant, iou.Id, Clock.Now, "1110");
            Assert.AreEqual("Hand in your bills", task(_operations));
            Assert.AreEqual(0, reports.Figures(_operations).Count);
            Assert.IsTrue(reports.Figures(_accountant).Any(f => f.Name == "Customers owe"));
        }
    }
}
