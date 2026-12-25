# Roadmap

| Stage | Scope |
|---|---|
| 1. Done | Sign-in, user levels, customers, jobs, status, public tracking |
| 2. Operations | Done: edit jobs, assign couriers, filter jobs, waybills, labels, bulk scan, lists, company settings, activity log, full booking forms. Next: manifests, delivery run sheets, proof-of-delivery signature and photo |
| 3. Billing | Done: rate cards, quotes, charges, tax and plain invoices, receipts, credit notes, statements, COD |
| 4. Costs | Done: IOU advances, payment and purchase requests, job costing, user levels with approval limits |
| 5. Accounts | Done: chart of accounts, journals, general ledger, supplier bills, payments, financial and VAT reports, overview with money figures. Next: bank reconciliation |
| 6. Launch | SMS and email alerts, backups, data import, user training |

## Rules to keep

- Nobody approves their own IOU or payment request, administrators included.
- Only accounts staff change supplier bank details; every change is logged.
- A currency cannot be used without a rate above zero.
- Labels show actual weight, and each box has its own barcode.
- Account and charge choices start blank.
- Voids need a real reason and post a reversal; posted entries are never edited.
- Every journal balances. COD is a liability, not income.
- Tax invoices follow Gazette 2481/22: `YYMMM_BRANCH_00001` numbers that carry on from month to month, MM/DD/YYYY dates, and values in rupees and cents. Confirm the current IRD rules with a tax adviser before launch.
