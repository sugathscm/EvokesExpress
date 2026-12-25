/* EvokesExpress, part 8: user levels with approval limits, cash advances, payment requests, supplier bills and job costing. Run once, after 006. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

/* Administrators can always do everything, so their permissions are not listed. */
CREATE TABLE dbo.UserLevels (
    Name NVARCHAR(40) NOT NULL CONSTRAINT PK_UserLevels PRIMARY KEY,
    Description NVARCHAR(200) NULL,
    /* The largest request, in rupees, that this level can approve. */
    ApprovalLimit DECIMAL(16,2) NOT NULL CONSTRAINT CK_UserLevels_Limit CHECK (ApprovalLimit >= 0),
    Permissions NVARCHAR(1000) NOT NULL,
    RowVersion ROWVERSION NOT NULL
);
INSERT INTO dbo.UserLevels (Name, Description, ApprovalLimit, Permissions) VALUES
(N'Administrator', N'Everything, with no approval limit', 0, N''),
(N'Manager', N'Runs the branch and approves requests', 100000, N'SeeJobs SeeAllJobs CreateJobs UpdateStatus SeeCustomers EditCustomers ManageLists SeePrices EditCharges ManageRateCards SeeAccounts SeeBilling RequestMoney SeeAllRequests ApproveRequests SeePayables SeeCosting'),
(N'Accountant', N'Billing, supplier bills, payments and the books', 0, N'SeeJobs SeeAllJobs SeeCustomers EditCustomers SeePrices EditCharges ManageRateCards EditBankDetails SeeAccounts PostJournals SeeBilling EditBilling RequestMoney SeeAllRequests PayRequests SeePayables EditPayables SeeCosting'),
(N'Operations', N'Books jobs and enters charges and estimated costs', 0, N'SeeJobs SeeAllJobs CreateJobs UpdateStatus SeeCustomers SeePrices EditCharges RequestMoney SeeCosting'),
(N'Customer service', N'Books jobs and answers customers', 0, N'SeeJobs SeeAllJobs CreateJobs SeeCustomers SeePrices RequestMoney'),
(N'Courier', N'Sees and updates the jobs assigned to them', 0, N'SeeJobs UpdateStatus');
ALTER TABLE dbo.Users ALTER COLUMN Role NVARCHAR(40) NOT NULL;
UPDATE dbo.Users SET Role = N'Customer service' WHERE Role = N'CustomerService';
ALTER TABLE dbo.Users ADD CONSTRAINT FK_Users_UserLevels FOREIGN KEY (Role) REFERENCES dbo.UserLevels (Name);

/* Cash handed to a staff member, who later brings back bills or the cash. Always in rupees. */
CREATE TABLE dbo.Ious (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Ious PRIMARY KEY,
    Number NVARCHAR(20) NOT NULL CONSTRAINT UQ_Ious_Number UNIQUE,
    HolderId INT NOT NULL CONSTRAINT FK_Ious_Users_Holder REFERENCES dbo.Users (Id),
    Amount DECIMAL(16,2) NOT NULL CONSTRAINT CK_Ious_Amount CHECK (Amount > 0),
    Purpose NVARCHAR(150) NOT NULL,
    JobId INT NULL CONSTRAINT FK_Ious_Jobs REFERENCES dbo.Jobs (Id),
    SettleBy DATE NOT NULL,
    Status NVARCHAR(10) NOT NULL CONSTRAINT CK_Ious_Status CHECK (Status IN (N'Waiting', N'Approved', N'Rejected', N'Cancelled', N'Issued', N'Settled')),
    RequestedById INT NOT NULL CONSTRAINT FK_Ious_Users_Requested REFERENCES dbo.Users (Id),
    RequestedAt DATETIME2(0) NOT NULL,
    DecidedById INT NULL CONSTRAINT FK_Ious_Users_Decided REFERENCES dbo.Users (Id),
    DecidedAt DATETIME2(0) NULL,
    DecisionNote NVARCHAR(150) NULL,
    IssuedOn DATE NULL,
    IssuedFrom NVARCHAR(10) NULL CONSTRAINT FK_Ious_Accounts REFERENCES dbo.Accounts (Code),
    Settled DECIMAL(16,2) NOT NULL,
    RowVersion ROWVERSION NOT NULL,
    CONSTRAINT CK_Ious_Settled CHECK (Settled BETWEEN 0 AND Amount),
    CONSTRAINT CK_Ious_Own CHECK (DecidedById IS NULL OR (DecidedById <> RequestedById AND DecidedById <> HolderId))
);
CREATE INDEX IX_Ious_Status ON dbo.Ious (Status);

CREATE TABLE dbo.IouSettlements (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_IouSettlements PRIMARY KEY,
    IouId INT NOT NULL CONSTRAINT FK_IouSettlements_Ious REFERENCES dbo.Ious (Id),
    PostedOn DATE NOT NULL,
    Bills DECIMAL(16,2) NOT NULL,
    /* Below zero when the bills came to more than the balance and the rest was paid back. */
    Returned DECIMAL(16,2) NOT NULL,
    AccountCode NVARCHAR(10) NULL CONSTRAINT FK_IouSettlements_Accounts REFERENCES dbo.Accounts (Code),
    IsVoid BIT NOT NULL,
    VoidReason NVARCHAR(150) NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_IouSettlements_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL,
    CONSTRAINT CK_IouSettlements_Total CHECK (Bills >= 0 AND Bills + Returned > 0)
);
CREATE INDEX IX_IouSettlements_IouId ON dbo.IouSettlements (IouId);

CREATE TABLE dbo.PaymentRequests (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PaymentRequests PRIMARY KEY,
    Number NVARCHAR(20) NOT NULL CONSTRAINT UQ_PaymentRequests_Number UNIQUE,
    IsPurchase BIT NOT NULL,
    PartyId INT NULL CONSTRAINT FK_PaymentRequests_Customers REFERENCES dbo.Customers (Id),
    PayTo NVARCHAR(150) NOT NULL,
    Purpose NVARCHAR(150) NOT NULL,
    NeededBy DATE NULL,
    Currency NVARCHAR(3) NOT NULL CONSTRAINT FK_PaymentRequests_Currencies REFERENCES dbo.Currencies (Code),
    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT CK_PaymentRequests_Rate CHECK (ExchangeRate > 0),
    BranchId INT NOT NULL CONSTRAINT FK_PaymentRequests_Branches REFERENCES dbo.Branches (Id),
    Net DECIMAL(16,2) NOT NULL,
    Vat DECIMAL(16,2) NOT NULL,
    Total DECIMAL(16,2) NOT NULL,
    TotalLkr DECIMAL(16,2) NOT NULL,
    Status NVARCHAR(10) NOT NULL CONSTRAINT CK_PaymentRequests_Status CHECK (Status IN (N'Waiting', N'Approved', N'Rejected', N'Cancelled', N'Paid', N'Billed')),
    RequestedById INT NOT NULL CONSTRAINT FK_PaymentRequests_Users_Requested REFERENCES dbo.Users (Id),
    RequestedAt DATETIME2(0) NOT NULL,
    DecidedById INT NULL CONSTRAINT FK_PaymentRequests_Users_Decided REFERENCES dbo.Users (Id),
    DecidedAt DATETIME2(0) NULL,
    DecisionNote NVARCHAR(150) NULL,
    PaidOn DATE NULL,
    PaidFrom NVARCHAR(10) NULL CONSTRAINT FK_PaymentRequests_Accounts REFERENCES dbo.Accounts (Code),
    PaidReference NVARCHAR(60) NULL,
    RowVersion ROWVERSION NOT NULL,
    CONSTRAINT CK_PaymentRequests_Total CHECK (Total > 0 AND Total = Net + Vat),
    CONSTRAINT CK_PaymentRequests_Own CHECK (DecidedById IS NULL OR DecidedById <> RequestedById)
);
CREATE INDEX IX_PaymentRequests_Status ON dbo.PaymentRequests (Status);

CREATE TABLE dbo.Bills (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Bills PRIMARY KEY,
    Number NVARCHAR(20) NOT NULL CONSTRAINT UQ_Bills_Number UNIQUE,
    PartyId INT NOT NULL CONSTRAINT FK_Bills_Customers REFERENCES dbo.Customers (Id),
    SupplierNumber NVARCHAR(40) NOT NULL,
    RequestId INT NULL CONSTRAINT FK_Bills_PaymentRequests REFERENCES dbo.PaymentRequests (Id),
    BranchId INT NOT NULL CONSTRAINT FK_Bills_Branches REFERENCES dbo.Branches (Id),
    PostedOn DATE NOT NULL,
    DueOn DATE NOT NULL,
    Currency NVARCHAR(3) NOT NULL CONSTRAINT FK_Bills_Currencies REFERENCES dbo.Currencies (Code),
    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT CK_Bills_Rate CHECK (ExchangeRate > 0),
    Notes NVARCHAR(255) NULL,
    Net DECIMAL(16,2) NOT NULL,
    Vat DECIMAL(16,2) NOT NULL,
    Total DECIMAL(16,2) NOT NULL,
    TotalLkr DECIMAL(16,2) NOT NULL,
    Settled DECIMAL(16,2) NOT NULL,
    SettledLkr DECIMAL(16,2) NOT NULL,
    IsVoid BIT NOT NULL,
    VoidReason NVARCHAR(150) NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_Bills_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL,
    RowVersion ROWVERSION NOT NULL,
    CONSTRAINT CK_Bills_Total CHECK (Total > 0 AND Total = Net + Vat),
    CONSTRAINT CK_Bills_Settled CHECK (Settled BETWEEN 0 AND Total)
);
CREATE UNIQUE INDEX UX_Bills_SupplierNumber ON dbo.Bills (PartyId, SupplierNumber) WHERE IsVoid = 0;
CREATE UNIQUE INDEX UX_Bills_RequestId ON dbo.Bills (RequestId) WHERE IsVoid = 0 AND RequestId IS NOT NULL;
CREATE INDEX IX_Bills_PostedOn ON dbo.Bills (PostedOn);

/* The lines of a settlement, a request or a bill. */
CREATE TABLE dbo.CostLines (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CostLines PRIMARY KEY,
    SettlementId INT NULL CONSTRAINT FK_CostLines_IouSettlements REFERENCES dbo.IouSettlements (Id),
    RequestId INT NULL CONSTRAINT FK_CostLines_PaymentRequests REFERENCES dbo.PaymentRequests (Id),
    BillId INT NULL CONSTRAINT FK_CostLines_Bills REFERENCES dbo.Bills (Id),
    AccountCode NVARCHAR(10) NOT NULL CONSTRAINT FK_CostLines_Accounts REFERENCES dbo.Accounts (Code),
    JobId INT NULL CONSTRAINT FK_CostLines_Jobs REFERENCES dbo.Jobs (Id),
    Description NVARCHAR(150) NOT NULL,
    Quantity DECIMAL(12,3) NOT NULL CONSTRAINT CK_CostLines_Quantity CHECK (Quantity > 0),
    UnitPrice DECIMAL(16,2) NOT NULL,
    Net DECIMAL(16,2) NOT NULL CONSTRAINT CK_CostLines_Net CHECK (Net > 0),
    Vat DECIMAL(16,2) NOT NULL CONSTRAINT CK_CostLines_Vat CHECK (Vat >= 0),
    NetLkr DECIMAL(16,2) NOT NULL,
    VatLkr DECIMAL(16,2) NOT NULL,
    CONSTRAINT CK_CostLines_Owner CHECK (CASE WHEN SettlementId IS NULL THEN 0 ELSE 1 END + CASE WHEN RequestId IS NULL THEN 0 ELSE 1 END + CASE WHEN BillId IS NULL THEN 0 ELSE 1 END = 1)
);
CREATE INDEX IX_CostLines_SettlementId ON dbo.CostLines (SettlementId) WHERE SettlementId IS NOT NULL;
CREATE INDEX IX_CostLines_RequestId ON dbo.CostLines (RequestId) WHERE RequestId IS NOT NULL;
CREATE INDEX IX_CostLines_BillId ON dbo.CostLines (BillId) WHERE BillId IS NOT NULL;

CREATE TABLE dbo.JobEstimates (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_JobEstimates PRIMARY KEY,
    JobId INT NOT NULL CONSTRAINT FK_JobEstimates_Jobs REFERENCES dbo.Jobs (Id),
    AccountCode NVARCHAR(10) NOT NULL CONSTRAINT FK_JobEstimates_Accounts REFERENCES dbo.Accounts (Code),
    PartyId INT NULL CONSTRAINT FK_JobEstimates_Customers REFERENCES dbo.Customers (Id),
    Description NVARCHAR(150) NOT NULL,
    Currency NVARCHAR(3) NOT NULL CONSTRAINT FK_JobEstimates_Currencies REFERENCES dbo.Currencies (Code),
    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT CK_JobEstimates_Rate CHECK (ExchangeRate > 0),
    Amount DECIMAL(16,2) NOT NULL CONSTRAINT CK_JobEstimates_Amount CHECK (Amount > 0),
    AmountLkr DECIMAL(16,2) NOT NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_JobEstimates_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL
);
CREATE INDEX IX_JobEstimates_JobId ON dbo.JobEstimates (JobId);

/* A payment settles invoices when it is a receipt, and bills when it is not. */
ALTER TABLE dbo.PaymentMatches ADD
    BillId INT NULL CONSTRAINT FK_PaymentMatches_Bills REFERENCES dbo.Bills (Id),
    CONSTRAINT CK_PaymentMatches_Document CHECK ((InvoiceId IS NULL AND BillId IS NOT NULL) OR (InvoiceId IS NOT NULL AND BillId IS NULL));
EXEC(N'CREATE INDEX IX_PaymentMatches_BillId ON dbo.PaymentMatches (BillId) WHERE BillId IS NOT NULL;');

COMMIT;
