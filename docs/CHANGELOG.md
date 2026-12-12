# Changelog

## 2026-12-12

Observability, rate limits and retention
- OpenTelemetry traces and metrics (HTTP, database, SignalR, outbox messages, background jobs) exported over OTLP when `Telemetry__OtlpEndpoint` is set; spans carry route templates and no identifiers. Console logs are JSON with the trace id outside Development.
- `GET /health/ready`: database, Redis when it is the cache provider, object storage (storage down answers `200 Degraded`). `GET /health` stays the database liveness check.
- Per-tenant API rate limit: `RateLimiting__TenantRequestsPerMinute` (3000) or the plan's new `apiRequestsPerMinute`; over it `429 TENANT_RATE_LIMITED` with `Retry-After`.
- Finished notification deliveries are deleted after `Notifications__DeliveryRetentionDays` (90).
- With Redis as the cache provider, billing changes evict the module access and plan cache on every API instance at once.
- New migration: Core `TenantApiRateLimitAndDeliveryRetention` (`tenant_plans.ApiRequestsPerMinute`, retention index on `notification_deliveries`).

Messaging and audit reliability
- The audit entry of a mutation in Accounting, Inpatient, HospitalBookings and Consultations is staged in the module's outbox with the change (`db.AddAuditEntry`), so it commits or rolls back with it; Core writes the `AuditLog` row once, with the time of the change. Reads of protected data still audit at once. Remote staff sign-out ends the session and audits it in one transaction.
- A retention job deletes processed outbox messages after 7 days and inbox records after 30 days (`Outbox__ProcessedRetentionDays`, `Outbox__InboxRetentionDays`, `Outbox__RetentionBatchSize`, `Outbox__RetentionIntervalMinutes`, `Outbox__RetentionEnabled`); dead letters are kept. An event with no handler is dead-lettered at once.
- Real-time pushes sent by an event handler are held until its commit and dropped on rollback.
- The outbox lease is renewed before each message of a batch and every outcome is recorded only by the dispatcher that holds the claim (`outbox_messages.LockedBy`).
- New migrations (all `OutboxLeaseOwnerAndRetentionIndexes`): Core, HospitalBookings, Consultations, Inpatient, Accounting; they add `outbox_messages.LockedBy` and the retention indexes.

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
