using System.Collections.Generic;
using System.Linq;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;

namespace EvokesExpress.Web.Infrastructure
{
    public class MenuPage
    {
        public string Group { get; set; }
        public string Text { get; set; }
        public string Controller { get; set; }
        public string Action { get; set; }
        /// <summary>The list, for pages of the list controller.</summary>
        public string ListKey { get; set; }
        /// <summary>The drawing of the icon.</summary>
        public string Icon { get; set; }
        /// <summary>Null when every signed-in user may open it.</summary>
        public Permission? Permission { get; set; }
        /// <summary>Other actions of the same controller that belong to this page.</summary>
        public string[] AlsoFor { get; set; }
    }

    /// <summary>A part of the left menu. One that folds opens by itself when its page is showing.</summary>
    public class MenuGroup
    {
        public string Name { get; set; }
        /// <summary>The heading above the group, or null to carry on under the last one.</summary>
        public string Heading { get; set; }
        /// <summary>The drawing of the icon. Null when the pages are always in view.</summary>
        public string Icon { get; set; }
        public IList<MenuPage> Pages { get; set; }
    }

    /// <summary>The left menu. The first page of a controller also covers its actions that no other page claims.</summary>
    public static class Menu
    {
        private const string ListIcon = "M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01";
        private static readonly MenuGroup[] Groups =
        {
            new MenuGroup { Name = "" },
            new MenuGroup { Name = "Daily work", Heading = "Daily work" },
            new MenuGroup { Name = "Billing", Heading = "Money", Icon = "M6 3h9l4 4v14H6zM15 3v4h4M9 12h7M9 16h7" },
            new MenuGroup { Name = "Costs", Heading = "Money", Icon = "M3 7h15v11H3zM18 10h3v5h-3M14 12.5h.01" },
            new MenuGroup { Name = "Accounts", Heading = "Money", Icon = "M3 5h7l2 2 2-2h7v14h-7l-2 2-2-2H3zM12 7v14" },
            new MenuGroup { Name = "Reports", Heading = "Money" },
            new MenuGroup { Name = "Client services", Heading = "Configuration", Icon = "M9 4a3.5 3.5 0 1 0 .01 0M3 20v-1a6 6 0 0 1 12 0v1M16 4a3.5 3.5 0 0 1 0 7M21 20v-1a6 6 0 0 0-4-5.500" },
            new MenuGroup { Name = "Databases", Heading = "Configuration", Icon = ListIcon },
            new MenuGroup { Name = "Setup", Heading = "Configuration", Icon = "M12 9a3 3 0 1 0 .01 0M12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M5 19l2-2M17 7l2-2" }
        };

        private static readonly MenuPage[] Pages =
        {
            Page("", "Overview", "Overview", "Index", "M3 10l9-7 9 7v11h-6v-7H9v7H3z", null),
            Page("Daily work", "Jobs", "Jobs", "Index", "M4 3h16v18H4zM8 8h8m-8 4h8m-8 4h5", null),
            Page("Daily work", "New job", "Jobs", "Create", "M12 3a9 9 0 1 0 .01 0M12 8v8M8 12h8", Permission.CreateJobs),
            Page("Daily work", "Status update", "Jobs", "BulkStatus", "M4 7V4h3m10 0h3v3m0 10v3h-3M7 20H4v-3M8 8v8m4-8v8m4-8v8", Permission.UpdateStatus),
            Page("Daily work", "Converter", "Jobs", "Converter", "M12 2l9 5v10l-9 5-9-5V7zM3 7l9 5 9-5M12 12v10", null),
            Page("Daily work", "Track a shipment", "Track", "Index", "M12 22s7-7 7-12a7 7 0 0 0-14 0c0 5 7 12 7 12zM12 7a3 3 0 1 0 .01 0", null),
            Page("Billing", "Invoices", "Invoices", "Index", "M6 3h9l4 4v14H6zM15 3v4h4M9 12h7M9 16h7", Permission.SeeBilling, "Details", "New", "Bill"),
            Page("Billing", "Unbilled charges", "Invoices", "Unbilled", "M12 3a9 9 0 1 0 .01 0M12 7v6M12 16h.01", Permission.SeeBilling),
            Page("Billing", "Receipts", "Receipts", "Index", "M5 3v18l2-2 2 2 3-2 3 2 2-2 2 2V3zM9 8h6M9 12h6", Permission.SeeBilling),
            Page("Billing", "Credit notes", "CreditNotes", "Index", "M6 3h12v18H6zM9 12h6", Permission.SeeBilling),
            Page("Billing", "Statements", "Statements", "Index", "M4 4h16v16H4zM8 9h8M8 13h8M8 17h4", Permission.SeeBilling),
            Page("Billing", "Cash on delivery", "Cod", "Index", "M3 7h18v11H3zM12 10a2.5 2.5 0 1 0 .01 0M6 12.5h.01M18 12.5h.01", Permission.SeeBilling),
            Page("Costs", "Job costing", "Costing", "Index", "M4 20h16M7 16v-5M12 16V6M17 16v-8", Permission.SeeCosting),
            Page("Costs", "Cash advances (IOU)", "Ious", "Index", "M3 7h15v11H3zM18 10h3v5h-3M14 12.5h.01", Permission.RequestMoney),
            Page("Costs", "Payment requests", "Requests", "Index", "M5 3h14v18H5zM9 8h6M9 12h6M9 16l1.5 1.5L14 14", Permission.RequestMoney),
            Page("Costs", "Supplier bills", "Bills", "Index", "M6 3h9l4 4v14H6zM15 3v4h4M9 17h7M9 13h7", Permission.SeePayables),
            Page("Costs", "Payments", "Payments", "Index", "M3 6h18v12H3zM3 10h18M7 15h4", Permission.SeePayables),
            Page("Accounts", "Journals", "Ledger", "Journals", "M5 3h14v18H5zM9 3v18M12 8h4m-4 4h4", Permission.SeeAccounts),
            Page("Accounts", "General ledger", "Ledger", "Index", "M3 5h7l2 2 2-2h7v14h-7l-2 2-2-2H3zM12 7v14", Permission.SeeAccounts),
            Page("Reports", "Reports", "Reports", "Index", "M4 4h16v16H4zM8 16v-4M12 16V8M16 16v-6", Permission.SeeAllJobs),
            Page("Client services", "Rate cards", "RateCards", "Index", "M4 4h16v16H4zM4 9h16M9 9v11M13 13h4m-4 3h4", Permission.ManageRateCards),
            Page("Client services", "Rate quote", "RateCards", "Quote", "M6 3h12v18H6zM9 7h6M9 12h.01M12 12h.01M15 12h.01M9 16h.01M12 16h.01M15 16h.01", Permission.SeePrices),
            Page("Setup", "Users", "Users", "Index", "M4 20v-1a7 7 0 0 1 14 0v1M11 3a4 4 0 1 0 .01 0M18 9l2 2 3-4", Permission.ManageUsers),
            Page("Setup", "User levels", "Levels", "Index", "M12 3l8 3v6c0 5-4 8-8 9-4-1-8-4-8-9V6zM9 12l2 2 4-4", Permission.ManageUsers),
            Page("Setup", "Activity log", "Activity", "Index", "M12 3a9 9 0 1 0 .01 0M12 7v5l3 2", Permission.SeeActivityLog)
        };

        /// <summary>The pages a person may open, by group.</summary>
        public static IEnumerable<MenuGroup> For(User user)
        {
            var lists = ListCatalog.All.Where(l => l.VisibleTo(user)).Select(l => new MenuPage { Group = l.Group, Text = l.Title, Controller = "Lists", Action = "Index", ListKey = l.Key, Icon = ListIcon });
            var pages = Pages.Where(p => p.Permission == null || UserLevels.Can(user, p.Permission.Value)).Concat(lists).ToLookup(p => p.Group);
            string heading = null;
            foreach (var g in Groups.Where(g => pages.Contains(g.Name)))
            {
                yield return new MenuGroup { Name = g.Name, Heading = g.Heading == heading ? null : g.Heading, Icon = g.Icon, Pages = pages[g.Name].ToList() };
                heading = g.Heading;
            }
        }

        /// <summary>The page that a request belongs to, or null.</summary>
        public static MenuPage Current(string controller, string action, string id)
        {
            if (controller == "Lists")
            {
                var list = ListCatalog.Find(id);
                return list == null ? null : new MenuPage { Group = list.Group, Text = list.Title, Controller = "Lists", Action = "Index", ListKey = list.Key };
            }
            var pages = Pages.Where(p => p.Controller == controller).ToList();
            return pages.FirstOrDefault(p => p.Action == action || (p.AlsoFor != null && p.AlsoFor.Contains(action))) ?? pages.FirstOrDefault();
        }

        private static MenuPage Page(string group, string text, string controller, string action, string icon, Permission? permission, params string[] alsoFor)
        {
            return new MenuPage { Group = group, Text = text, Controller = controller, Action = action, Icon = icon, Permission = permission, AlsoFor = alsoFor };
        }
    }
}
