/* EvokesExpress, stage 1. SQL Server 2019. Run once on an empty database. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE dbo.Users (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
    Username NVARCHAR(50) NOT NULL CONSTRAINT UQ_Users_Username UNIQUE,
    FullName NVARCHAR(120) NOT NULL,
    Role NVARCHAR(20) NOT NULL,
    PasswordHash NVARCHAR(200) NOT NULL,
    SecurityStamp NVARCHAR(40) NOT NULL,
    MustChangePassword BIT NOT NULL,
    IsActive BIT NOT NULL,
    CreatedAt DATETIME2(0) NOT NULL
);

CREATE TABLE dbo.LoginAttempts (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_LoginAttempts PRIMARY KEY,
    Username NVARCHAR(50) NOT NULL,
    IpAddress NVARCHAR(45) NOT NULL,
    AttemptedAtUtc DATETIME2(0) NOT NULL
);
CREATE INDEX IX_LoginAttempts_Username ON dbo.LoginAttempts (Username, AttemptedAtUtc);
CREATE INDEX IX_LoginAttempts_IpAddress ON dbo.LoginAttempts (IpAddress, AttemptedAtUtc);

CREATE TABLE dbo.Customers (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Customers PRIMARY KEY,
    Name NVARCHAR(150) NOT NULL,
    Phone NVARCHAR(40) NULL,
    Email NVARCHAR(150) NULL,
    Address NVARCHAR(255) NULL,
    VatTin NVARCHAR(9) NULL,
    IsActive BIT NOT NULL,
    CreatedAt DATETIME2(0) NOT NULL,
    RowVersion ROWVERSION NOT NULL
);
CREATE INDEX IX_Customers_Name ON dbo.Customers (Name);

CREATE TABLE dbo.ServiceTypes (
    Code NVARCHAR(10) NOT NULL CONSTRAINT PK_ServiceTypes PRIMARY KEY,
    Name NVARCHAR(80) NOT NULL,
    JobType NCHAR(1) NOT NULL CONSTRAINT CK_ServiceTypes_JobType CHECK (JobType IN (N'O', N'I', N'D')),
    VolumetricDivisor INT NOT NULL CONSTRAINT CK_ServiceTypes_Divisor CHECK (VolumetricDivisor > 0),
    RoundUpToKg DECIMAL(5,2) NOT NULL CONSTRAINT CK_ServiceTypes_RoundUp CHECK (RoundUpToKg > 0)
);

CREATE TABLE dbo.StatusTypes (
    Code NVARCHAR(12) NOT NULL CONSTRAINT PK_StatusTypes PRIMARY KEY,
    SortOrder INT NOT NULL,
    Name NVARCHAR(80) NOT NULL,
    PublicText NVARCHAR(120) NOT NULL,
    JobTypes NVARCHAR(3) NOT NULL,
    Kind NVARCHAR(12) NOT NULL CONSTRAINT CK_StatusTypes_Kind CHECK (Kind IN (N'Open', N'Exception', N'Done'))
);

CREATE TABLE dbo.NumberSeries (
    Name NVARCHAR(20) NOT NULL CONSTRAINT PK_NumberSeries PRIMARY KEY,
    LastNumber INT NOT NULL
);

CREATE TABLE dbo.Jobs (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Jobs PRIMARY KEY,
    JobNumber NVARCHAR(20) NOT NULL CONSTRAINT UQ_Jobs_JobNumber UNIQUE,
    TrackingCode NVARCHAR(16) NOT NULL CONSTRAINT UQ_Jobs_TrackingCode UNIQUE,
    JobType NCHAR(1) NOT NULL CONSTRAINT CK_Jobs_JobType CHECK (JobType IN (N'O', N'I', N'D')),
    ServiceCode NVARCHAR(10) NOT NULL CONSTRAINT FK_Jobs_ServiceTypes REFERENCES dbo.ServiceTypes (Code),
    CustomerId INT NOT NULL CONSTRAINT FK_Jobs_Customers REFERENCES dbo.Customers (Id),
    JobDate DATE NOT NULL,
    ShipperName NVARCHAR(150) NOT NULL,
    Origin NVARCHAR(80) NOT NULL,
    ConsigneeName NVARCHAR(150) NOT NULL,
    ConsigneePhone NVARCHAR(40) NOT NULL,
    ConsigneeAddress NVARCHAR(255) NOT NULL,
    Destination NVARCHAR(80) NOT NULL,
    Contents NVARCHAR(200) NOT NULL,
    CodAmount DECIMAL(14,2) NOT NULL CONSTRAINT CK_Jobs_CodAmount CHECK (CodAmount >= 0),
    CourierId INT NULL CONSTRAINT FK_Jobs_Users_Courier REFERENCES dbo.Users (Id),
    Pieces INT NOT NULL,
    ActualKg DECIMAL(12,3) NOT NULL,
    VolumetricKg DECIMAL(18,3) NOT NULL,
    ChargeableKg DECIMAL(18,3) NOT NULL,
    StatusCode NVARCHAR(12) NOT NULL CONSTRAINT FK_Jobs_StatusTypes REFERENCES dbo.StatusTypes (Code),
    ReceivedBy NVARCHAR(120) NULL,
    CreatedById INT NOT NULL CONSTRAINT FK_Jobs_Users_CreatedBy REFERENCES dbo.Users (Id),
    CreatedAt DATETIME2(0) NOT NULL,
    RowVersion ROWVERSION NOT NULL
);
CREATE INDEX IX_Jobs_CourierId ON dbo.Jobs (CourierId);
CREATE INDEX IX_Jobs_CustomerId ON dbo.Jobs (CustomerId);

CREATE TABLE dbo.JobPackages (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_JobPackages PRIMARY KEY,
    JobId INT NOT NULL CONSTRAINT FK_JobPackages_Jobs REFERENCES dbo.Jobs (Id),
    Quantity INT NOT NULL,
    LengthCm DECIMAL(8,2) NOT NULL,
    WidthCm DECIMAL(8,2) NOT NULL,
    HeightCm DECIMAL(8,2) NOT NULL,
    WeightKg DECIMAL(10,3) NOT NULL
);
CREATE INDEX IX_JobPackages_JobId ON dbo.JobPackages (JobId);

CREATE TABLE dbo.JobEvents (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_JobEvents PRIMARY KEY,
    JobId INT NOT NULL CONSTRAINT FK_JobEvents_Jobs REFERENCES dbo.Jobs (Id),
    StatusCode NVARCHAR(12) NOT NULL CONSTRAINT FK_JobEvents_StatusTypes REFERENCES dbo.StatusTypes (Code),
    HappenedAt DATETIME2(0) NOT NULL,
    Location NVARCHAR(120) NOT NULL,
    Note NVARCHAR(255) NULL,
    UserId INT NOT NULL CONSTRAINT FK_JobEvents_Users REFERENCES dbo.Users (Id)
);
CREATE INDEX IX_JobEvents_JobId ON dbo.JobEvents (JobId);

CREATE TABLE dbo.AuditEntries (
    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditEntries PRIMARY KEY,
    HappenedAt DATETIME2(0) NOT NULL,
    UserId INT NULL CONSTRAINT FK_AuditEntries_Users REFERENCES dbo.Users (Id),
    Action NVARCHAR(40) NOT NULL,
    Detail NVARCHAR(255) NULL
);
CREATE INDEX IX_AuditEntries_HappenedAt ON dbo.AuditEntries (HappenedAt);

INSERT INTO dbo.ServiceTypes (Code, Name, JobType, VolumetricDivisor, RoundUpToKg) VALUES
(N'IEX-OUT', N'International express (outbound)', N'O', 5000, 0.5),
(N'ICG-OUT', N'International air cargo (outbound)', N'O', 6000, 0.5),
(N'IEX-IN', N'International express (inbound)', N'I', 5000, 0.5),
(N'ICG-IN', N'International air cargo (inbound)', N'I', 6000, 0.5),
(N'DOM-STD', N'Domestic standard delivery', N'D', 5000, 1),
(N'DOM-SDD', N'Domestic same-day delivery', N'D', 5000, 1);

INSERT INTO dbo.StatusTypes (Code, SortOrder, Name, PublicText, JobTypes, Kind) VALUES
(N'BOOKED', 10, N'Booked', N'Shipment booked', N'OID', N'Open'),
(N'PICKED', 20, N'Picked up', N'Picked up from sender', N'OD', N'Open'),
(N'HUB-IN', 30, N'Received at hub', N'Arrived at our sorting hub', N'OID', N'Open'),
(N'DEPARTED', 50, N'Departed origin airport', N'Departed from origin airport', N'OI', N'Open'),
(N'ARRIVED', 60, N'Arrived at destination airport', N'Arrived at destination airport', N'OI', N'Open'),
(N'CUS-HOLD', 72, N'Held by customs', N'Held by customs, please contact us', N'OI', N'Exception'),
(N'CLEARED', 75, N'Customs cleared', N'Released by customs', N'OI', N'Open'),
(N'OFD', 90, N'Out for delivery', N'Out for delivery', N'OID', N'Open'),
(N'ATTEMPT', 92, N'Delivery attempted', N'Delivery attempted, we will try again', N'OID', N'Exception'),
(N'DELIVERED', 100, N'Delivered', N'Delivered', N'OID', N'Done'),
(N'RTO', 110, N'Returned to sender', N'Returned to sender', N'OID', N'Done'),
(N'CANCELLED', 120, N'Cancelled', N'Shipment cancelled', N'OID', N'Done');

COMMIT TRANSACTION;
