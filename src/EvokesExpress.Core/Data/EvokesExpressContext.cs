using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.Entity.SqlServer;
using System.Linq;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Data
{
    public class EvokesExpressDbConfiguration : DbConfiguration
    {
        public EvokesExpressDbConfiguration()
        {
            SetProviderServices("System.Data.SqlClient", SqlProviderServices.Instance);
            SetDefaultConnectionFactory(new SqlConnectionFactory());
        }
    }

    public class EvokesExpressContext : DbContext
    {
        static EvokesExpressContext()
        {
            // The scripts in /database own the schema. EF never creates or changes tables.
            Database.SetInitializer<EvokesExpressContext>(null);
        }

        public EvokesExpressContext() : this("name=EvokesExpress") { }

        public EvokesExpressContext(string nameOrConnectionString) : base(nameOrConnectionString)
        {
            Configuration.LazyLoadingEnabled = false;
        }

        public DbSet<User> Users { get; set; }
        public DbSet<LoginAttempt> LoginAttempts { get; set; }
        public DbSet<Customer> Customers { get; set; }
        public DbSet<ServiceType> ServiceTypes { get; set; }
        public DbSet<StatusType> StatusTypes { get; set; }
        public DbSet<Job> Jobs { get; set; }
        public DbSet<JobPackage> JobPackages { get; set; }
        public DbSet<JobEvent> JobEvents { get; set; }
        public DbSet<AuditEntry> AuditEntries { get; set; }
        public DbSet<CompanySettings> CompanySettings { get; set; }
        public DbSet<Country> Countries { get; set; }
        public DbSet<District> Districts { get; set; }
        public DbSet<Town> Towns { get; set; }
        public DbSet<Airport> Airports { get; set; }
        public DbSet<Airline> Airlines { get; set; }
        public DbSet<Currency> Currencies { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<InvoiceLine> InvoiceLines { get; set; }
        public DbSet<CreditNote> CreditNotes { get; set; }
        public DbSet<CreditNoteLine> CreditNoteLines { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<PaymentMatch> PaymentMatches { get; set; }
        public DbSet<CodCollection> CodCollections { get; set; }
        public DbSet<CodRemittance> CodRemittances { get; set; }
        public DbSet<UserLevel> UserLevels { get; set; }
        public DbSet<CostLine> CostLines { get; set; }
        public DbSet<Iou> Ious { get; set; }
        public DbSet<IouSettlement> IouSettlements { get; set; }
        public DbSet<PaymentRequest> PaymentRequests { get; set; }
        public DbSet<Bill> Bills { get; set; }
        public DbSet<JobEstimate> JobEstimates { get; set; }
        public DbSet<Account> Accounts { get; set; }
        public DbSet<Journal> Journals { get; set; }
        public DbSet<JournalLine> JournalLines { get; set; }
        public DbSet<ChargeCode> ChargeCodes { get; set; }
        public DbSet<RateCard> RateCards { get; set; }
        public DbSet<RateCardLine> RateCardLines { get; set; }
        public DbSet<JobCharge> JobCharges { get; set; }
        public DbSet<Branch> Branches { get; set; }
        public DbSet<StaffMember> StaffMembers { get; set; }

        /// <summary>The visitor's address, kept with every activity log entry.</summary>
        public string IpAddress { get; set; }

        public CompanySettings Settings { get { return CompanySettings.AsNoTracking().Single(); } }

        public void Audit(int? userId, string action, string detail)
        {
            if (detail != null && detail.Length > 255) { detail = detail.Substring(0, 255); }
            AuditEntries.Add(new AuditEntry { HappenedAt = Services.Clock.Now, UserId = userId, Action = action, Detail = detail, IpAddress = IpAddress });
        }

        /// <summary>Saves a document, its journal and its number together, or nothing at all.</summary>
        public T Together<T>(Func<T> work)
        {
            using (var transaction = Database.BeginTransaction())
            {
                try
                {
                    var result = work();
                    SaveChanges();
                    transaction.Commit();
                    return result;
                }
                catch (DbUpdateConcurrencyException) { throw new Services.BusinessException("Someone else just changed one of these records. Open the page again and repeat your change."); }
                catch (DbUpdateException error) when ((error.GetBaseException() as System.Data.SqlClient.SqlException)?.Number == 2601) { throw new Services.BusinessException("Someone else just did the same. Open the page again and check."); }
            }
        }

        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            modelBuilder.Entity<User>().ToTable("Users");
            modelBuilder.Entity<LoginAttempt>().ToTable("LoginAttempts");
            modelBuilder.Entity<Customer>().ToTable("Customers");
            modelBuilder.Entity<ServiceType>().ToTable("ServiceTypes");
            modelBuilder.Entity<StatusType>().ToTable("StatusTypes");
            modelBuilder.Entity<Job>().ToTable("Jobs");
            modelBuilder.Entity<JobPackage>().ToTable("JobPackages");
            modelBuilder.Entity<JobEvent>().ToTable("JobEvents");
            modelBuilder.Entity<AuditEntry>().ToTable("AuditEntries");
            modelBuilder.Entity<CompanySettings>().ToTable("CompanySettings");
            modelBuilder.Entity<Country>().ToTable("Countries");
            modelBuilder.Entity<District>().ToTable("Districts");
            modelBuilder.Entity<Town>().ToTable("Towns");
            modelBuilder.Entity<Airport>().ToTable("Airports");
            modelBuilder.Entity<Airline>().ToTable("Airlines");
            modelBuilder.Entity<Currency>().ToTable("Currencies");
            modelBuilder.Entity<Invoice>().ToTable("Invoices");
            modelBuilder.Entity<InvoiceLine>().ToTable("InvoiceLines");
            modelBuilder.Entity<CreditNote>().ToTable("CreditNotes");
            modelBuilder.Entity<CreditNoteLine>().ToTable("CreditNoteLines");
            modelBuilder.Entity<Payment>().ToTable("Payments");
            modelBuilder.Entity<PaymentMatch>().ToTable("PaymentMatches");
            modelBuilder.Entity<CodCollection>().ToTable("CodCollections");
            modelBuilder.Entity<CodRemittance>().ToTable("CodRemittances");
            modelBuilder.Entity<UserLevel>().ToTable("UserLevels");
            modelBuilder.Entity<CostLine>().ToTable("CostLines");
            modelBuilder.Entity<Iou>().ToTable("Ious");
            modelBuilder.Entity<IouSettlement>().ToTable("IouSettlements");
            modelBuilder.Entity<PaymentRequest>().ToTable("PaymentRequests");
            modelBuilder.Entity<Bill>().ToTable("Bills");
            modelBuilder.Entity<JobEstimate>().ToTable("JobEstimates");
            modelBuilder.Entity<Account>().ToTable("Accounts");
            modelBuilder.Entity<Journal>().ToTable("Journals");
            modelBuilder.Entity<JournalLine>().ToTable("JournalLines");
            modelBuilder.Entity<ChargeCode>().ToTable("ChargeCodes");
            modelBuilder.Entity<RateCard>().ToTable("RateCards").HasMany(c => c.Customers).WithMany()
                .Map(m => m.ToTable("CustomerRateCards").MapLeftKey("RateCardId").MapRightKey("CustomerId"));
            modelBuilder.Entity<RateCardLine>().ToTable("RateCardLines");
            modelBuilder.Entity<JobCharge>().ToTable("JobCharges");
            modelBuilder.Entity<Branch>().ToTable("Branches");
            modelBuilder.Entity<StaffMember>().ToTable("StaffMembers");

            // Without these, EF would silently cut decimals to two places.
            modelBuilder.Properties<decimal>().Configure(p => p.HasPrecision(18, 3));
            modelBuilder.Properties<decimal>().Where(p => p.Name == "ExchangeRate").Configure(p => p.HasPrecision(18, 6));
            modelBuilder.Entity<Job>().Property(j => j.CodAmount).HasPrecision(14, 2);
            modelBuilder.Entity<Currency>().Property(c => c.RateToLkr).HasPrecision(18, 6);
            modelBuilder.Properties<DateTime>().Configure(p => p.HasColumnType("datetime2"));
        }
    }
}
