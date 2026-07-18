# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

SalonSaaS — a booking platform for German hair salons built on **Clean Architecture** (.NET 8) with a custom **3-Phase Scheduling Engine**. Data access uses **Dapper** (raw SQL) against **PostgreSQL**; schema is managed by **DbUp** migrations. The frontend is a **Blazor** app; a separate REST **WebApi** exposes the same functionality.

Most inline comments and console messages are written in **Vietnamese** — preserve that language when editing existing files.

## Commands

```bash
# Build the whole solution
dotnet build FriseurBooking.sln

# Run ALL tests
dotnet test FriseurBooking.sln

# Run one test project
dotnet test FriseurBooking.Domain.Tests

# Run a single test by name (filter on fully-qualified or method name)
dotnet test FriseurBooking.Domain.Tests --filter "FullyQualifiedName~BookingEngineTests"
dotnet test --filter "DisplayName~IsSlotValid"

# Run the Blazor app locally (connects directly to the DB)
dotnet run --project FriseurBooking.LandingPage/FriseurBooking.LandingPage

# Run the REST API locally (Swagger UI in Development)
dotnet run --project FriseurBooking.WebApi

# Run DB migrations manually (uses appsettings.Development.json under DEBUG)
dotnet run --project FriseurBooking.Migrator

# Full containerized stack: Postgres + migrator + Blazor app on http://localhost:8080
docker-compose up --build -d
```

### Tailwind CSS

The LandingPage compiles Tailwind v4 CSS **automatically on every build** via an MSBuild `Tailwind` target that runs `npx @tailwindcss/cli` (`app.tailwind.css` → `app.css`). This requires Node.js on the machine/image (the Dockerfile installs Node 20). To rebuild CSS by hand: `npm run build:css` inside `FriseurBooking.LandingPage/FriseurBooking.LandingPage`.

## Architecture

Dependency direction: **Domain ← Application ← Infrastructure**, with **WebApi** and **LandingPage** as interchangeable hosts. There is no HTTP hop between the LandingPage and the API — the LandingPage references Application + Infrastructure directly and talks to the database itself. Both hosts wire up identical DI in their `Program.cs`.

- **FriseurBooking.Domain** — pure business logic, no external dependencies. Entities (`Appointment`, `Customer`, `HairService`) use static factory methods (`CreateNew`, `Create`) that return `Result`/`Result<T>`. The scheduling brain lives in `Services/BookingEngine.cs` as **stateless static methods**. Errors are typed (`Errors/Error.cs`) and flow through the `Result` pattern rather than exceptions.
- **FriseurBooking.Application** — orchestration. Services (`BookingService`, `PublicCatalogService`) coordinate repositories + `BookingEngine` and own DB transactions. Input is gated by **FluentValidation** validators (`Features/Booking/Queries/*Validator.cs`), auto-registered via `AddValidatorsFromAssemblyContaining`.
- **FriseurBooking.Infrastructure** — Dapper repositories and `DbConnectionFactory` (Npgsql). `IDbConnectionFactory` is registered **Singleton**; repositories are **Scoped**.
- **FriseurBooking.Migrator** — standalone console app running DbUp. SQL lives in `Scripts/Scripts000N_*.sql` as **embedded resources**, applied in numeric order. Add new schema changes as the next numbered file; never edit an already-applied script. `EnsureDatabase` creates the DB if missing, and it retries until Postgres is reachable.
- **FriseurBooking.LandingPage** — Blazor host (`FriseurBooking.LandingPage`) + WASM client (`FriseurBooking.LandingPage.Client`), using **InteractiveServer + InteractiveWebAssembly** render modes. The booking flow is a multi-stage wizard (`Components/Booking/`) driven by a Scoped `BookingState` container and `BookingCoordinator`.

### The 3-Phase Scheduling Engine

This is the core domain concept — read `BookingEngine.cs`, `AppointmentTimeSegment.cs`, and `BookingService.cs` together before changing scheduling behavior.

- The salon day is modeled as **20 fixed blocks of 30 minutes** (`TotalBlocksInDay = 20`). Times convert to/from block indices via `AppointmentTimeSegment`.
- Each service decomposes into three phases: **Service** (active work) → **Waiting** (chemical processing, staff free) → **Styling** (active work again). This lets short appointments overlap another client's waiting phase.
- `BuildTimelines` projects existing appointments into three in-RAM load arrays: `StaffTimeLine` (total), `ChemicalTimeLine`, `CuttingTimeLine`. `IsSlotValid` then runs 8 layered rules (lead time, closing time, golden-hour placement for long services, per-lane parallel-slot caps, staff capacity `TotalStaffOnShift = 3`, anti-fragmentation) against those arrays.
- **Concurrency:** `CreateBookingAsync` re-validates the slot inside a **Serializable** DB transaction to prevent race conditions on the shared salon pool.

### Time zone handling

All appointment times are stored in Postgres as UTC `timestamptz`, but business rules run in **Europe/Berlin** local time (`IDateTimeProvider.GetBerlinNow()`). When creating bookings, request times are converted to Berlin, seconds/millis stripped, then converted back to UTC before persistence. Preserve this convert→sanitize→convert-back pattern.

## Conventions

- **Never throw for expected failures** — return `Result`/`Result<T>` with a typed `Error`. Check `IsFailure` and propagate `ErrorInfo`. Exceptions are reserved for truly exceptional cases (e.g. mid-write network loss triggers rollback + rethrow).
- Keep `BookingEngine` pure and stateless — all inputs arrive via `BookingRequestCtx` / `TimeLinesCtx` context records; no I/O in Domain.
- Tests use **xUnit + FluentAssertions + Moq**. Domain-level engine/timeline tests live in `FriseurBooking.Domain.Tests`; service/flow tests in `FriseurBooking.Tests` (see `BookingTestDataBuilder` / `GetAvailableSlots_FlowControlTests`).
- Connection strings come from `ConnectionStrings:PostgresConnection`, overridable via the env var `ConnectionStrings__PostgresConnection` (used by docker-compose/Render). Committed `appsettings.json` files carry placeholder credentials only.
