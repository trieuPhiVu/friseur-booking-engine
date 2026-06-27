-- Scripts/0001_Initial_Schema.sql

-- Tạo bảng Staffs trước vì Appointments cần FK
CREATE TABLE Staffs
(
    Id       UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    Name     VARCHAR(100) NOT NULL,
    IsActive BOOLEAN DEFAULT TRUE
);

-- Tạo bảng Services
CREATE TABLE Services
(
    Id               UUID PRIMARY KEY,
    CategoryName     VARCHAR(100) NOT NULL,
    Name             VARCHAR(100) NOT NULL,
    HairLength       VARCHAR(20)  NOT NULL,
    ServiceMinutes   INT          NOT NULL,
    WaitingMinutes   INT                   DEFAULT 0,
    StylingMinutes   INT                   DEFAULT 0,
    BufferMinutes    INT                   DEFAULT 15,
    MaxParallelSlots INT          NOT NULL DEFAULT 1,
    DisplayPrice     VARCHAR(50),
    SortOrder        INT                   DEFAULT 0,
    CONSTRAINT CHK_Services_HairLength CHECK (HairLength IN ('Kurz', 'Mittel', 'Lang', 'All')),
    CONSTRAINT CHK_Services_Times CHECK (ServiceMinutes > 0 AND WaitingMinutes >= 0 AND StylingMinutes >= 0 AND BufferMinutes >= 0)
);

-- Tạo bảng Customers
CREATE TABLE Customers
(
    Id          UUID PRIMARY KEY,
    FullName    VARCHAR(100) NOT NULL,
    Phone       VARCHAR(50)  NOT NULL UNIQUE,
    Email       VARCHAR(100),
    NoShowCount INT         DEFAULT 0,
    CreatedAt   TIMESTAMPTZ DEFAULT CURRENT_TIMESTAMP
);

-- Tạo bảng Appointments với các cột Phase bọc lót Timezone Đức
CREATE TABLE Appointments
(
    Id                UUID PRIMARY KEY,
    CustomerId        UUID        NOT NULL REFERENCES Customers (Id),
    ServiceId         UUID        NOT NULL REFERENCES Services (Id),
    StaffId           UUID        NOT NULL REFERENCES Staffs (Id),
    Token             VARCHAR(64) NOT NULL UNIQUE,
    StartTime         TIMESTAMPTZ NOT NULL,
    ServiceEnd        TIMESTAMPTZ NOT NULL,
    WaitingEnd        TIMESTAMPTZ NOT NULL,
    EndTime           TIMESTAMPTZ NOT NULL,
    PriceAtBooking    VARCHAR(50),
    Status            VARCHAR(20) NOT NULL DEFAULT 'Confirmed',
    IsWalkIn          BOOLEAN              DEFAULT FALSE,
    NotesFromCustomer TEXT,
    CreatedAt         TIMESTAMPTZ          DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT CHK_Appointments_Status CHECK (Status IN ('Confirmed', 'Done', 'Cancelled', 'NoShow')),
    CONSTRAINT CHK_Appointments_Timeline CHECK (StartTime <= ServiceEnd AND ServiceEnd <= WaitingEnd AND WaitingEnd <= EndTime)
);

-- Tạo bảng ActionLogs xử lý JSONB 
CREATE TABLE ActionLogs
(
    Id          UUID PRIMARY KEY,
    EntityName  VARCHAR(50)  NOT NULL,
    EntityId    UUID         NOT NULL,
    Action      VARCHAR(50)  NOT NULL,
    OldValues   JSONB,
    NewValues   JSONB,
    PerformedBy VARCHAR(100) NOT NULL,
    CreatedAt   TIMESTAMPTZ DEFAULT CURRENT_TIMESTAMP
);

-- Đánh Index để Dapper truy vấn thần tốc dưới 1ms
CREATE INDEX IX_Appointments_StaffId ON Appointments (StaffId);
CREATE INDEX IX_Customers_Phone ON Customers (Phone);
CREATE INDEX IX_Appointments_ScanSlots
    ON Appointments (StartTime, Status)
    INCLUDE (ServiceEnd, WaitingEnd, EndTime, ServiceId);

CREATE INDEX IX_ActionLogs_Entity ON ActionLogs (EntityName, EntityId);

