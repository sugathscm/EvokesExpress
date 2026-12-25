using System;
using System.Collections.Generic;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class PermissionText
    {
        public PermissionText(string group, Permission permission, string text, params Permission[] needs)
        {
            Group = group;
            Permission = permission;
            Text = text;
            Needs = needs;
        }

        public string Group { get; private set; }
        public Permission Permission { get; private set; }
        public string Text { get; private set; }
        /// <summary>Permissions that come with it, because it is useless without them.</summary>
        public Permission[] Needs { get; private set; }
    }

    public static class UserLevels
    {
        public const string Administrator = "Administrator";
        public const string Courier = "Courier";

        /// <summary>What a level can be given. Everyone sees jobs, and only administrators manage users, so those are not here.</summary>
        public static readonly PermissionText[] Choices =
        {
            new PermissionText("Jobs", Permission.SeeAllJobs, "See all jobs (without this: only jobs assigned to the user)"),
            new PermissionText("Jobs", Permission.CreateJobs, "Create and edit jobs", Permission.SeeAllJobs, Permission.SeeCustomers),
            new PermissionText("Jobs", Permission.UpdateStatus, "Update status and proof of delivery"),
            new PermissionText("Prices and billing", Permission.SeePrices, "See charges and quote prices"),
            new PermissionText("Prices and billing", Permission.EditCharges, "Enter charges and estimated costs", Permission.SeePrices),
            new PermissionText("Prices and billing", Permission.ManageRateCards, "Edit rate cards", Permission.SeePrices),
            new PermissionText("Prices and billing", Permission.SeeBilling, "See invoices, receipts, statements and COD"),
            new PermissionText("Prices and billing", Permission.EditBilling, "Create and void invoices, receipts and COD payments", Permission.SeeBilling),
            new PermissionText("Costs", Permission.SeeCosting, "See job costs and margins", Permission.SeePrices),
            new PermissionText("Costs", Permission.RequestMoney, "Ask for cash advances and payments, and see own requests"),
            new PermissionText("Costs", Permission.SeeAllRequests, "See everyone's requests"),
            new PermissionText("Costs", Permission.ApproveRequests, "Approve requests, up to the approval limit", Permission.SeeAllRequests),
            new PermissionText("Costs", Permission.PayRequests, "Hand out cash, settle advances and pay requests", Permission.SeeAllRequests),
            new PermissionText("Accounts", Permission.SeePayables, "See supplier bills and payments"),
            new PermissionText("Accounts", Permission.EditPayables, "Enter and void supplier bills and payments", Permission.SeePayables),
            new PermissionText("Accounts", Permission.EditBankDetails, "See and change supplier bank details"),
            new PermissionText("Accounts", Permission.SeeAccounts, "See journals and the general ledger"),
            new PermissionText("Accounts", Permission.PostJournals, "Post and reverse manual journals", Permission.SeeAccounts),
            new PermissionText("Setup", Permission.SeeCustomers, "See customers, agents and suppliers"),
            new PermissionText("Setup", Permission.EditCustomers, "Edit customers, agents and suppliers", Permission.SeeCustomers),
            new PermissionText("Setup", Permission.ManageLists, "Edit the lists"),
            new PermissionText("Setup", Permission.ManageSettings, "Edit company settings"),
            new PermissionText("Setup", Permission.SeeActivityLog, "See the activity log")
        };

        public static bool Can(User user, Permission permission)
        {
            if (user == null || !user.IsActive) { return false; }
            return user.Role == Administrator || (user.Level != null && user.Level.Permissions.Split(' ').Contains(permission.ToString()));
        }

        public static void Demand(User user, Permission permission)
        {
            if (!Can(user, permission)) { throw new BusinessException("You do not have access to this."); }
        }

        /// <summary>Nobody approves money for themselves, administrators included.</summary>
        /// <param name="own">Whoever asked for the money or receives it.</param>
        public static void DemandApproval(User user, decimal rupees, params int[] own)
        {
            Demand(user, Permission.ApproveRequests);
            if (own.Contains(user.Id)) { throw new BusinessException("You cannot approve or reject your own request. Ask someone else, or cancel it."); }
            if (user.Role != Administrator && rupees > user.Level.ApprovalLimit) { throw new BusinessException("This is above your approval limit of LKR " + user.Level.ApprovalLimit.ToString("N2") + "."); }
        }
    }

    public class LevelInput
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public decimal ApprovalLimit { get; set; }
        public List<Permission> Permissions { get; set; }
    }

    /// <summary>Only administrators change user levels.</summary>
    public class LevelService
    {
        private readonly EvokesExpressContext _db;

        public LevelService(EvokesExpressContext db) { _db = db; }

        /// <param name="isNew">False changes the level with this name.</param>
        public void Save(User actor, bool isNew, LevelInput input)
        {
            UserLevels.Demand(actor, Permission.ManageUsers);
            var name = (input.Name ?? "").Trim();
            var level = _db.UserLevels.SingleOrDefault(l => l.Name == name);
            if (name == UserLevels.Administrator) { throw new BusinessException("Administrators can always do everything."); }
            if (isNew && level != null) { throw new BusinessException("There is already a level with this name."); }
            if (!isNew && level == null) { throw new BusinessException("User level not found."); }
            if (isNew && (name.Length < 3 || name.Length > 40)) { throw new BusinessException("Enter a name of 3 to 40 letters."); }
            if ((input.Description ?? "").Trim().Length > 200) { throw new BusinessException("The description is too long."); }
            if (input.ApprovalLimit < 0 || input.ApprovalLimit > 99999999999m || decimal.Round(input.ApprovalLimit, 2) != input.ApprovalLimit) { throw new BusinessException("Enter the approval limit in rupees."); }
            var wanted = new HashSet<Permission> { Permission.SeeJobs };
            foreach (var choice in UserLevels.Choices.Where(c => (input.Permissions ?? new List<Permission>()).Contains(c.Permission)))
            {
                wanted.Add(choice.Permission);
                wanted.UnionWith(choice.Needs);
            }
            if (level == null) { level = _db.UserLevels.Add(new UserLevel { Name = name, Permissions = "" }); }
            var before = level.Permissions.Split(' ');
            var after = wanted.OrderBy(p => p).Select(p => p.ToString()).ToArray();
            level.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
            var limit = level.ApprovalLimit == input.ApprovalLimit ? "" : ", approval limit " + input.ApprovalLimit.ToString("0.00");
            level.ApprovalLimit = input.ApprovalLimit;
            level.Permissions = string.Join(" ", after);
            _db.Audit(actor.Id, isNew ? "level.add" : "level.edit", name + limit + string.Concat(after.Except(before).Select(p => ", +" + p)) + string.Concat(before.Except(after).Where(p => p.Length > 0).Select(p => ", -" + p)));
            _db.SaveChanges();
        }
    }
}
