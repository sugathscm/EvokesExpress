/* EvokesExpress, part 5: agents and suppliers, charge codes, rate cards and the charges on a job. Run once, after 003. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

/* Customers, agents and suppliers share this table, because one company can be all three. */
ALTER TABLE dbo.Customers ADD
    Code NVARCHAR(12) NULL,
    ContactPerson NVARCHAR(120) NULL,
    Mobile NVARCHAR(40) NULL,
    City NVARCHAR(80) NULL,
    PostalCode NVARCHAR(20) NULL,
    CountryCode NVARCHAR(2) NOT NULL CONSTRAINT DF_Customers_Country DEFAULT N'LK' CONSTRAINT FK_Customers_Countries REFERENCES dbo.Countries (Code),
    RegistrationNumber NVARCHAR(40) NULL,
    BillingCurrency NVARCHAR(3) NOT NULL CONSTRAINT DF_Customers_Currency DEFAULT N'LKR' CONSTRAINT FK_Customers_Currencies REFERENCES dbo.Currencies (Code),
    BillingModel NVARCHAR(10) NOT NULL CONSTRAINT DF_Customers_BillingModel DEFAULT N'Credit' CONSTRAINT CK_Customers_BillingModel CHECK (BillingModel IN (N'Credit', N'Cash')),
    CreditLimit DECIMAL(14,2) NOT NULL CONSTRAINT DF_Customers_CreditLimit DEFAULT 0 CONSTRAINT CK_Customers_CreditLimit CHECK (CreditLimit >= 0),
    CreditDays INT NOT NULL CONSTRAINT DF_Customers_CreditDays DEFAULT 30 CONSTRAINT CK_Customers_CreditDays CHECK (CreditDays BETWEEN 0 AND 365),
    Network NVARCHAR(80) NULL,
    MainAirport NVARCHAR(3) NULL CONSTRAINT FK_Customers_Airports REFERENCES dbo.Airports (Code),
    BankDetails NVARCHAR(500) NULL,
    Notes NVARCHAR(500) NULL,
    IsCustomer BIT NOT NULL CONSTRAINT DF_Customers_IsCustomer DEFAULT 1,
    IsAgent BIT NOT NULL CONSTRAINT DF_Customers_IsAgent DEFAULT 0,
    IsSupplier BIT NOT NULL CONSTRAINT DF_Customers_IsSupplier DEFAULT 0;

EXEC(N'WITH numbered AS (SELECT Code, ROW_NUMBER() OVER (ORDER BY Id) AS n FROM dbo.Customers)
UPDATE numbered SET Code = N''C'' + RIGHT(N''0000'' + CAST(n AS NVARCHAR(10)), CASE WHEN n > 9999 THEN 10 ELSE 4 END);
INSERT INTO dbo.NumberSeries (Name, LastNumber) SELECT N''C'', COUNT(*) FROM dbo.Customers;
ALTER TABLE dbo.Customers ALTER COLUMN Code NVARCHAR(12) NOT NULL;
ALTER TABLE dbo.Customers ADD CONSTRAINT UQ_Customers_Code UNIQUE (Code);
ALTER TABLE dbo.Customers ADD CONSTRAINT CK_Customers_Kind CHECK (IsCustomer = 1 OR IsAgent = 1 OR IsSupplier = 1);');

ALTER TABLE dbo.Jobs ADD AgentId INT NULL CONSTRAINT FK_Jobs_Customers_Agent REFERENCES dbo.Customers (Id);

CREATE TABLE dbo.ChargeCodes (
    Code NVARCHAR(10) NOT NULL CONSTRAINT PK_ChargeCodes PRIMARY KEY,
    Name NVARCHAR(80) NOT NULL,
    VatTreatment NVARCHAR(10) NOT NULL CONSTRAINT CK_ChargeCodes_Vat CHECK (VatTreatment IN (N'Standard', N'Zero', N'Exempt', N'Outside')),
    AddSscl BIT NOT NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_ChargeCodes_IsActive DEFAULT 1
);
INSERT INTO dbo.ChargeCodes (Code, Name, VatTreatment, AddSscl) VALUES
(N'FRT-OUT', N'International freight, outbound', N'Zero', 0),
(N'FRT-IN', N'International freight, inbound', N'Zero', 0),
(N'DLV-DOM', N'Domestic delivery', N'Standard', 1),
(N'FUEL-INT', N'Fuel surcharge, international', N'Zero', 0),
(N'FUEL-DOM', N'Fuel surcharge, domestic', N'Standard', 1),
(N'AGENT', N'Overseas agent delivery', N'Zero', 0),
(N'PICKUP', N'Pickup', N'Standard', 1),
(N'HANDLE', N'Handling and documents', N'Standard', 1),
(N'CLEAR', N'Customs clearance fee', N'Standard', 1),
(N'DUTY', N'Customs duty and taxes paid for the customer', N'Outside', 0),
(N'STORAGE', N'Storage and warehouse rent', N'Standard', 1),
(N'PACK', N'Packing', N'Standard', 1),
(N'COD-FEE', N'COD service fee', N'Standard', 1),
(N'OTHER', N'Other service', N'Standard', 1);

CREATE TABLE dbo.RateCards (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_RateCards PRIMARY KEY,
    Name NVARCHAR(80) NOT NULL CONSTRAINT UQ_RateCards_Name UNIQUE,
    ServiceCode NVARCHAR(10) NOT NULL CONSTRAINT FK_RateCards_ServiceTypes REFERENCES dbo.ServiceTypes (Code),
    Currency NVARCHAR(3) NOT NULL CONSTRAINT FK_RateCards_Currencies REFERENCES dbo.Currencies (Code),
    FuelPercent DECIMAL(5,2) NOT NULL CONSTRAINT CK_RateCards_Fuel CHECK (FuelPercent BETWEEN 0 AND 200),
    IsDefault BIT NOT NULL,
    IsActive BIT NOT NULL,
    RowVersion ROWVERSION NOT NULL,
    CONSTRAINT CK_RateCards_Default CHECK (IsDefault = 0 OR IsActive = 1)
);
CREATE UNIQUE INDEX UX_RateCards_Default ON dbo.RateCards (ServiceCode) WHERE IsDefault = 1;

CREATE TABLE dbo.RateCardLines (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_RateCardLines PRIMARY KEY,
    RateCardId INT NOT NULL CONSTRAINT FK_RateCardLines_RateCards REFERENCES dbo.RateCards (Id),
    Zone NVARCHAR(5) NOT NULL,
    UpToKg DECIMAL(10,3) NOT NULL CONSTRAINT CK_RateCardLines_UpToKg CHECK (UpToKg > 0),
    Price DECIMAL(14,2) NOT NULL CONSTRAINT CK_RateCardLines_Price CHECK (Price >= 0),
    ExtraPerKg DECIMAL(14,2) NOT NULL CONSTRAINT CK_RateCardLines_Extra CHECK (ExtraPerKg >= 0),
    CONSTRAINT UQ_RateCardLines UNIQUE (RateCardId, Zone, UpToKg)
);

/* A customer uses these cards instead of the default ones. */
CREATE TABLE dbo.CustomerRateCards (
    CustomerId INT NOT NULL CONSTRAINT FK_CustomerRateCards_Customers REFERENCES dbo.Customers (Id),
    RateCardId INT NOT NULL CONSTRAINT FK_CustomerRateCards_RateCards REFERENCES dbo.RateCards (Id),
    CONSTRAINT PK_CustomerRateCards PRIMARY KEY (CustomerId, RateCardId)
);

CREATE TABLE dbo.JobCharges (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_JobCharges PRIMARY KEY,
    JobId INT NOT NULL CONSTRAINT FK_JobCharges_Jobs REFERENCES dbo.Jobs (Id),
    ChargeCode NVARCHAR(10) NOT NULL CONSTRAINT FK_JobCharges_ChargeCodes REFERENCES dbo.ChargeCodes (Code),
    Description NVARCHAR(150) NOT NULL,
    BillToId INT NOT NULL CONSTRAINT FK_JobCharges_Customers REFERENCES dbo.Customers (Id),
    Quantity DECIMAL(12,3) NOT NULL CONSTRAINT CK_JobCharges_Quantity CHECK (Quantity > 0),
    UnitPrice DECIMAL(14,2) NOT NULL,
    Currency NVARCHAR(3) NOT NULL CONSTRAINT FK_JobCharges_Currencies REFERENCES dbo.Currencies (Code),
    ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT CK_JobCharges_Rate CHECK (ExchangeRate > 0),
    Amount DECIMAL(14,2) NOT NULL CONSTRAINT CK_JobCharges_Amount CHECK (Amount > 0),
    VatTreatment NVARCHAR(10) NOT NULL,
    AddSscl BIT NOT NULL,
    FromRateCard BIT NOT NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_JobCharges_Users REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL
);
CREATE INDEX IX_JobCharges_JobId ON dbo.JobCharges (JobId);
CREATE INDEX IX_JobCharges_BillToId ON dbo.JobCharges (BillToId);

COMMIT TRANSACTION;
