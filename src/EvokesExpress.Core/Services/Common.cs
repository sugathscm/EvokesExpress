using System;
using System.Collections.Generic;
using System.Linq;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>An error whose message is safe to show to the user.</summary>
    public class BusinessException : Exception
    {
        public BusinessException(string message) : base(message) { }
    }

    /// <summary>Sri Lanka time, whatever the time zone of the hosting server.</summary>
    public static class Clock
    {
        private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Sri Lanka Standard Time");

        public static DateTime Now
        {
            get { return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone); }
        }
    }

    public enum Permission
    {
        SeeJobs, SeeAllJobs, CreateJobs, UpdateStatus, SeeCustomers, EditCustomers, ManageUsers,
        ManageLists, ManageSettings, SeeActivityLog,
        SeePrices, EditCharges, ManageRateCards, EditBankDetails,
        SeeAccounts, PostJournals,
        SeeBilling, EditBilling
    }

    public static class UserLevels
    {
        public const string Administrator = "Administrator";
        public const string Courier = "Courier";

        private static readonly Dictionary<string, Permission[]> Map = new Dictionary<string, Permission[]>
        {
            { Administrator, (Permission[])Enum.GetValues(typeof(Permission)) },
            { "Manager", new[] { Permission.SeeJobs, Permission.SeeAllJobs, Permission.CreateJobs, Permission.UpdateStatus, Permission.SeeCustomers, Permission.EditCustomers, Permission.ManageLists,
                Permission.SeePrices, Permission.EditCharges, Permission.ManageRateCards, Permission.SeeAccounts, Permission.SeeBilling } },
            { "Accountant", new[] { Permission.SeeJobs, Permission.SeeAllJobs, Permission.SeeCustomers, Permission.EditCustomers,
                Permission.SeePrices, Permission.EditCharges, Permission.ManageRateCards, Permission.EditBankDetails,
                Permission.SeeAccounts, Permission.PostJournals, Permission.SeeBilling, Permission.EditBilling } },
            { "Operations", new[] { Permission.SeeJobs, Permission.SeeAllJobs, Permission.CreateJobs, Permission.UpdateStatus, Permission.SeeCustomers,
                Permission.SeePrices, Permission.EditCharges } },
            { "CustomerService", new[] { Permission.SeeJobs, Permission.SeeAllJobs, Permission.CreateJobs, Permission.SeeCustomers, Permission.SeePrices } },
            { Courier, new[] { Permission.SeeJobs, Permission.UpdateStatus } }
        };

        public static IEnumerable<string> All
        {
            get { return Map.Keys; }
        }

        /// <summary>The name people see for a user level.</summary>
        public static string Label(string role)
        {
            return role == "CustomerService" ? "Customer service" : role;
        }

        public static bool Can(User user, Permission permission)
        {
            Permission[] granted;
            return user != null && user.IsActive && Map.TryGetValue(user.Role, out granted) && granted.Contains(permission);
        }

        public static void Demand(User user, Permission permission)
        {
            if (!Can(user, permission)) { throw new BusinessException("You do not have access to this."); }
        }
    }
}
