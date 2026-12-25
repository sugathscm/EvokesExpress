/* EvokesExpress, part 7: invoices, credit notes, money received and cash on delivery. Run once, after 005. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE dbo.Invoices (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Invoices PRIMARY KEY,
    Number NVARCHAR(40) NOT NULL CONSTRAINT UQ_Invoices_Number UNIQUE,
    IsTaxInvoice BIT NOT NULL,
    PartyId INT NOT NULL CONSTRAINT FK_Invoices_Customers REFERENCES dbo.Customers (Id),
    BranchId INT NOT NULL CONSTRAINT FK_Invoices_Branches REFERENCES dbo.Branches (Id),
    PostedOn DATE NOT NULL,
    SuppliedOn DATE NOT NULL,
    DueOn DATE NOT NULL,
    Currency NVARCHAR(3) NOT NULL CONSTRAINT FK_Invoices_Currencies REFERENCES dbo.Currencies (Code),
    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT CK_Invoices_Rate CHECK (ExchangeRate > 0),
    PaymentMode NVARCHAR(20) NOT NULL,
    Notes NVARCHAR(500) NULL,
    /* As they were on the day, so that a reprint never changes. */
    PartyName NVARCHAR(150) NOT NULL,
    PartyAddress NVARCHAR(400) NULL,
    PartyTin NVARCHAR(20) NULL,
    VatRate DECIMAL(5,2) NOT NULL,
    SsclRate DECIMAL(5,2) NOT NULL,
    Net DECIMAL(16,2) NOT NULL,
    Sscl DECIMAL(16,2) NOT NULL,
    Vat DECIMAL(16,2) NOT NULL,
    Total DECIMAL(16,2) NOT NULL,
    TotalLkr DECIMAL(16,2) NOT NULL,
    Settled DECIMAL(16,2) NOT NULL,
    SettledLkr DECIMAL(16,2) NOT NULL,
    IsVoid BIT NOT NULL,
    VoidReason NVARCHAR(150) NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_Invoices_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL,
    RowVersion ROWVERSION NOT NULL,
    CONSTRAINT CK_Invoices_Total CHECK (Total > 0 AND Total = Net + Sscl + Vat),
    CONSTRAINT CK_Invoices_Settled CHECK (Settled BETWEEN 0 AND Total)
);
CREATE INDEX IX_Invoices_PartyId ON dbo.Invoices (PartyId, IsVoid);
CREATE INDEX IX_Invoices_PostedOn ON dbo.Invoices (PostedOn);

CREATE TABLE dbo.InvoiceLines (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_InvoiceLines PRIMARY KEY,
    InvoiceId INT NOT NULL CONSTRAINT FK_InvoiceLines_Invoices REFERENCES dbo.Invoices (Id),
    JobId INT NULL CONSTRAINT FK_InvoiceLines_Jobs REFERENCES dbo.Jobs (Id),
    ChargeCode NVARCHAR(10) NOT NULL CONSTRAINT FK_InvoiceLines_ChargeCodes REFERENCES dbo.ChargeCodes (Code),
    Description NVARCHAR(150) NOT NULL,
    Quantity DECIMAL(12,3) NOT NULL,
    UnitPrice DECIMAL(16,2) NOT NULL,
    VatTreatment NVARCHAR(10) NOT NULL,
    IncomeAccount NVARCHAR(10) NOT NULL CONSTRAINT FK_InvoiceLines_Accounts REFERENCES dbo.Accounts (Code),
    Net DECIMAL(16,2) NOT NULL,
    Sscl DECIMAL(16,2) NOT NULL,
    Vat DECIMAL(16,2) NOT NULL,
    NetLkr DECIMAL(16,2) NOT NULL,
    SsclLkr DECIMAL(16,2) NOT NULL,
    VatLkr DECIMAL(16,2) NOT NULL
);
CREATE INDEX IX_InvoiceLines_InvoiceId ON dbo.InvoiceLines (InvoiceId);
CREATE INDEX IX_InvoiceLines_JobId ON dbo.InvoiceLines (JobId) WHERE JobId IS NOT NULL;

ALTER TABLE dbo.JobCharges ADD InvoiceId INT NULL CONSTRAINT FK_JobCharges_Invoices REFERENCES dbo.Invoices (Id);

CREATE TABLE dbo.CreditNotes (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CreditNotes PRIMARY KEY,
    Number NVARCHAR(40) NOT NULL CONSTRAINT UQ_CreditNotes_Number UNIQUE,
    InvoiceId INT NOT NULL CONSTRAINT FK_CreditNotes_Invoices REFERENCES dbo.Invoices (Id),
    PostedOn DATE NOT NULL,
    Reason NVARCHAR(150) NOT NULL,
    Net DECIMAL(16,2) NOT NULL,
    Sscl DECIMAL(16,2) NOT NULL,
    Vat DECIMAL(16,2) NOT NULL,
    Total DECIMAL(16,2) NOT NULL,
    TotalLkr DECIMAL(16,2) NOT NULL,
    IsVoid BIT NOT NULL,
    VoidReason NVARCHAR(150) NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_CreditNotes_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL,
    RowVersion ROWVERSION NOT NULL
);
CREATE INDEX IX_CreditNotes_InvoiceId ON dbo.CreditNotes (InvoiceId);

CREATE TABLE dbo.CreditNoteLines (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CreditNoteLines PRIMARY KEY,
    CreditNoteId INT NOT NULL CONSTRAINT FK_CreditNoteLines_CreditNotes REFERENCES dbo.CreditNotes (Id),
    InvoiceLineId INT NOT NULL CONSTRAINT FK_CreditNoteLines_InvoiceLines REFERENCES dbo.InvoiceLines (Id),
    Net DECIMAL(16,2) NOT NULL,
    Sscl DECIMAL(16,2) NOT NULL,
    Vat DECIMAL(16,2) NOT NULL,
    NetLkr DECIMAL(16,2) NOT NULL,
    SsclLkr DECIMAL(16,2) NOT NULL,
    VatLkr DECIMAL(16,2) NOT NULL
);
CREATE INDEX IX_CreditNoteLines_InvoiceLineId ON dbo.CreditNoteLines (InvoiceLineId);

/* Money in from customers now, and money out to suppliers in part 8. */
CREATE TABLE dbo.Payments (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Payments PRIMARY KEY,
    Number NVARCHAR(20) NOT NULL CONSTRAINT UQ_Payments_Number UNIQUE,
    IsReceipt BIT NOT NULL,
    PartyId INT NOT NULL CONSTRAINT FK_Payments_Customers REFERENCES dbo.Customers (Id),
    BranchId INT NOT NULL CONSTRAINT FK_Payments_Branches REFERENCES dbo.Branches (Id),
    PostedOn DATE NOT NULL,
    Currency NVARCHAR(3) NOT NULL CONSTRAINT FK_Payments_Currencies REFERENCES dbo.Currencies (Code),
    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT CK_Payments_Rate CHECK (ExchangeRate > 0),
    Amount DECIMAL(16,2) NOT NULL CONSTRAINT CK_Payments_Amount CHECK (Amount > 0),
    TaxWithheld DECIMAL(16,2) NOT NULL CONSTRAINT CK_Payments_Tax CHECK (TaxWithheld >= 0),
    TotalLkr DECIMAL(16,2) NOT NULL,
    Matched DECIMAL(16,2) NOT NULL,
    MatchedLkr DECIMAL(16,2) NOT NULL,
    AccountCode NVARCHAR(10) NOT NULL CONSTRAINT FK_Payments_Accounts REFERENCES dbo.Accounts (Code),
    Method NVARCHAR(20) NOT NULL,
    Reference NVARCHAR(60) NULL,
    Notes NVARCHAR(255) NULL,
    IsVoid BIT NOT NULL,
    VoidReason NVARCHAR(150) NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_Payments_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL,
    RowVersion ROWVERSION NOT NULL,
    CONSTRAINT CK_Payments_Matched CHECK (Matched BETWEEN 0 AND Amount + TaxWithheld)
);
CREATE INDEX IX_Payments_PartyId ON dbo.Payments (PartyId);

CREATE TABLE dbo.PaymentMatches (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PaymentMatches PRIMARY KEY,
    PaymentId INT NOT NULL CONSTRAINT FK_PaymentMatches_Payments REFERENCES dbo.Payments (Id),
    InvoiceId INT NULL CONSTRAINT FK_PaymentMatches_Invoices REFERENCES dbo.Invoices (Id),
    Amount DECIMAL(16,2) NOT NULL CONSTRAINT CK_PaymentMatches_Amount CHECK (Amount > 0),
    /* At the rate of the invoice. */
    AmountLkr DECIMAL(16,2) NOT NULL
);
CREATE INDEX IX_PaymentMatches_PaymentId ON dbo.PaymentMatches (PaymentId);
CREATE INDEX IX_PaymentMatches_InvoiceId ON dbo.PaymentMatches (InvoiceId) WHERE InvoiceId IS NOT NULL;

CREATE TABLE dbo.CodRemittances (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CodRemittances PRIMARY KEY,
    Number NVARCHAR(20) NOT NULL CONSTRAINT UQ_CodRemittances_Number UNIQUE,
    PartyId INT NOT NULL CONSTRAINT FK_CodRemittances_Customers REFERENCES dbo.Customers (Id),
    PostedOn DATE NOT NULL,
    Amount DECIMAL(16,2) NOT NULL CONSTRAINT CK_CodRemittances_Amount CHECK (Amount > 0),
    AccountCode NVARCHAR(10) NOT NULL CONSTRAINT FK_CodRemittances_Accounts REFERENCES dbo.Accounts (Code),
    Reference NVARCHAR(60) NULL,
    IsVoid BIT NOT NULL,
    VoidReason NVARCHAR(150) NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_CodRemittances_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL,
    RowVersion ROWVERSION NOT NULL
);

CREATE TABLE dbo.CodCollections (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CodCollections PRIMARY KEY,
    JobId INT NOT NULL CONSTRAINT FK_CodCollections_Jobs REFERENCES dbo.Jobs (Id),
    PartyId INT NOT NULL CONSTRAINT FK_CodCollections_Customers REFERENCES dbo.Customers (Id),
    PostedOn DATE NOT NULL,
    Amount DECIMAL(16,2) NOT NULL CONSTRAINT CK_CodCollections_Amount CHECK (Amount > 0),
    RemittanceId INT NULL CONSTRAINT FK_CodCollections_CodRemittances REFERENCES dbo.CodRemittances (Id),
    IsVoid BIT NOT NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_CodCollections_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL,
    RowVersion ROWVERSION NOT NULL
);
CREATE UNIQUE INDEX UX_CodCollections_JobId ON dbo.CodCollections (JobId) WHERE IsVoid = 0;

COMMIT TRANSACTION;
