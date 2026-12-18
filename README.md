# Healthcare ERP

A multi-tenant healthcare platform for hospitals, clinics and independent consultants, with a patient app. Built as a .NET 9 modular monolith on PostgreSQL.

## Modules

| Module | Schema | Scope |
|---|---|---|
| Core | `core` | Identity, tenants, staff, patients, consents, payments and refunds, notifications, audit log, platform billing, reporting |
| Consultations | `consultations` | Online consultations: consultants, slots, chat, video, prescriptions |
| HospitalBookings | `hospital_bookings` | Outpatient: centers, departments, schedules, online and walk-in bookings, visits, queue, cash drawer |
| Accounting | `accounting` | Price lists, payers, charge items, running bills |
| Inpatient | `inpatient` | Wards and beds, admissions, transfers, discharge, vitals, medication administration, nursing handover |

Modules own their schemas, never join across them, and talk through `Erp.SharedKernel` contracts and outbox/inbox integration events. `Erp.MediaWorker` is a separate process that scans and cleans uploaded files.

## Stack

.NET 9 Minimal APIs, EF Core, PostgreSQL, SignalR, Redis-compatible cache (Valkey in compose; optional, for multiple instances), S3-compatible storage (SeaweedFS), ClamAV, Jitsi for video.

## Quick start

```bash
cp .env.example .env          # fill in every placeholder
docker compose up --build -d  # PostgreSQL, Valkey, SeaweedFS, ClamAV, media worker, API
curl http://localhost:5000/health
```

The API applies migrations on start and creates the first SuperAdmin from `.env`. Nothing secret is committed; the API refuses to start without the required secrets.

## Local development

```bash
docker compose up -d postgres
dotnet user-secrets set "Database:Password" "<POSTGRES_PASSWORD>" --project backend/src/Erp.Api
dotnet run --project backend/src/Erp.Api
```

## Tests

```bash
dotnet build backend/src/Erp.slnx
dotnet test backend/src/Erp.slnx
```

Each test run creates and drops its own database. Point the tests at another server with `ERP_TEST_DB_CONNECTION`. Tests that need ClamAV, S3 or media tools skip when those are missing.

The GitHub Actions workflow `.github/workflows/backend.yml` restores, builds with `-warnaserror`, runs the tests against a PostgreSQL service, and checks that no module has pending model changes (`dotnet ef migrations has-pending-model-changes` for every `DbContext`).

## Documentation

- [Architecture](docs/Architecture.md)
- [API integration guide](docs/API_Integration_Guide.md)
- [Error catalog](docs/API_Error_Catalog.md)
- [SignalR contract](docs/SignalR_Contract.md)
- [ERD](docs/ERD.md) and [class diagram](docs/Class_Diagram.md)
- [Deployment](docs/DOCKER_DEPLOYMENT_GUIDE.md) and [self-hosted Jitsi](docs/JITSI_SELF_HOSTING.md)
- [Postman collection](docs/api-collection/)
- [Changelog](docs/CHANGELOG.md)
