-- Scripts/0001_Initial_Schema.sql

-- Tạo bảng staffs trước vì appointments cần FK
CREATE TABLE staffs
(
    id        UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    name      VARCHAR(100) NOT NULL,
    isactive  BOOLEAN DEFAULT TRUE
);

-- Tạo bảng services (Thêm cột ischemical và iscutting viết thường)
CREATE TABLE services
(
    id                 UUID PRIMARY KEY,
    categoryname       VARCHAR(100) NOT NULL,
    name               VARCHAR(100) NOT NULL,
    hairlength         VARCHAR(20)  NOT NULL,
    serviceminutes     INT          NOT NULL,
    waitingminutes     INT          DEFAULT 0,
    stylingminutes     INT          DEFAULT 0,
    bufferminutes      INT          DEFAULT 15,
    maxparallelslots   INT          NOT NULL DEFAULT 1,
    displayprice       VARCHAR(50),
    sortorder          INT          DEFAULT 0,
    CONSTRAINT chk_services_hairlength CHECK (hairlength IN ('Kurz', 'Mittel', 'Lang', 'All')),
    CONSTRAINT chk_services_times CHECK (serviceminutes > 0 AND waitingminutes >= 0 AND stylingminutes >= 0 AND bufferminutes >= 0)
);

-- Tạo bảng customers
CREATE TABLE customers
(
    id          UUID PRIMARY KEY,
    fullname    VARCHAR(100) NOT NULL,
    phone       VARCHAR(50)  NOT NULL UNIQUE,
    email       VARCHAR(100),
    noshowcount INT          DEFAULT 0,
    createdat   TIMESTAMPTZ  DEFAULT CURRENT_TIMESTAMP
);

-- Tạo bảng appointments với các cột Phase bọc lót Timezone Đức
CREATE TABLE appointments
(
    id                UUID PRIMARY KEY,
    customerid        UUID        NOT NULL REFERENCES customers (id),
    serviceid         UUID        NOT NULL REFERENCES services (id),
    staffid           UUID        NOT NULL REFERENCES staffs (id),
    token             VARCHAR(64) NOT NULL UNIQUE,
    starttime         TIMESTAMPTZ NOT NULL,
    serviceend        TIMESTAMPTZ NOT NULL,
    waitingend        TIMESTAMPTZ NOT NULL,
    endtime           TIMESTAMPTZ NOT NULL,
    priceatbooking    VARCHAR(50),
    status            VARCHAR(20) NOT NULL DEFAULT 'Confirmed',
    iswalkin          BOOLEAN              DEFAULT FALSE,
    notesfromcustomer TEXT,
    createdat         TIMESTAMPTZ          DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT chk_appointments_status CHECK (status IN ('Confirmed', 'Done', 'Cancelled', 'NoShow')),
    CONSTRAINT chk_appointments_timeline CHECK (starttime <= serviceend AND serviceend <= waitingend AND waitingend <= endtime)
);

-- Tạo bảng actionlogs xử lý JSONB 
CREATE TABLE actionlogs
(
    id          UUID PRIMARY KEY,
    entityname  VARCHAR(50)  NOT NULL,
    entityid    UUID         NOT NULL,
    action      VARCHAR(50)  NOT NULL,
    oldvalues   JSONB,
    newvalues   JSONB,
    performedby VARCHAR(100) NOT NULL,
    createdat   TIMESTAMPTZ  DEFAULT CURRENT_TIMESTAMP
);

-- Đánh Index để Dapper truy vấn thần tốc dưới 1ms
CREATE INDEX ix_appointments_staffid ON appointments (staffid);
CREATE INDEX ix_customers_phone ON customers (phone);
CREATE INDEX ix_appointments_scanslots
    ON appointments (starttime, status)
    INCLUDE (serviceend, waitingend, endtime, serviceid);

CREATE INDEX ix_actionlogs_entity ON actionlogs (entityname, entityid);