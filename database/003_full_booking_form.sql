/* EvokesExpress, part 4: currencies, and the flight, customs and payment details of a job. Run once, after 002. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE dbo.Currencies (
    Code NVARCHAR(3) NOT NULL CONSTRAINT PK_Currencies PRIMARY KEY,
    Name NVARCHAR(60) NOT NULL,
    RateToLkr DECIMAL(18,6) NULL CONSTRAINT CK_Currencies_Rate CHECK (RateToLkr > 0),
    IsActive BIT NOT NULL CONSTRAINT DF_Currencies_IsActive DEFAULT 1,
    CONSTRAINT CK_Currencies_Lkr CHECK (Code <> N'LKR' OR (RateToLkr = 1 AND IsActive = 1))
);
/* Rates are left blank on purpose. A currency cannot be used for prices until someone enters its rate. */
INSERT INTO dbo.Currencies (Code, Name, RateToLkr) VALUES
(N'LKR', N'Sri Lankan rupee', 1), (N'USD', N'US dollar', NULL), (N'EUR', N'Euro', NULL), (N'GBP', N'Pound sterling', NULL),
(N'AED', N'UAE dirham', NULL), (N'SGD', N'Singapore dollar', NULL), (N'INR', N'Indian rupee', NULL), (N'CNY', N'Chinese yuan', NULL),
(N'JPY', N'Japanese yen', NULL), (N'AUD', N'Australian dollar', NULL), (N'CHF', N'Swiss franc', NULL), (N'SAR', N'Saudi riyal', NULL), (N'QAR', N'Qatari riyal', NULL);

ALTER TABLE dbo.Jobs ADD
    BranchId INT NULL CONSTRAINT FK_Jobs_Branches REFERENCES dbo.Branches (Id),
    CustomerReference NVARCHAR(60) NULL,
    PaymentType NVARCHAR(10) NOT NULL CONSTRAINT DF_Jobs_PaymentType DEFAULT N'Credit' CONSTRAINT CK_Jobs_PaymentType CHECK (PaymentType IN (N'Credit', N'Cash', N'Collect')),
    ShipperPhone NVARCHAR(40) NULL,
    ShipperAddress NVARCHAR(255) NULL,
    ShipperCountry NVARCHAR(2) NULL CONSTRAINT FK_Jobs_Countries_Shipper REFERENCES dbo.Countries (Code),
    OriginTownId INT NULL CONSTRAINT FK_Jobs_Towns_Origin REFERENCES dbo.Towns (Id),
    ConsigneeCountry NVARCHAR(2) NULL CONSTRAINT FK_Jobs_Countries_Consignee REFERENCES dbo.Countries (Code),
    ConsigneePostalCode NVARCHAR(20) NULL,
    DestinationTownId INT NULL CONSTRAINT FK_Jobs_Towns_Destination REFERENCES dbo.Towns (Id),
    OriginAirport NVARCHAR(3) NULL CONSTRAINT FK_Jobs_Airports_Origin REFERENCES dbo.Airports (Code),
    DestinationAirport NVARCHAR(3) NULL CONSTRAINT FK_Jobs_Airports_Destination REFERENCES dbo.Airports (Code),
    MasterAwb NVARCHAR(12) NULL,
    AirlineCode NVARCHAR(2) NULL CONSTRAINT FK_Jobs_Airlines REFERENCES dbo.Airlines (Code),
    FlightNumber NVARCHAR(10) NULL,
    FlightDate DATE NULL,
    AgentReference NVARCHAR(40) NULL,
    CusDecNumber NVARCHAR(40) NULL,
    HsCode NVARCHAR(12) NULL,
    Incoterm NVARCHAR(3) NULL,
    ContentsType NVARCHAR(10) NOT NULL CONSTRAINT DF_Jobs_ContentsType DEFAULT N'Parcel' CONSTRAINT CK_Jobs_ContentsType CHECK (ContentsType IN (N'Document', N'Parcel')),
    DeclaredValue DECIMAL(14,2) NOT NULL CONSTRAINT DF_Jobs_DeclaredValue DEFAULT 0 CONSTRAINT CK_Jobs_DeclaredValue CHECK (DeclaredValue >= 0),
    DeclaredCurrency NVARCHAR(3) NOT NULL CONSTRAINT DF_Jobs_DeclaredCurrency DEFAULT N'LKR' CONSTRAINT FK_Jobs_Currencies REFERENCES dbo.Currencies (Code),
    Remarks NVARCHAR(500) NULL;
ALTER TABLE dbo.JobPackages ADD Description NVARCHAR(100) NULL;

/* EXEC, because the column was added above in the same batch. */
EXEC(N'UPDATE dbo.Jobs SET BranchId = (SELECT MIN(Id) FROM dbo.Branches);
ALTER TABLE dbo.Jobs ALTER COLUMN BranchId INT NOT NULL;
CREATE INDEX IX_Jobs_BranchId ON dbo.Jobs (BranchId);
CREATE INDEX IX_Jobs_MasterAwb ON dbo.Jobs (MasterAwb) WHERE MasterAwb IS NOT NULL;');

COMMIT TRANSACTION;
