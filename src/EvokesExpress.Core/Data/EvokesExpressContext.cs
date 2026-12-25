using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.Entity.SqlServer;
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

        public void Audit(int? userId, string action, string detail)
        {
            if (detail != null && detail.Length > 255) { detail = detail.Substring(0, 255); }
            AuditEntries.Add(new AuditEntry { HappenedAt = Services.Clock.Now, UserId = userId, Action = action, Detail = detail });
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

            // Without these, EF would silently cut decimals to two places.
            modelBuilder.Properties<decimal>().Configure(p => p.HasPrecision(18, 3));
            modelBuilder.Entity<Job>().Property(j => j.CodAmount).HasPrecision(14, 2);
            modelBuilder.Properties<DateTime>().Configure(p => p.HasColumnType("datetime2"));
        }
    }
}
