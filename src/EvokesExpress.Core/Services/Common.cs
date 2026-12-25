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
        SeeBilling, EditBilling,
        RequestMoney, SeeAllRequests, ApproveRequests, PayRequests, SeePayables, EditPayables, SeeCosting
    }
}
