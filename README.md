# EvokesExpress

Courier and air-cargo management for Sri Lanka.

**Stack:** ASP.NET MVC 5, .NET Framework 4.8, Entity Framework 6, SQL Server 2019.

| Folder | What it holds |
|---|---|
| `src/EvokesExpress.Core` | Entities, EF6 context and business rules |
| `src/EvokesExpress.Web` | MVC controllers, view models and pages |
| `tests/EvokesExpress.Tests` | Tests that run on a real SQL Server |
| `database` | SQL scripts, run in number order |

## Working now (stage 1)

- Sign-in with lockout, forced first password change, six user levels, audit log
- Customers and users
- Outbound, inbound and domestic job booking, with chargeable weight
- Job corrections and courier assignment, with changes in the audit log
- Evokes One Console layout with light and dark themes, and an overview of what needs attention
- Printed waybills, a barcode label for each box, and the job list as CSV
- Status update for many jobs at once, and a volumetric weight converter
- Status updates; couriers see only their own jobs
- Separate booking forms for outbound, inbound and domestic jobs, with flight, customs and declared value details
- Lists of countries, districts, towns, airports, airlines, staff, services, statuses and branches, with CSV import and export
- Company settings and an activity log
- Customers, overseas agents and suppliers, with credit terms; only administrators and accountants see bank details
- Charge codes, rate cards by zone and weight, special prices for a customer, rate quotes, and the charges on a job
- A chart of accounts, journals that always balance, the general ledger, and a date up to which the books are closed
- Tax and plain invoices, credit notes, receipts, customer statements and credit limits
- Cash on delivery, held for the customer until it is paid over
- Cash advances (IOU), payment and purchase requests, supplier bills and payments
- Job costing, and user levels with their own permissions and approval limits
- Reports to view, print or export: trial balance, profit and loss, balance sheet, VAT and SSCL, aging, open advances, COD, sales and shipments
- An overview with money figures, requests waiting for you and the latest updates
- Public tracking by random code, with no personal details

See [the roadmap](docs/ROADMAP.md) for the rest.

## Run it on your computer

Needs Visual Studio 2022 with the **ASP.NET and web development** workload and the .NET Framework 4.8 targeting pack.

1. Create a database named `EvokesExpress` and run the scripts in `database` on it, in number order.
2. In `src/EvokesExpress.Web`, copy `connectionStrings.example.config` to `connectionStrings.config` and edit it.
3. Copy `appSettings.example.config` to `appSettings.local.config` and enter a setup key of 20 or more random characters.
4. Open `EvokesExpress.sln`, set `EvokesExpress.Web` as the startup project and press F5.
5. Open `/Account/Setup` to create the first administrator, then clear the setup key.

Both copied files hold secrets. Git ignores them.

## Put it on shared Windows hosting

1. Check that the plan offers ASP.NET 4.8, SQL Server 2019 and SSL.
2. Create the database in the control panel and run the scripts in `database`, in number order.
3. Turn on SSL. The site sends every visitor to https.
4. In Visual Studio, publish `EvokesExpress.Web` in **Release** with the host's Web Deploy or FTP profile, with the live connection string and setup key in place.
5. Give the site write access to `App_Data`, where errors are logged.
6. Create the first administrator at `/Account/Setup`, then remove the setup key from the server.

If the host handles SSL on a separate proxy, the https rule can cause a redirect loop. Ask the host before launch.

## Changing the database

EF does not change tables. Add a new numbered script in `database` and update the matching class in `EvokesExpress.Core`. An existing database needs only the scripts it has not run yet. Back it up first. For a simple list, also add an entry in `ListCatalog`, which gives it its pages.
