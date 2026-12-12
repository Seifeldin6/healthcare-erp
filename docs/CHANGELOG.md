# Changelog

## 2026-12-12

Build and operations
- CI workflow `.github/workflows/backend.yml`: restore, build with warnings as errors, tests on PostgreSQL 18, pending model change check for all five contexts.
- `appsettings.json` has an `Inpatient` section with the defaults of `InpatientOptions`; the unused `CensusCatchUpDays` option was removed.
- `Microsoft.IdentityModel.Tokens` and `System.IdentityModel.Tokens.Jwt` 8.25.0, with `Microsoft.Bcl.Cryptography` 10.0.16 referenced directly to clear a high-severity advisory in the transitive 10.0.2 package.
- The compose cache service runs Valkey 8 (`valkey/valkey:8-alpine`); service name, port and client are unchanged. See [DOCKER_DEPLOYMENT_GUIDE.md](DOCKER_DEPLOYMENT_GUIDE.md) for using a Redis image instead.

Payments and privacy
- A pending online booking whose card charge is running cannot be cancelled (`409 PAYMENT_IN_PROGRESS`).
- A charge captured after its booking ended is recorded for review with its transaction id.
- A refund without a transaction id is refused (`409 PAYMENT_TRANSACTION_ID_MISSING`); the gateway account holder records the id with `POST /api/v1/tenant/payments/{id}/gateway-transaction` (TenantAdmin) or `POST /api/v1/admin/payments/{id}/gateway-transaction` (SuperAdmin, consultation payments).
- Charge and refund routes answer `503 PAYMENTS_UNAVAILABLE` when no payment gateway is registered.
- Cross-tenant clinical history needs the history-sharing consent and the patient's approval of the tenant: `GET/POST /api/v1/core/patients/me/history-access` and `POST .../{tenantId}/revoke`. A confirmed online booking at a tenant approves it; files that existed before the change were grandfathered.
- Research analytics resist differencing; upload links sign the declared size; discharge AMA and death are restricted to clinicians; the consultant brief window runs from the rejection; a booking without a visit grants history only until 24 hours after its slot.
- One shared booking limit for hold, online booking and waitlist offer; upcoming confirmed bookings count.
- New migrations: Core `TenantHistoryApprovals`, Consultations `ConsultationRejectedAt`.

Family accounts
- Booking notifications of a dependent reach every guardian with an open family link, in the guardian's own inbox and channels.
- `POST /api/v1/core/patients/me/dependents`: a guardian adds a child under 18 from the app and books at once; a possible duplicate answers `409 DEPENDENT_REQUIRES_DESK_VISIT`.
- Consultations can be requested for a dependent child by a linked guardian, with the child's weight (`dependentWeightKg`).
- A file saved from a child's consultation goes to both the child's documents and the acting guardian's own documents (`dependentCopy`, optional `dependentDocumentId`); the guardian's copy stays after the link ends. `GET /api/v1/core/patients/me/documents` and `GET .../{documentId}` take `?dependentPatientId=` for a guardian with an open link.

History access
- Grandfathered cross-tenant history approvals are closed: a walk-in or desk-registered file grants nothing. Tenants with an online booking that was confirmed at some point are approved again as `SelfBooked`, except where the patient revoked them. New migrations: Core `RetireGrandfatheredHistoryApprovals`, HospitalBookings `BackfillSelfBookedApprovalsFromOnlineBookings`.

Inpatient
- `Erp.Modules.Inpatient` (schema `inpatient`): room types, wards, rooms and beds, admission requests, admission, transfer, care team, discharge, bed board, desk deposits and refunds, census stay charges, patient and guardian app view, offline feeds of beds and admissions.
- Clinical chart: vitals with NEWS2 scores and early warning alerts, medication orders and administration with duplicate-dose protection, notes, SBAR handover, tasks, procedures and consumables with charges.

Accounting foundation
- `Erp.Modules.Accounting` (schema `accounting`): billable services, payers, price lists with history, charge items, running bills; contract version 2 of `ChargeableServiceRenderedIntegrationEvent` and `ChargeableServiceVoidedIntegrationEvent`.

Reporting and front desk
- Reporting engine `/api/v1/reports/*`: report definitions per role, drill-down, asynchronous exports, saved reports, schedules, `REPORT_READY` notification.
- Front desk: desk patient registration with national ID or passport (encrypted, searchable by keyed hash), family links, merge of desk duplicates, working hours and vacations, cash drawers, follow-up visits, reminders with signed links and QR check-in, waitlist, feedback, queue display devices, receipts with gapless numbers, letterhead printing.

Platform administration
- Platform billing and module gating: module prices, tenant subscriptions, recorded payments, grace period, read-only mode, renewal reminders.
- SuperAdmin console: subscriber list, tenant detail, contacts, notes, usage, churn, CSV and XLSX exports.
- Consultant commission and weekly payouts: commission rate history, append-only ledger, statements, payout accounts encrypted at rest; consultant account status replaces the subscription.
- Notifications: delivery channels (push, email, SMS, WhatsApp) with templates stored as data, preferences, sessions per branch, registered devices.
- Legal documents and consents: versioned documents per audience, acceptances, history-sharing consent, desk-recorded paper consent.

## 2026-12-11

- Video: Jitsi (self-hosted or JaaS) with participant-specific, room-scoped, short-lived tokens; see [JITSI_SELF_HOSTING.md](JITSI_SELF_HOSTING.md).
- File storage and chat attachments: S3-compatible storage, pre-signed upload and download links, quarantine, media worker with malware scan, quotas and rate limits; see [DOCKER_DEPLOYMENT_GUIDE.md](DOCKER_DEPLOYMENT_GUIDE.md).
- API contract: versioned routes `/api/v1`, error catalog, printable documents (JSON and PDF), OpenAPI metadata, Postman collection.
- Offline sync foundation: `Idempotency-Key` handling, client-generated ids, change feeds with tombstones, `POST /api/sync/batch`.
- Hardening: tenant isolation and role checks, session revocation, SuperAdmin scope limited to aggregates, refund and payment state fixes.
