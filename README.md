# Healthcare ERP Platform

An integrated digital healthcare platform built as a .NET 9 Modular Monolith backed by PostgreSQL, connecting patients, specialists and hospital doctors, reception teams, tenant administrators, and platform administrators across mobile and web applications.

---

## Active Modules Summary

The backend (`backend/src/Erp.slnx`) is organized into isolated modules inside a single PostgreSQL instance (isolated schemas, zero cross-module DB joins, communicating strictly via `Erp.SharedKernel` contracts and MediatR integration events):

| Project / Module | Schema | Key Responsibilities |
|---|---|---|
| `Erp.Api` | — | Minimal API host, JWT + Refresh Token authentication, role/policy authorization, fixed-window auth rate limiting, SignalR hub mapping (`/hubs/consultation`, `/hubs/notifications`), file storage, Jitsi video, and push notification adapters |
| `Erp.SharedKernel` | — | Shared `BaseEntity`/`IAuditable`/`ISoftDeletable`, `PagedRequest`/`PagedResult`, `ErrorResponse`, `AuditActionType`/`SubscriptionStatus` enums, cross-module interfaces (`IAuditLogService`, `ISubscriptionStatusChecker`, `IUserProvisioningService`, `IConsultantMetricsReader`, `IPushNotificationSender`, `IPaymentGateway`, `IVideoProvider`, `IFileStorageService`, `IUserLookupService`), and 13 integration events |
| `Erp.Modules.Core` | `core` | Multi-SuperAdmin IAM & governance, tenant provisioning & manual subscriptions, `TenantAdmin` staff management, `GET /api/admin/dashboard`, global `Patient` & `PatientClinicalSummary`, payment ledger with atomic `Refunding` claim & ownership-split refunds, unified `core.notifications` inbox & SignalR dispatcher, immutable `AuditLog` |
| `Erp.Modules.Consultations` | `consultations` | Unified `ConsultationSpecialization` consultant profiles, manual consultant subscriptions, calendar slots + `ExpiredSlotCleanupService`, approval-then-payment consultations, cancellation & slot release, SignalR chat, Jitsi video sessions, private attachments, unified herbal + medication prescriptions |
| `Erp.Modules.HospitalBookings` | `hospital_bookings` | Hospital centers, departments, practitioner schedule slots, configurable timed slot holds (`ExpiredHospitalSlotCleanupService`), online paid & walk-in bookings, online-slot protection, configurable reschedule/swap permissions, cancellations, clinical visits, print-ready prescriptions, visit reports, de-identified research analytics |

---

## Key Capabilities (Phases 1–3)

### 1. Multi-SuperAdmin Governance, Internal Provisioning & Subscriptions
- **Strict Role Provisioning:** Public self-registration (`/api/core/auth/register-patient`) is limited strictly to `Patient` accounts. Multi-`SuperAdmin` accounts (`/api/admin/superadmins` with self-deactivation and last-SuperAdmin protections), tenants (`/api/admin/tenants`), tenant staff (`/api/tenant/staff` & `/api/admin/users`), and consultants (`/api/admin/consultants`) are provisioned internally.
- **Manual Subscription Guard:** Hospitals (`Tenant`) and independent specialists (`ConsultantProfile`) follow `Pending`, `Active`, `Suspended`, and `Expired` states. Creating new bookings, slot holds, or schedule availability is blocked with `403 SUBSCRIPTION_INACTIVE` when inactive/expired while preserving login, read-only history, and completion of existing paid bookings.
- **Platform Overview Dashboard:** `GET /api/admin/dashboard` aggregates tenant subscriptions, consultant subscriptions (via `IConsultantMetricsReader`), expiring-within-30-days counts, and active users by role.

### 2. Multi-Specialty Consultations & Hospital Appointments
- **Unified Specialist Model:** Consultants are classified directly via `ConsultationSpecialization` (`GeneralMedicine`, `Cardiology`, `Orthopedics`, `ClinicalPharmacy`, `HerbalAndComplementaryMedicine`, and related specialties) with real-time chat, private attachments stored outside `wwwroot`, Jitsi video sessions, and unified herbal/medication prescriptions.
- **Hospital Queue, Priority & Timed Slot Holds:** Online paid bookings and reception walk-ins (`Cash`, `Card`, `POS`) coexist while protecting paid online slots (`409 ONLINE_PAID_SLOT_PROTECTED`). Configurable temporary holds (`HospitalBookings:SlotHoldMinutes`, default 15 min) are cleaned up automatically by `ExpiredHospitalSlotCleanupService`.

### 3. Cancellations, Atomic Refunds & Payment Consistency
- **24-Hour Policy:** Patient cancellations at least 24 hours before `ScheduledStartUtc` qualify for full refund (`RefundPending` online / `RefundedAtDesk` walk-in); cancellations under 24 hours retain `Paid` status with `NoRefundCancellation` audit logging. Staff/provider/admin cancellations are always refund-eligible.
- **Race-Safe Refunds & Operational Ownership Split:** `TenantAdmin` approves hospital refunds (`/api/tenant/payments`) and `Consultant` approves consultation refunds (`/api/consultations/payments`), while `SuperAdmin` retains strictly read-only oversight (`GET /api/admin/payments`). Conditional `ExecuteUpdateAsync` atomically claims payments into `PaymentStatus.Refunding` before invoking `IPaymentGateway.RefundAsync`, eliminating double-refund races and reverting cleanly on gateway failures.
- **Payment Consistency Recovery:** Post-payment slot claim failures publish `PaymentConfirmationFailedIntegrationEvent`, transitioning payments to `RequiresManualReview` and alerting operational owners.

### 4. Unified Notifications & SignalR Hubs
- **Single Notification Source (`core.notifications`):** Legacy per-module notifications are consolidated into `Core` with REST inbox endpoints (`/api/core/notifications`, `/unread-count`, `/{id}/read`, `/read-all`, soft delete) and `IPushNotificationSender` integration hooks.
- **SignalR Real-Time Hubs:**
  - `/hubs/consultation` (`ConsultationHub`) — Real-time consultation messaging, video signaling, and prescription issuance events.
  - `/hubs/notifications` (`NotificationHub`) — Authenticated `user:{userId}` real-time push of `ReceiveNotification` events for bookings, consultations, cancellations, refunds, manual reviews, and subscription updates.

---

## Platform Components

- **Backend & Services (`backend/`):** .NET 9 Minimal APIs, EF Core 9 + Npgsql, MediatR, SignalR, and PostgreSQL integration tests (`dotnet test backend/src/Erp.slnx`).
- **Mobile App (`mobile/`):** Flutter mobile application for patients and care workflows.
- **Web Portal (`web/`):** Web application for clinical, reception, tenant administration, and platform governance workflows.
- **Documentation (`docs/`):**
  - [`docs/Architecture.md`](./docs/Architecture.md) — Modular monolith design, roles/policies, event contracts, cancellation/refund state machines, and unified notifications.
  - [`docs/API_Integration_Guide.md`](./docs/API_Integration_Guide.md) — Endpoint reference, payloads, status codes, SignalR hubs, and end-to-end integration sequences.
  - [`docs/ERD.md`](./docs/ERD.md) — Isolated PostgreSQL schemas (`core`, `consultations`, `hospital_bookings`) and entity relationships.
  - [`docs/Class_Diagram.md`](./docs/Class_Diagram.md) — Domain entities, enums, `SharedKernel` interfaces, and integration events.
  - [`docs/DOCKER_DEPLOYMENT_GUIDE.md`](./docs/DOCKER_DEPLOYMENT_GUIDE.md) — Container build and deployment setup.

---

## Getting Started

1. **Configure Environment:** Copy `.env.example` to `.env` and configure connection strings, JWT signing keys, and optional `SUPERADMIN_EMAIL` / `SUPERADMIN_PASSWORD` overrides.
2. **Start Services:** Run `docker compose up --build -d` to start PostgreSQL and `Erp.Api`.
3. **Run Backend Locally & Verify Tests:**
   ```bash
   dotnet build backend/src/Erp.slnx
   dotnet test backend/src/Erp.slnx
   ```
4. **Run Mobile App:** Inside `mobile/`, run `flutter pub get` and `flutter run`.
