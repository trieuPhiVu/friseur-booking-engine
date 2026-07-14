# SalonSaaS & 3-Phase Booking Engine ✂️

A production-ready, highly optimized SaaS scheduling platform designed specifically for premium hair and nail salons in the German market. Built using **Clean Architecture** with a **Blazor SPA** frontend and a custom **3-Phase Scheduling Engine** designed to maximize salon chair turnover and eliminate administrative overhead.

[![Platform](https://img.shields.io/badge/Platform-Blazor%20%7C%20.NET%208.0-blueviolet)](https://dotnet.microsoft.com/)
[![Database](https://img.shields.io/badge/Database-PostgreSQL-blue)](https://www.postgresql.org/)
[![ORM](https://img.shields.io/badge/ORM-Dapper-orange)](https://github.com/DapperLib/Dapper)
[![Container](https://img.shields.io/badge/Container-Docker%20%2F%20Compose-blue)](https://www.docker.com/)
[![GDPR Compliant](https://img.shields.io/badge/GDPR-Compliant-green)](https://gdpr.eu/)

---

## 💡 The Problem & Our Core Mindset

Most traditional booking SaaS platforms (e.g., Treatwell, Planity) fail to address the actual operational dynamics of family-owned or small-scale salons in Germany:
1.  **Inefficient Stylist Utilization:** When a client gets a hair-coloring service, they occupy a calendar block for 2+ hours. However, the stylist is only actively working during the application and styling phases. The "waiting/processing" time is wasted.
2.  **Over-engineered Pricing & Tax Risks:** Rigid POS integrations force salons to comply with complex local financial regulations (**GoBD / KassenSichV**) prematurely, stalling MVP rollouts.

### Our Solution Architecture:
*   **"Strict Landing Page - Flexible Dashboard":** Customers booking online are strictly validated by the 3-phase algorithm to prevent overbooking. Internally, the Salon Admin has **"God-Mode Override"** (Drag & Drop) to overlap or force-book walk-in appointments based on real-world capacity.
*   **3-Phase Timeline Deconstruction:** Services are broken down into **Active Work 1** (Cutting/dyeing) $\rightarrow$ **Processing** (Waiting for chemicals to set) $\rightarrow$ **Active Work 2** (Washing/styling). This allows the engine to overlap appointments, booking quick haircuts (e.g., Men's cuts) during another client's chemical processing phase.
*   **Fixed-Interval Booking (30-min Blocks):** Eliminates calendar fragmentation and ensures high-density scheduling.

---

## 🛠️ System Architecture & Entity Relationship (ERD)

The database schema is built using **PostgreSQL**, mapped via **Dapper** for raw SQL performance, and managed using **DbUp** for ordered database migrations.

```mermaid
erDiagram
    Staffs {
        uuid Id PK
        varchar Name
        boolean IsActive
    }
    Services {
        uuid Id PK
        varchar CategoryName
        varchar Name
        varchar HairLength
        int ServiceMinutes
        int WaitingMinutes
        int StylingMinutes
        int BufferMinutes
        int MaxParallelSlots
        varchar DisplayPrice
        int SortOrder
    }
    Customers {
        uuid Id PK
        varchar FullName
        varchar Phone
        varchar Email
        int NoShowCount
        timestamptz CreatedAt
    }
    Appointments {
        uuid Id PK
        uuid CustomerId FK
        uuid ServiceId FK
        uuid StaffId FK
        varchar Token
        timestamptz StartTime
        timestamptz ServiceEnd
        timestamptz WaitingEnd
        timestamptz EndTime
        varchar PriceAtBooking
        varchar Status
        boolean IsWalkIn
        text NotesFromCustomer
        timestamptz CreatedAt
    }
    ActionLogs {
        uuid Id PK
        varchar EntityName
        uuid EntityId
        varchar Action
        jsonb OldValues
        jsonb NewValues
        varchar PerformedBy
        timestamptz CreatedAt
    }

    Customers ||--o{ Appointments : "places"
    Services ||--o{ Appointments : "belongs_to"
    Staffs ||--o{ Appointments : "assigned_to"
```
---

## 🗺️ Project Architecture & Roadmap

Rather than focusing on time-bound deadlines, the development of this platform is structured around a **three-phase progressive roadmap**—moving from a robust scheduling engine to real-time administrative controls.

### 🔌 Phase 1: Core Engine & Public APIs
*   **Database Foundations:** Spun up PostgreSQL within Docker and initialized the database schema with ordered **DbUp** migration scripts.
*   **API 1: `GET /api/public/services` (Dynamic Directory):** Fetches categorized services (`Herren`, `Damen`, `Farbe & Strähnen`) with prices dynamically adjusted based on hair lengths (`Kurz`, `Mittel`, `Lang`).
*   **API 2: `GET /api/public/booking/available-slots` (The Brain):** Calculates available 30-minute intervals. It runs an overlapping interval check comparing concurrent active phases of booked appointments against `MaxParallelSlots`.
*   **API 3: `POST /api/public/booking/create` (Atomic Commit):** Normalizes customer phone numbers (C# Regex to `+49`), computes phase timestamps (`ServiceEnd`, `WaitingEnd`, `EndTime`), and secures the reservation inside an atomic **Database Transaction** to prevent race conditions.

### 🎨 Phase 2: Client & Administrative Interfaces
*   **Responsive Client SPA:** A lightning-fast, minimalist landing page with a multi-step booking wizard where clients select services, hair length, and secure a real-time available time slot.
*   **Admin Dashboard (MudBlazor):** A highly-visual, grid-based timeline interface that maps appointments into columns grouped by active staff members.
*   **API 6: `GET /api/admin/appointments`:** Delivers flat, non-nested daily timeline payloads optimized for rapid rendering on the MudBlazor schedule board.

### ⚙️ Phase 3: "God-Mode" Admin Overrides & State Logging
*   **API 7: `POST /api/admin/appointments/walk-in`:** Grants salon managers the ability to bypass the strict slot validation engine for manual walk-ins, supporting emergency overlaps.
*   **APIs 8 & 9: Drag-and-Drop & Lifecycle Actions (`PATCH`):** Integrates MudBlazor's Drag-and-Drop capability to instantly update `StartTime` or `StaffId`. Manages appointment states (`Confirmed`, `Done`, `Cancelled`, `NoShow`), automatically incrementing the customer's `NoShowCount` if they fail to arrive.
*   **Audit Trail & Undo System (`ActionLogs`):** Tracks state diffs (`OldValues` vs `NewValues`) using PostgreSQL `JSONB` columns, enabling a structural "Undo" feature on the Admin Dashboard to recover from accidental schedule changes.

---

## 🐳 Quick Start & Docker Deployment

The application is fully containerized and configured to run a production-ready PostgreSQL instance alongside the Blazor application inside a unified Docker bridge network.

### Prerequisites

Make sure you have both **Docker** and **Docker Compose** installed on your local machine.

### Run Locally

1. Clone this repository to your local machine.
2. Open your terminal at the root directory containing your `.sln` file.
3. Run the following command:

```bash
docker-compose up --build -d
```

Once the containers are up and running:

*   **Web App Endpoint:** `http://localhost:8080`
*   **Postgres Internal Port:** `5433:5432`
*   **Database Migrations:** Executed automatically on startup via the integrated **DbUp** migration service.

## 🔒 GDPR & Legal Alignment (Germany)

Operating a digital product in Germany requires strict adherence to local laws. This platform is architected from the ground up to be fully compliant:

*   **Data Minimization (GDPR / DSGVO):** No unnecessary Personally Identifiable Information (PII) is collected or stored. Only a client's Name and a validated German Phone Number (`+49`) are required to successfully secure and track booking slots.
*   **Zero Financial Trace (GoBD & KassenSichV Immunity):**
    > ⚠️ **Compliance Note:** To bypass the complex, high-overhead regulatory burdens of German financial audit laws (**GoBD** and **KassenSichV**), this MVP intentionally does **not** process payments, handle POS checkouts, or print fiscal invoices. It operates strictly as a scheduling and capacity coordinator.