/* EvokesExpress, part 6: chart of accounts and journals. Run once, after 004. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE dbo.Accounts (
    Code NVARCHAR(10) NOT NULL CONSTRAINT PK_Accounts PRIMARY KEY,
    Name NVARCHAR(80) NOT NULL CONSTRAINT UQ_Accounts_Name UNIQUE,
    Type NVARCHAR(10) NOT NULL CONSTRAINT CK_Accounts_Type CHECK (Type IN (N'Asset', N'Liability', N'Equity', N'Income', N'Expense')),
    GroupName NVARCHAR(40) NOT NULL,
    IsCashOrBank BIT NOT NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_Accounts_IsActive DEFAULT 1
);
INSERT INTO dbo.Accounts (Code, Name, Type, GroupName, IsCashOrBank) VALUES
(N'1010', N'Cash in hand', N'Asset', N'Cash and bank', 1),
(N'1020', N'Petty cash', N'Asset', N'Cash and bank', 1),
(N'1030', N'COD cash held for customers', N'Asset', N'Cash and bank', 1),
(N'1110', N'Bank current account (LKR)', N'Asset', N'Cash and bank', 1),
(N'1120', N'Bank foreign currency account', N'Asset', N'Cash and bank', 1),
(N'1200', N'Trade receivables', N'Asset', N'Receivables', 0),
(N'1210', N'Staff cash advances', N'Asset', N'Receivables', 0),
(N'1220', N'Customs duty paid for customers', N'Asset', N'Receivables', 0),
(N'1230', N'Deposits and prepayments', N'Asset', N'Receivables', 0),
(N'1300', N'Input VAT', N'Asset', N'Tax to recover', 0),
(N'1310', N'Withholding tax to recover', N'Asset', N'Tax to recover', 0),
(N'1500', N'Vehicles', N'Asset', N'Fixed assets', 0),
(N'1510', N'Office and IT equipment', N'Asset', N'Fixed assets', 0),
(N'1590', N'Accumulated depreciation', N'Asset', N'Fixed assets', 0),
(N'2010', N'Trade payables', N'Liability', N'Payables', 0),
(N'2020', N'COD owed to customers', N'Liability', N'Payables', 0),
(N'2030', N'Accrued expenses', N'Liability', N'Payables', 0),
(N'2100', N'Output VAT', N'Liability', N'Tax to pay', 0),
(N'2110', N'SSCL payable', N'Liability', N'Tax to pay', 0),
(N'2120', N'Withholding tax payable', N'Liability', N'Tax to pay', 0),
(N'2200', N'EPF and ETF payable', N'Liability', N'Payroll', 0),
(N'2210', N'APIT payable', N'Liability', N'Payroll', 0),
(N'2500', N'Loans', N'Liability', N'Long-term loans', 0),
(N'3010', N'Share capital', N'Equity', N'Equity', 0),
(N'3020', N'Retained earnings', N'Equity', N'Equity', 0),
(N'3090', N'Opening balances', N'Equity', N'Equity', 0),
(N'4010', N'Outbound freight income', N'Income', N'Courier income', 0),
(N'4020', N'Inbound freight income', N'Income', N'Courier income', 0),
(N'4030', N'Domestic delivery income', N'Income', N'Courier income', 0),
(N'4040', N'Clearance and handling income', N'Income', N'Courier income', 0),
(N'4050', N'Fuel and other surcharge income', N'Income', N'Courier income', 0),
(N'4060', N'COD service income', N'Income', N'Courier income', 0),
(N'4900', N'Exchange gain or loss', N'Income', N'Other income', 0),
(N'4910', N'Other income', N'Income', N'Other income', 0),
(N'5010', N'Airline and linehaul', N'Expense', N'Direct job costs', 0),
(N'5020', N'Overseas agent delivery', N'Expense', N'Direct job costs', 0),
(N'5030', N'Clearance and handling', N'Expense', N'Direct job costs', 0),
(N'5040', N'Domestic delivery', N'Expense', N'Direct job costs', 0),
(N'5050', N'Packing materials', N'Expense', N'Direct job costs', 0),
(N'5060', N'Other job costs', N'Expense', N'Direct job costs', 0),
(N'6010', N'Salaries and wages', N'Expense', N'Overheads', 0),
(N'6020', N'EPF and ETF, employer', N'Expense', N'Overheads', 0),
(N'6030', N'Rent', N'Expense', N'Overheads', 0),
(N'6040', N'Electricity, water and telephone', N'Expense', N'Overheads', 0),
(N'6050', N'Vehicle fuel and running costs', N'Expense', N'Overheads', 0),
(N'6060', N'Printing and stationery', N'Expense', N'Overheads', 0),
(N'6070', N'Travel and meals', N'Expense', N'Overheads', 0),
(N'6080', N'Bank charges', N'Expense', N'Overheads', 0),
(N'6090', N'Repairs and maintenance', N'Expense', N'Overheads', 0),
(N'6100', N'Depreciation', N'Expense', N'Overheads', 0),
(N'6900', N'Other overheads', N'Expense', N'Overheads', 0);

/* A charge code that was added by hand gets the "other" accounts. */
ALTER TABLE dbo.ChargeCodes ADD
    IncomeAccount NVARCHAR(10) NOT NULL CONSTRAINT DF_ChargeCodes_Income DEFAULT N'4910' CONSTRAINT FK_ChargeCodes_Accounts_Income REFERENCES dbo.Accounts (Code),
    CostAccount NVARCHAR(10) NOT NULL CONSTRAINT DF_ChargeCodes_Cost DEFAULT N'5060' CONSTRAINT FK_ChargeCodes_Accounts_Cost REFERENCES dbo.Accounts (Code);
EXEC(N'UPDATE dbo.ChargeCodes SET IncomeAccount = CASE Code WHEN N''FRT-OUT'' THEN N''4010'' WHEN N''FRT-IN'' THEN N''4020'' WHEN N''DLV-DOM'' THEN N''4030'' WHEN N''FUEL-INT'' THEN N''4050'' WHEN N''FUEL-DOM'' THEN N''4050'' WHEN N''AGENT'' THEN N''4020'' WHEN N''PICKUP'' THEN N''4030'' WHEN N''HANDLE'' THEN N''4040'' WHEN N''CLEAR'' THEN N''4040'' WHEN N''DUTY'' THEN N''1220'' WHEN N''STORAGE'' THEN N''4040'' WHEN N''PACK'' THEN N''4050'' WHEN N''COD-FEE'' THEN N''4060'' WHEN N''OTHER'' THEN N''4910'' ELSE N''4910'' END, CostAccount = CASE Code WHEN N''FRT-OUT'' THEN N''5010'' WHEN N''FRT-IN'' THEN N''5010'' WHEN N''DLV-DOM'' THEN N''5040'' WHEN N''FUEL-INT'' THEN N''5010'' WHEN N''FUEL-DOM'' THEN N''5040'' WHEN N''AGENT'' THEN N''5020'' WHEN N''PICKUP'' THEN N''5040'' WHEN N''HANDLE'' THEN N''5030'' WHEN N''CLEAR'' THEN N''5030'' WHEN N''DUTY'' THEN N''1220'' WHEN N''STORAGE'' THEN N''5030'' WHEN N''PACK'' THEN N''5050'' WHEN N''COD-FEE'' THEN N''5060'' WHEN N''OTHER'' THEN N''5060'' ELSE N''5060'' END;
INSERT INTO dbo.ChargeCodes (Code, Name, VatTreatment, AddSscl, IncomeAccount, CostAccount) SELECT N''OPENING'', N''Opening balance'', N''Outside'', 0, N''3090'', N''3090'' WHERE NOT EXISTS (SELECT 1 FROM dbo.ChargeCodes WHERE Code = N''OPENING'');
ALTER TABLE dbo.ChargeCodes DROP CONSTRAINT DF_ChargeCodes_Income;
ALTER TABLE dbo.ChargeCodes DROP CONSTRAINT DF_ChargeCodes_Cost;');

CREATE TABLE dbo.Journals (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Journals PRIMARY KEY,
    Number NVARCHAR(20) NOT NULL CONSTRAINT UQ_Journals_Number UNIQUE,
    PostedOn DATE NOT NULL,
    Kind NVARCHAR(12) NOT NULL,
    DocumentId INT NULL,
    Document NVARCHAR(40) NULL,
    Details NVARCHAR(255) NOT NULL,
    ReversesId INT NULL CONSTRAINT FK_Journals_Journals REFERENCES dbo.Journals (Id),
    CreatedById INT NOT NULL CONSTRAINT FK_Journals_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL
);
CREATE INDEX IX_Journals_PostedOn ON dbo.Journals (PostedOn);
CREATE INDEX IX_Journals_Document ON dbo.Journals (Kind, DocumentId);
CREATE UNIQUE INDEX UX_Journals_Reverses ON dbo.Journals (ReversesId) WHERE ReversesId IS NOT NULL;

CREATE TABLE dbo.JournalLines (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_JournalLines PRIMARY KEY,
    JournalId INT NOT NULL CONSTRAINT FK_JournalLines_Journals REFERENCES dbo.Journals (Id),
    AccountCode NVARCHAR(10) NOT NULL CONSTRAINT FK_JournalLines_Accounts REFERENCES dbo.Accounts (Code),
    Details NVARCHAR(150) NULL,
    CustomerId INT NULL CONSTRAINT FK_JournalLines_Customers REFERENCES dbo.Customers (Id),
    UserId INT NULL CONSTRAINT FK_JournalLines_Users REFERENCES dbo.Users (Id),
    JobId INT NULL CONSTRAINT FK_JournalLines_Jobs REFERENCES dbo.Jobs (Id),
    Debit DECIMAL(16,2) NOT NULL,
    Credit DECIMAL(16,2) NOT NULL,
    CONSTRAINT CK_JournalLines_OneSide CHECK ((Debit > 0 AND Credit = 0) OR (Credit > 0 AND Debit = 0))
);
CREATE INDEX IX_JournalLines_JournalId ON dbo.JournalLines (JournalId);
CREATE INDEX IX_JournalLines_AccountCode ON dbo.JournalLines (AccountCode) INCLUDE (JournalId, Debit, Credit);
CREATE INDEX IX_JournalLines_JobId ON dbo.JournalLines (JobId) WHERE JobId IS NOT NULL;

/* Posted entries are never edited. A mistake is corrected with a reversal. */
EXEC(N'CREATE TRIGGER dbo.TR_Journals_Keep ON dbo.Journals AFTER UPDATE, DELETE AS
BEGIN SET NOCOUNT ON; IF EXISTS (SELECT 1 FROM deleted) BEGIN ROLLBACK TRANSACTION; THROW 51000, ''Posted journals cannot be changed. Post a reversal.'', 1; END END');
EXEC(N'CREATE TRIGGER dbo.TR_JournalLines_Keep ON dbo.JournalLines AFTER UPDATE, DELETE AS
BEGIN SET NOCOUNT ON; IF EXISTS (SELECT 1 FROM deleted) BEGIN ROLLBACK TRANSACTION; THROW 51000, ''Posted journals cannot be changed. Post a reversal.'', 1; END END');

COMMIT TRANSACTION;
