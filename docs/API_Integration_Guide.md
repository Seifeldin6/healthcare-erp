# Healthcare ERP - API Integration Guide

How to call the API from the web apps (React) and the Flutter apps (patient app, reception desk, staff tablet): connection, authentication, conventions, routes per module with request and response shapes and policies, offline sync, and client guidance.

Related documents:
- Behavior, invariants and the reasons behind them: [Architecture.md](Architecture.md).
- Every error code with status and meaning: [API_Error_Catalog.md](API_Error_Catalog.md).
- Hubs, methods, events and payloads: [SignalR_Contract.md](SignalR_Contract.md).
- Runnable walkthrough of every main flow: `docs/api-collection/Healthcare-ERP.postman_collection.json`.

---

## 1. Connection and Authentication

### 1.1 Base URLs

| Environment | Base URL |
|---|---|
| Development | `http://localhost:5000` or `https://localhost:5001` |
| Swagger UI (Development) | `/swagger` (root `/` redirects to it) |
| OpenAPI document (Development) | `/swagger/v1/swagger.json` |
| Staging and production | Defined per deployment |
| Health check (anonymous, every environment) | `GET /health`: `200 Healthy` when the database is reachable, `503 Unhealthy` otherwise |
| Readiness (anonymous, every environment) | `GET /health/ready`: database, Redis when configured, object storage; `200 Healthy`, `200 Degraded` (storage down: file operations fail, the rest works), `503 Unhealthy`. Plain text status only |

Every signed-in staff request counts against its tenant's shared API rate (the tenant plan's `apiRequestsPerMinute`, else the platform default, 3000 per minute). Over it any route answers `429 TENANT_RATE_LIMITED` with `Retry-After` (seconds); wait and retry, and queue offline operations in `POST /api/v1/sync/batch` (each operation counts, and a refused one comes back `Failed`, retryable). Patients, independent consultants and SuperAdmin are not counted.

Browser clients outside Development must be served from an origin listed in `Cors:AllowedOrigins`; Development accepts any origin. Generate typed clients from the OpenAPI document (`openapi-generator`, `orval`, `swagger_dart_codegen`): every operation has a summary, its authorization (policy and roles), the `Idempotency-Key` header on changes, request and response schemas with examples, and an error response per status listing every code it can return.

### 1.2 Development Seeded Accounts

A Development database seeds these verified accounts. All passwords are `Password123!` (the SuperAdmin password can be set with `SUPERADMIN_PASSWORD`).

| Role | Email | Notes |
|---|---|---|
| SuperAdmin | `superadmin@erp.local` (or `SUPERADMIN_EMAIL`) | UserId `99999999-9999-9999-9999-999999999999` |
| Consultant | `consultant@erp.local` | Dr. Laila Farouk, ProfileId `55555555-5555-5555-5555-555555555555`, fee 150.00, approved and available |
| Pharmacist | `pharmacist@erp.local` | Consultant-workflow role, no consultant profile |
| Patient | `patient@erp.local` | PatientId `44444444-4444-4444-4444-444444444444` |
| TenantAdmin | `admin@erp.local` | |
| Reception | `reception@erp.local` | |
| Doctor | `doctor@erp.local` | |

The tenant of the seeded staff, consultant and pharmacist is `11111111-1111-1111-1111-111111111111`.

Development also publishes placeholder legal texts ([Legal documents and consent](#81-legal-documents-and-patient-consent)): the seeded patient, consultant, pharmacist and TenantAdmin must accept the pending versions (`pendingLegalDocuments` on login, then `POST /api/v1/legal/acceptances`) before new activity. Set `Legal:PublishPlaceholdersInDevelopment=false` to keep them as drafts.

### 1.3 Tokens and sessions

All endpoints except registration, login, refresh and the public legal routes require `Authorization: Bearer <accessToken>`. SignalR takes the token as `?access_token=<token>`.

- Access tokens live 15 minutes (`Jwt:AccessTokenMinutes`); `accessTokenExpiresAtUtc` in login, refresh and registration responses says when to refresh.
- Each token carries the user's security stamp. Every request and every hub invocation re-checks the account: a deactivated or deleted user, a role, tenant or password change, a signed-out session or a deactivated tenant ends the token at once (`401 SESSION_REVOKED`, `401 TENANT_DEACTIVATED`). A plain expired or invalid token is `401 SESSION_EXPIRED`.
- An expired or suspended subscription never ends a session: it only blocks new activity (`403 SUBSCRIPTION_INACTIVE`).
- Nothing uses cookies. Store the refresh token in secure storage, refresh near `accessTokenExpiresAtUtc` and once on `401 SESSION_EXPIRED`, and serialize refreshes: a rotated token is single use, and reusing one revokes the whole token family.
- Sign-in is rate limited (below); `401 SESSION_REVOKED` or `401 TENANT_DEACTIVATED` means stop retrying and show sign-in.

### 1.4 Versioning

- Canonical routes are `/api/v1/...`. The unversioned `/api/...` routes are permanent aliases of v1: same policies, tenant isolation, audit and idempotency keys (a key used on one form replays on the other), and both forms work inside `POST /api/sync/batch`. Routes in this guide appear in either form; use `/api/v1` in new clients.
- Every `/api` response carries `Api-Version: v1`. An unknown prefix such as `/api/v2/...` answers `404 API_VERSION_UNSUPPORTED`.
- Non-breaking in v1: new endpoints, optional request fields, response fields, enum values in responses, error codes. Clients must ignore unknown fields, tolerate unknown enum values and treat unknown `code` values as their status class.
- Breaking changes (removing or renaming a field, route or enum value, changing a type or meaning, making an optional field required, changing a status or code clients branch on) ship as `/api/v2/...` next to v1, which stays for at least 12 months after v2 is announced.
- Hubs are `/hubs/consultation` and `/hubs/notifications` (not under `/api`); `GET /health` is unversioned. The OpenAPI document lists every route under `/api/v1/...`.

### 1.5 CORS and exposed headers

Credentials mode is allowed but not needed. Browser code can read `Idempotent-Replayed`, `Api-Version`, `Location`, `Content-Disposition` (PDF file name) and `Retry-After`. Desktop and mobile clients are not subject to CORS.

---

## 2. Enum Values

All enums serialize as strings; integers are also accepted on input.

| Enum | Values |
|---|---|
| `Gender` | `Male`, `Female` |
| `BloodType` | `APositive`, `ANegative`, `BPositive`, `BNegative`, `ABPositive`, `ABNegative`, `OPositive`, `ONegative`, `Unknown` |
| `ConsultationSpecialization` | `GeneralMedicine`, `Nutrition`, `Orthopedics`, `Cardiology`, `Pulmonology`, `Dermatology`, `Pediatrics`, `InternalMedicine`, `Neurology`, `Psychiatry`, `Gynecology`, `Ophthalmology`, `ENT`, `Urology`, `ClinicalPharmacy`, `HerbalAndComplementaryMedicine`, `HerbalMedicine`, `GeneralPractice` |
| `UserRole` | `SuperAdmin`, `TenantAdmin`, `Doctor`, `Pharmacist`, `Consultant`, `Nurse`, `Reception`, `Patient` |
| `TenantType` | `Hospital`, `Clinic`, `Pharmacy` |
| `SubscriptionStatus` | `Pending`, `Active`, `Suspended`, `Expired` (tenant summary computed from its module rows; also the deprecated request field) |
| `SubscriptionPlan` | `Basic`, `Pro`, `Enterprise` (request field of `POST /api/admin/tenants`, mapped to the seeded plan codes) |
| `BillingPeriod` | `Monthly`, `Yearly` |
| `SubscriptionModuleState` | `Pending`, `Active`, `PastDue`, `Expired`, `Suspended`, `Removed` |
| `ModuleAccess` | `NotEnabled`, `ReadOnly`, `Enabled` |
| `SubscriptionPaymentMethod` / `SubscriptionPaymentStatus` | `Cash`, `BankTransfer`, `Cheque`, `Other` / `Recorded`, `Voided` |
| `SubscriberType` | `Tenant`, `Consultant`, `Pharmacy` (console route segment and filter, case-insensitive) |
| `VerificationStatus` | `PendingReview`, `Approved`, `Rejected`, `Suspended` (consultant license) |
| `ConsultantAccountStatus` | `Active`, `Suspended` |
| `LedgerEntryType` | `Earning`, `Commission`, `RefundReversal`, `CommissionReversal`, `Payout`, `PayoutReturned`, `Adjustment` |
| `LedgerEntryState` | `Pending`, `Available` |
| `PayoutStatus` | `Pending`, `Processing`, `Paid`, `Failed`, `RequiresManualReview` |
| `PayoutMethod` / `PayoutResolution` | `BankAccount`, `MobileWallet` / `Paid`, `Failed` |
| `SlotStatus`, `HospitalSlotStatus` | `Available`, `Held`, `Booked` |
| `ConsultationStatus` | `Pending`, `PendingApproval`, `Rejected`, `Expired`, `AcceptedAwaitingPayment`, `AwaitingFeeApproval`, `Confirmed`, `ActiveChat`, `InVideoCall`, `Completed`, `Cancelled` |
| `ChatSenderRole` | `Patient`, `Pharmacist`, `Consultant`, `Doctor`, `System` |
| `ChatMessageType` | `Text`, `Image`, `File`, `SystemNotice` (files also arrive as `Video` and `VoiceNote`) |
| `PrescriptionItemType` | `Herb`, `Medication` |
| `VideoProviderType` / `VideoSessionStatus` | `Jitsi`, `Agora`, `CustomWebRtc` / `Ringing`, `Active`, `Ended`, `Missed` |
| `PaymentStatus` | `Pending`, `Paid`, `Completed`, `Failed`, `RefundPending`, `Refunded`, `RequiresManualReview` |
| `RefundApprovalMode` | `AdminOnly`, `ReceptionAllowed`, `ReceptionWithApprovalCode` |
| `HospitalCenterType` | `Hospital`, `MedicalCenter`, `Clinic` |
| `BookingType` / `BookingPriority` | `Online`, `WalkIn` / `Normal`, `Urgent`, `Emergency` |
| `BookingStatus` | `PendingPayment`, `Confirmed`, `CheckedIn`, `Completed`, `Cancelled`, `NoShow` |
| `BookingPaymentMethod` | `OnlineGateway`, `Cash`, `Card`, `POS`, `FreeFollowUp` (set by the server) |
| `BookingPaymentStatus` | `Paid`, `Pending`, `RefundPending`, `Refunded`, `RefundedAtDesk` |
| `BookingHistoryAction` | `Created`, `Rescheduled`, `Swapped`, `CheckedIn`, `Completed`, `Cancelled`, `NoShow`, `PaymentConfirmed`, `DeskRefunded`, `CareTeamAssigned`, `CareTeamUnassigned`, `CalledIn`, `AttendanceConfirmed`, `PatientMerged`, `PatientMergeUndone`, `WaitlistOffered` |
| `CashDrawerShiftStatus` | `Open`, `Closed` |
| `ScheduleBlockKind` | `Vacation`, `Holiday` |
| `WaitlistStatus` | `Waiting`, `Offered`, `Booked`, `Expired`, `Cancelled` |
| `GuardianRelationship` | `Parent`, `LegalGuardian` |
| `DeviceStatus` / `DeviceKind` | `Active`, `Revoked` / `Workstation`, `QueueDisplay` |
| `BranchSource` | `RegisteredDevice`, `UserSelected`, `None` |
| `SessionEndReason` | `SignOut`, `BranchSwitched`, `RemoteSignOut`, `DeviceRevoked`, `UserRevoked`, `Expired` |
| `PushPlatform` | `Android`, `iOS`, `Web` |
| `NotificationChannel` | `Push`, `Sms`, `Email`, `WhatsApp` (and `InApp`, the inbox, which has no preference) |
| `DeliveryStatus` | `Queued`, `Sending`, `Sent`, `Failed`, `Skipped` |
| Notification category (string) | `Security`, `PaymentIssues`, `Payments`, `Bookings`, `Consultations`, `Inpatient`, `ClinicalAlerts`, `Subscription`, `Legal`, `Account`, `General`. `Security`, `PaymentIssues` and `ClinicalAlerts` are mandatory (`ClinicalAlerts`: in-app and push only) |
| `RelativePeriod` | `Today`, `Yesterday`, `Last7Days`, `Last30Days`, `ThisWeek`, `LastWeek`, `ThisMonth`, `LastMonth`, `ThisYear` (weeks start on Monday) |
| `ReportCompareTo` / `ReportFormat` / `ReportFrequency` | `PreviousPeriod`, `SamePeriodLastYear` / `Csv`, `Xlsx`, `Pdf` / `Daily`, `Weekly`, `Monthly` |
| `ReportExportStatus` | `Queued`, `Running`, `Ready`, `Failed`, `Expired` |
| Report catalog strings | scope `Tenant`, `DoctorSelf`, `Platform`; privacy class `Operational`, `Financial`, `ClinicalAggregate`, `Research`; alignment `None`, `Day`, `Month`; value kind `Count`, `Money`, `Percent`, `Minutes`, `Hours`, `Bytes`; filter type `Guid`, `Text`, `Choice` |
| `LegalDocumentType` | `TermsOfUse`, `PrivacyPolicy`, `CookiePolicy`, `HealthDataConsent`, `HistorySharingConsent`, `TelemedicineConsent`, `CancellationRefundPolicy`, `PharmacyOrderingTerms`, `TenantSubscriptionAgreement`, `ConsultantAgreement`, `PharmacyPartnerAgreement`, `AcceptableUsePolicy` |
| `LegalAudience` | `Patient`, `Tenant`, `Staff`, `Consultant`, `Pharmacy`, `Website` (`Website` texts are public and never accepted) |
| `LegalVersionStatus` / `AcceptanceChannel` | `Draft`, `Published`, `Retired` / `PatientApp`, `WebPortal`, `StaffDesk` |
| `ConsentType` / `ConsentMethod` | `HealthDataProcessing`, `HistorySharing`, `Telemedicine` / `PatientApp`, `StaffRecordedSigned`, `GuardianApp` |
| `ServiceType` | `OutpatientExamination`, `InpatientAdmissionFee`, `InpatientStay`, `InpatientProcedure`, `InpatientMedication`, `Consumable` |
| `BillingUnit` | `PerVisit`, `PerDay`, `PerProcedure`, `PerUnit`, `PerDose` |
| `PriceListKind` / `PriceListStatus` / `PayerType` | `SelfPay`, `Payer` / `Active`, `Archived` / `Insurance`, `Corporate`, `Government` |
| `PriceSource` | `PriceList`, `SlotFee`, `Override`, `Free`, `Unpriced` (null for items received in event contract version 1) |
| `SettlementStatus` / `ChargeItemStatus` / `EncounterType` | `PaidAtPointOfService`, `OnAccount` / `Active`, `Voided` / `Outpatient`, `Inpatient` |

Inpatient enums are listed with their routes in [Inpatient](#13-inpatient).

---

## 3. Conventions

### 3.1 Request validation

Every request body is checked by a validator after authentication and authorization (anonymous is still `401`, a wrong role `403`). A failure returns `400` with `ErrorResponse`: `message` is the first failure, `errors` maps each failing field (camelCase path such as `password` or `items[0].dosage`) to its messages, and `code` is `VALIDATION_ERROR` unless every failure carries the same specific code (for example `INVALID_AMOUNT`, `INVALID_DATA_FORMAT`, `INVALID_DATE_RANGE`). Shared rules: email valid (max 320 characters); phone 7 to 15 digits with an optional leading `+`; password 8 to 128 characters with a letter and a digit; names required, at most 256 characters; audit reasons at most 1000 characters. Emails are unique ignoring case and surrounding spaces, and login accepts any case.

### 3.2 Error contract

```json
{ "success": false, "statusCode": 409, "code": "EMAIL_ALREADY_EXISTS", "message": "This email address is already registered.", "errors": null, "traceId": "0HN1234567890" }
```

Branch on `code`, never on `message`; map codes to localized text in the client. English messages are concise and never contain raw exception or gateway text. Unhandled errors are `500 INTERNAL_ERROR`; concurrency conflicts `409 CONCURRENCY_CONFLICT`; unique violations `409 DUPLICATE_RESOURCE`. The full list is in [API_Error_Catalog.md](API_Error_Catalog.md).

### 3.3 Idempotency

- Send `Idempotency-Key: <key>` (8 to 128 characters: letters, digits, `.`, `_`, `:`, `-`; a GUID is fine) on every `POST`, `PUT`, `PATCH` and `DELETE`. Generate it once per user action and reuse it for every retry. It is optional on direct calls and required for every batch operation.
- Keys are scoped per signed-in user. The first final response (2xx, and 4xx other than 401, 408, 429) is stored with the request fingerprint (method, path, query, body) for `Idempotency:RetentionHours` (24). A retry with the same key and request gets the stored status, body and `Location` plus `Idempotent-Replayed: true`, and nothing runs twice. A body above `Idempotency:MaxStoredResponseBytes` (1 MB) replays with its status only.
- Same key with a different request: `422 IDEMPOTENCY_KEY_REUSED`. Same key while the first request still runs: `409 IDEMPOTENCY_KEY_IN_PROGRESS` (a claim whose request crashed is taken over after `Idempotency:InProgressTimeoutSeconds`, 120). Malformed key: `400 IDEMPOTENCY_KEY_INVALID`.
- 5xx, 401, 408, 429 and requests that end in an unhandled error (including `409 CONCURRENCY_CONFLICT` and `409 DUPLICATE_RESOURCE`) are not stored, so a retry runs again.
- The header is ignored on anonymous calls and on routes whose response carries a secret: everything under `/api/core/auth`, refund approval-code issue, `start-video`, `join-video`, device registration and key rotation, and the check-in token. Those cannot run in a batch.

### 3.4 Client-generated ids

Creates that offline devices perform accept an optional client-generated GUID so the device can reference the record before it syncs (a retry never creates twice; an existing id is `409 DUPLICATE_RESOURCE`). Where it is accepted:

- HospitalBookings: walk-in booking (`id`), clinical visit (`visitId`) and prescription items (`id`), care team assignment, cash drawer shift.
- Core: staff-recorded consent (`id`), desk-registered patient (`id`, and `id` per signed consent), family links, patient document and attachment upload requests (`documentId`, `fileId`), chat messages (`id`), subscription payments recorded by the platform administrator.
- Accounting: billable services, payers, price lists.
- Inpatient: every create (room types, wards, rooms, beds, admission requests, admissions, transfers, care team members, deposits, deposit refunds, and every clinical record).

Receipts and deposit receipts are gapless per branch and never numbered on the device: an offline record carries the device's `provisionalReceiptReference`, and the server assigns the final number when the operation is applied.

### 3.5 Change feeds

Offline staff apps keep a local copy of their scope through `GET .../sync/<collection>` feeds. Query: `cursor` (opaque, omit to start), `limit` (1 to 500, default 100, else `400 VALIDATION_ERROR`).

```json
{
  "collection": "bookings",
  "changes": [
    { "id": "8c1f...", "operation": "Upsert", "createdAt": "...", "updatedAt": "...", "deletedAt": null, "data": { "bookingNumber": "HB-20261211-1A2B3C4", "status": "CheckedIn" } },
    { "id": "51aa...", "operation": "Delete", "createdAt": "...", "updatedAt": "...", "deletedAt": "...", "data": null }
  ],
  "nextCursor": "djF8Ym9va2luZ3N8...",
  "hasMore": false,
  "serverTimeUtc": "2026-12-11T08:06:00+00:00"
}
```

- Changes are oldest first, each record once per page with its latest state. `Upsert` applies by `id`; `Delete` is a tombstone with `data: null`. Timestamps are server timestamps.
- Page while `hasMore` is true; store the last `nextCursor` and poll with it. An empty page returns the same cursor. A change becomes visible once every older write transaction has finished, so a feed can lag a moment but never skips a change.
- The cursor is bound to the caller, the collection and the scope. Another user, collection or scope, or a malformed cursor, is `400 SYNC_CURSOR_INVALID`: start again without a cursor.
- Records that leave a scope are not announced: drop bookings and slots older than the operational window (`Sync:OperationalWindowDays`, 30), and a patient's clinical records when the care relationship ends.
- `SuperAdmin` and patients get `403 FORBIDDEN` on staff feeds. Consultations are not offline features and have no feed.

| Feed | Roles | Scope and notes |
|---|---|---|
| `GET /api/hospital-bookings/sync/hospital-centers` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | Caller's tenant |
| `.../sync/departments?hospitalCenterId=` | same | Tenant or one center; unknown or another tenant's center `404 HOSPITAL_NOT_FOUND` |
| `.../sync/schedule-slots?hospitalCenterId=` | same | Slots starting within the operational window; `heldByPatientId` is not exposed |
| `.../sync/bookings?hospitalCenterId=` | same | Bookings inside the window with the open `careTeam`. A `Doctor` gets only own bookings and is the only role that receives `patientNotes`. `queuePosition` is not synced (devices compute it) |
| `.../sync/cash-drawer-shifts` | `TenantAdmin`, `Reception` (own) | |
| `.../sync/patients/{patientId}/clinical-visits` | `Doctor`, `Nurse` | One patient; needs the same care relationship as `GET .../patients/{patientId}/visits` (else `403`). Other tenants' visits only while history sharing is active and the tenant approved; the cursor records that state, so after it changes the old cursor is `400 SYNC_CURSOR_INVALID` and the device drops that patient's cached records. Audited `SyncClinicalHistory` |
| `.../sync/patients/{patientId}/visit-prescriptions` | `Doctor`, `Nurse` | Same rules; each prescription carries its current items |
| `GET /api/billing/sync/billable-services`, `/sync/price-lists`, `/sync/price-list-items` | tenant staff | Tenant scope, so an offline desk prices walk-ins ([Billing](#12-price-lists-chargeable-items-and-running-bills)) |
| `GET /api/inpatient/sync/beds`, `/sync/admissions` | tenant staff | Tenant scope, operational fields only ([Inpatient](#13-inpatient)) |

### 3.6 Batch

`POST /api/sync/batch` (any authenticated user) applies queued offline operations in order. Each operation is the HTTP call the client would have made online:

```json
{ "operations": [
  { "operationId": "0b7d...", "idempotencyKey": "op-0b7d...", "method": "POST", "path": "/api/hospital-bookings/bookings/walk-in", "body": { "patientId": "...", "paymentMethod": "Cash", "scheduleSlotId": "...", "id": "e3f1..." } },
  { "operationId": "4c2a...", "idempotencyKey": "op-4c2a...", "method": "POST", "path": "/api/hospital-bookings/bookings/e3f1.../check-in", "body": null }
] }
```

- 1 to 100 operations; `operationId` (client GUID) and `idempotencyKey` unique within the batch; `method` is `POST`, `PUT`, `PATCH` or `DELETE`; `path` is relative under `/api/` (in either version form; not `/api/core/auth/...` or `/api/sync/...`). Otherwise `400 VALIDATION_ERROR` or `400 IDEMPOTENCY_KEY_INVALID` and nothing runs.
- Each operation runs as its own request with the caller's token: policy, validation, tenant guard, audit and idempotency apply exactly as online, so the batch grants nothing extra. A failure does not stop the next operation.
- Response `{ "results": [ { "operationId", "status", "statusCode", "code", "message", "response" } ] }` in request order. `status`:
  - `Applied`: made now (`response` is the endpoint's body).
  - `Duplicate`: the same operation already ran; the stored result is returned. Resending a whole batch after a lost connection is safe.
  - `Conflict` (409): server state changed and the server rule won (`INVALID_STATUS_TRANSITION`, `SLOT_UNAVAILABLE`, `ONLINE_PAID_SLOT_PROTECTED`, `CONCURRENCY_CONFLICT`, `DUPLICATE_RESOURCE`, `IDEMPOTENCY_KEY_IN_PROGRESS`); show the user what happened.
  - `Rejected` (other 4xx): not allowed or not valid; do not retry unchanged.
  - `Failed` (5xx, 408, 429): temporary; retry later with the same key.
- Routes that ignore idempotency keys answer `Rejected` with `400 BATCH_OPERATION_NOT_SUPPORTED`. File bytes never go through the batch: queue the upload request and confirm, and upload the bytes to the signed link when online.

Offline client recipe: download and keep current a local copy with the feeds; while offline queue every change as its HTTP call with an operation id, an idempotency key and a client record id; when online upload the queue in order, resend `Failed` operations with the same keys and show `Conflict` and `Rejected` to the user. Printing works offline when the client renders its own documents from local data.

### 3.7 Paging and printable documents

List routes take `pageNumber` (1) and `pageSize` (default 20) and return `PagedResult<T>`: `items`, `pageNumber`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`.

Every printable document (queue ticket, receipt, visit report, prescription, deposit receipt, consultant statement, cash drawer report) is offered as structured JSON and as a server PDF with identical access rules. The JSON is `PrintableDocument`: `documentType`, `documentNumber`, `title`, `issuedAtUtc`, organization name, address and phone, `sections` (optional `heading`, `fields` of `label` and `value`), `footerText`, a ready thermal layout (`thermalColumns`, `thermalLines` of `text`, `align`, `bold`, each at most `thermalColumns` characters), and `letterhead` when the tenant set one (`legalName`, `email`, `taxRegistrationNumber`, `commercialRegistrationNumber`, `logoFileId`, `logoUrl`, `logoUrlExpiresAtUtc`). `?columns=48` (80 mm paper, default) or `?columns=32` (58 mm), clamped to 24 to 64. The PDF is A4, text-only Latin-1 with built-in fonts: characters outside Latin-1 such as Arabic print as `?`, so clients render Arabic and right-to-left layouts from the JSON. There is no invoice document yet; the receipt is the only financial document.

---

## 4. Authentication Routes (`/api/core/auth`)

`register-patient`, `login` and `refresh` are limited to 10 requests per minute per client IP (`429 TOO_MANY_REQUESTS`; behind a proxy the IP comes from `X-Forwarded-For` only when the proxy is in `ForwardedHeaders:KnownProxies` or `KnownNetworks`). Five failed logins for one email or phone (registered or not) lock that identifier for 15 minutes (`RateLimiting:LoginMaxFailures`, `RateLimiting:LoginLockoutMinutes`): `429 LOGIN_LOCKED` with `Retry-After`, even with the right password. A successful login resets the counter. Only `Patient` accounts self-register; every other role is provisioned through `/api/admin/*` or `/api/tenant/staff`.

### `POST /api/core/auth/register-patient`

```json
{
  "email": "sarah.patient@example.com", "phoneNumber": "+201012345678", "password": "Password123!",
  "fullName": "Sarah Ali", "nationalId": "29801011234568", "dateOfBirth": "1998-05-20",
  "gender": "Female", "bloodType": "OPositive", "weightKg": 62.5, "heightCm": 168.0,
  "emergencyContactName": "Ali Hassan", "emergencyContactPhone": "+201087654321",
  "acceptedDocumentVersionIds": ["5e0f3b52-..."], "historySharingConsent": true, "locale": "ar"
}
```

- Identity document: send `nationalId`, or `passportNumber` (5 to 20 letters and digits; spaces and dashes ignored) with `nationality` (ISO 3166-1 alpha-2, not `EG`) for a foreign patient. Both, neither, or `EG` with a passport is `400 VALIDATION_ERROR`. Numbers are stored encrypted and checked through a keyed hash: `409 NATIONAL_ID_ALREADY_EXISTS`, `409 PASSPORT_ALREADY_EXISTS` (the same passport number of another nationality is another passport), `409 EMAIL_ALREADY_EXISTS`.
- `acceptedDocumentVersionIds` (optional) are the `current` version ids the sign-up screen showed (`GET /api/v1/legal/documents?audience=Patient`); accepting a consent text also grants that consent. They are checked before the account exists: unknown, draft or other-audience `404 LEGAL_DOCUMENT_NOT_FOUND`; neither in force nor upcoming `409 LEGAL_VERSION_OUTDATED`. `historySharingConsent: true` grants the platform-wide history-sharing consent for the text in force. Without these fields everything stays pending.
- Response `200`: `{ token, userId, patientId, role, refreshToken, accessTokenExpiresAtUtc, pendingLegalDocuments }`.

### `POST /api/core/auth/register-staff` (`TenantAdmin`, `SuperAdmin`)

Provisions `TenantAdmin`, `Reception`, `Doctor` or `Nurse`: `{ email, phoneNumber, password, fullName, role, tenantId }`. A `TenantAdmin` always provisions into its own tenant (`403 FORBIDDEN` for another `tenantId`) and cannot create a `TenantAdmin`. A `SuperAdmin` must send the `tenantId` of an existing tenant: `400 TENANT_REQUIRED`, `404 TENANT_NOT_FOUND`. Response `{ userId, email, fullName, role, tenantId }`.

### `POST /api/core/auth/login`

Request `{ emailOrPhone, password, deviceKey?, branchId? }`. `deviceKey` and `branchId` are for staff clients ([Devices and branch sessions](#14-devices-branch-sessions-and-notification-channels)): a registered device's key sets the session branch and wins over `branchId`; on an unregistered device tenant staff may send `branchId`; without either the login still succeeds.

Response `200`:

```json
{
  "token": "eyJ...", "accessToken": "eyJ...", "refreshToken": "dGhp...",
  "accessTokenExpiresAtUtc": "2026-12-11T10:15:00Z",
  "userId": "3333...", "role": "Patient", "tenantId": null, "patientId": "4444...",
  "branchId": null, "branchName": null, "branchSelectionRequired": false, "sessionId": "9a4f...",
  "pendingLegalDocuments": { "documentVersionIds": ["5e0f..."], "documents": [
    { "documentId": "0c9a...", "documentType": "TermsOfUse", "audience": "Patient", "documentVersionId": "5e0f...",
      "versionNumber": 2, "titleAr": "...", "titleEn": "Terms of Use", "effectiveAtUtc": "2026-12-01T00:00:00Z",
      "kind": "Acceptance", "consentType": null, "requiredFor": "NewActivity" } ] }
}
```

`token` and `accessToken` hold the same JWT; read `accessToken`. Each login starts a new refresh token family and session (`sessionId` is the `sid` claim). `branchSelectionRequired` is true for tenant staff of a tenant with an active branch when no branch was chosen: call `POST /api/core/auth/select-branch`.

Errors: `401 INVALID_CREDENTIALS`, `403 ACCOUNT_DEACTIVATED`, `403 TENANT_DEACTIVATED`, `401 DEVICE_KEY_INVALID`, `403 DEVICE_REVOKED`, `403 DEVICE_TENANT_MISMATCH`, `403 DEVICE_NOT_FOR_SIGN_IN` (a `QueueDisplay` key), `404 BRANCH_NOT_FOUND`, `429 LOGIN_LOCKED`, `429 TOO_MANY_REQUESTS`. A subscription state never blocks login. The device key is checked after the password, and a wrong device key does not count as a failed login.

### `POST /api/core/auth/refresh`

`{ refreshToken }` rotates the token (live 30 days, single use) and returns the login response shape with a new pair. Rotation is an atomic claim: of concurrent refreshes with one token exactly one succeeds, the others get `401 INVALID_REFRESH_TOKEN`. Presenting an already rotated token more than `Auth:RefreshReuseGraceSeconds` (5) after its rotation is treated as theft: the whole family is revoked and audited. Inside the grace window a duplicate is refused without revoking. Always store the newest `refreshToken`. Refresh keeps the session of the family (same `sessionId`, branch and device); a session that only expired from idleness resumes as a new session on the same branch and device; one ended by logout, remote sign-out, a revoked device or a deactivated user is `401 INVALID_REFRESH_TOKEN`. `403 ACCOUNT_DEACTIVATED` and `403 TENANT_DEACTIVATED` as for login.

### `POST /api/core/auth/logout`

Optional `{ refreshToken?, pushToken? }`. Revokes that refresh token (every active one when omitted), ends the matching session (all open sessions when omitted) so the access token fails on the next request, and removes `pushToken`. Response `{ success: true, message }`.

### `POST /api/core/auth/select-branch` (tenant staff)

See [Devices and branch sessions](#14-devices-branch-sessions-and-notification-channels).

---

## 5. Platform Administration (`/api/admin/*`, `/api/tenant/*`)

Every `SuperAdmin` and `TenantAdmin` mutation writes an immutable `core.audit_logs` entry (actor, actor tenant, target, `actionType`, `reason`, old and new values, time).

**`SuperAdmin` never receives patient personal or clinical data.** Every response reachable by `SuperAdmin` omits patient names, emails, phones, national IDs, free-text notes and reasons, and clinical fields: booking lists and details (`patientName`, `cancellationReason`, `referralNotes`, history `notes` are `null`), visit reports (`patientName`, `diagnosis`), consultations (`patientName`, chief complaint, reasons, prescriptions, video room details), payments (`patientName`, `refundReason`) and the status response for a patient account. Only aggregates and ids remain. `SuperAdmin` never performs tenant operational mutations (bookings, slots, check-in, cancellation, refunds, visits, prescriptions, chat).

### 5.1 SuperAdmin accounts (`SuperAdmin`)

- `POST /api/admin/superadmins` `{ email, phoneNumber, password, fullName, reason? }` returns `201`.
- `GET /api/admin/superadmins?pageNumber=&pageSize=`.
- `PATCH /api/admin/superadmins/{userId}/status` `{ isActive, reason? }`: `409 CANNOT_DEACTIVATE_SELF`, `409 LAST_SUPERADMIN_PROTECTED`.
- `POST /api/admin/users` provisions `TenantAdmin`, `Doctor`, `Reception` or `Nurse` for a `tenantId`; `PATCH /api/admin/users/{userId}/status` activates or deactivates any user (same two guards for a `SuperAdmin` target).

### 5.2 Tenants (`SuperAdmin`)

- `POST /api/admin/tenants` creates a `Tenant`, its subscription and its first `TenantAdmin` in one transaction and, for `Hospital` and `Clinic`, publishes `TenantProvisionedIntegrationEvent` after commit (which creates the first center).
  ```json
  { "name": "Al-Nile Specialist Hospital", "tenantType": "Hospital", "subscriptionPlan": "Pro",
    "adminEmail": "admin@alnile.local", "adminPhoneNumber": "+201022223333", "adminPassword": "Password123!",
    "adminFullName": "Dr. Hany Adel", "subscriptionStatus": "Active",
    "subscriptionExpiresAtUtc": "2027-12-31T23:59:59Z", "enabledModulesJson": "[\"HospitalBookings\"]",
    "reason": "Annual contract signed" }
  ```
  `subscriptionPlan` picks the seeded plan of that code; `enabledModulesJson` (default `HospitalBookings`; `Inpatient` is accepted for hospitals together with `HospitalBookings`) makes the module rows; `subscriptionStatus` with `subscriptionExpiresAtUtc` sets their state and end (`Active` without a date is open-ended and flagged `isLegacyOpenEnded`). `404 PLAN_NOT_FOUND`.
- `GET /api/admin/tenants?pageNumber=&pageSize=&subscriptionStatus=&tenantType=`: `subscriptionPlan`, `subscriptionStatus` (`Suspended`; else `Active` when a module is usable; else `Expired` when one was ever active; else `Pending`) and `subscriptionExpiresAtUtc` (earliest end of an active module) are computed from the subscription.
- `POST /api/admin/tenants/{tenantId}/provision` `{ reason }` re-sends provisioning for a hospital or clinic whose center is missing (safe to repeat); `200 { tenantId, eventId }`; `404 TENANT_NOT_FOUND`, `409 TENANT_NOT_PROVISIONABLE` (pharmacy). Audited.
- `PATCH /api/admin/tenants/{tenantId}/status` `{ isActive, reason }`: deactivating ends every session of its users on the next request (`401 TENANT_DEACTIVATED`), blocks login and refresh (`403`) and revokes their refresh tokens; reactivating restores login. This differs from a subscription change, which never ends sessions.
- `PATCH /api/admin/tenants/{tenantId}/subscription` is deprecated; use [Platform billing](#9-platform-billing-and-module-gating). It maps `subscriptionStatus` (`Active` resumes and sets the date as a manual end for every module, `Pending` makes modules pending, `Suspended`, `Expired`), an optional plan change and a required `reason` onto the billing model.
- `GET /api/admin/dashboard`: tenants and consultants grouped by status with `expiringWithin30Days`, and `activeUsers` by role.
- `GET /api/admin/payments?status=RefundPending|RequiresManualReview&pageNumber=&pageSize=`: read-only oversight list (defaults to those two statuses).
- `POST /api/admin/payments/{paymentId}/gateway-transaction` `{ gatewayTransactionId, reason }`: records the reconciled gateway transaction id on a consultation payment in `RequiresManualReview` that has none (hospital booking payments are `404 PAYMENT_NOT_FOUND`); records a reference and moves no money.
- `GET /api/admin/outbox?status=DeadLettered&take=50` (take at most 200): per-module counts of `Pending`, `Processing`, `DeadLettered` messages and the latest messages (`moduleName`, `id`, `eventType`, `status`, `attempts`, `occurredAtUtc`, `nextAttemptAtUtc`, `processedAtUtc`, `deadLetteredAtUtc`, `lastError`); never payloads. `POST /api/admin/outbox/{module}/{messageId}/requeue` `{ reason }` moves a dead-lettered message back to `Pending` and delivers it (`404 OUTBOX_MESSAGE_NOT_FOUND`). Audited. Cross-module side effects normally finish before the response; if a downstream step fails the request still succeeds and the step is retried in the background, so re-read state rather than assume failure. The same holds for the audit entry of a mutation outside Core: it commits with the change and reaches the audit log when Core handles it, normally before the response.

### 5.3 Consultants (`SuperAdmin`)

Consultants pay no subscription. Commission and payouts are in [Consultant commission and payouts](#11-consultant-commission-and-payouts).

- `POST /api/admin/consultants` provisions a `Consultant` user and its `ConsultantProfile`: `{ email, phoneNumber, password, fullName, syndicateLicenseNumber, specialization, consultationFee, commissionPercent, bio, autoApprove, accountStatus?, reason }`. `commissionPercent` (0 to 100) is required (there is no default) and becomes the first audited rate. The deprecated `subscriptionStatus` field is still accepted (`Active`, `Pending` mean `Active`; `Suspended`, `Expired` mean `Suspended`) and `subscriptionExpiresAtUtc` is ignored.
- Profile responses (`ConsultantResponse`) carry `accountStatus`, `statusReason`, `statusChangedAtUtc`; the deprecated `subscriptionStatus` mirrors `accountStatus` and `subscriptionExpiresAtUtc` is always null.
- `GET /api/admin/consultants?pageNumber=&pageSize=&specialization=&accountStatus=` (the deprecated `subscriptionStatus` filter is mapped the same way).
- `PATCH /api/admin/consultants/{consultantId}/status` `{ status: "Active" | "Suspended", reason }` returns the profile; audited `UpdateConsultantStatus`; the consultant gets `CONSULTANT_STATUS_UPDATED`. A suspended consultant gets `403 CONSULTANT_SUSPENDED` on its own routes (acceptance, slot publishing, availability); a patient's new request gets the generic `400 CONSULTANT_UNAVAILABLE` and the consultant's slot calendar looks empty to everyone but the consultant; paid work and payouts of earned money continue. `404 CONSULTANT_NOT_FOUND`. The deprecated `PATCH .../{consultantId}/subscription` maps onto this route.
- `POST /api/admin/consultants/{consultantId}/verify` `{ approve, reason }` (reason required): approving also sets `isAvailableForRequests = true`, rejecting sets it to false. Audited `VerifyConsultant`.

### 5.4 TenantAdmin staff and settings (`TenantAdmin`)

- `POST /api/tenant/staff` creates `Doctor`, `Reception` or `Nurse` in the caller's tenant (any other role `403 FORBIDDEN`); `GET /api/tenant/staff?pageNumber=&pageSize=&role=&isActive=`; `PATCH /api/tenant/staff/{userId}/status` (another tenant's user `403 FORBIDDEN`).
- `PATCH /api/tenant/settings` `{ allowReceptionRescheduleOrSwap, hospitalCenterId?, reason }`.
- `GET /api/v1/tenant/staff/legal-status` ([Legal](#81-legal-documents-and-patient-consent)).

### 5.5 Refunds and payment reconciliation

The `TenantAdmin` sets the refund approval mode per tenant. Behavior and the cancellation refund rules: [Architecture.md](Architecture.md).

- `GET /api/tenant/refund-settings` returns `{ refundApprovalMode, authorizedCodeIssuers: [{ userId, fullName, role, canIssueRefundApprovalCodes }] }`; `PUT /api/tenant/refund-settings` `{ mode: AdminOnly | ReceptionAllowed | ReceptionWithApprovalCode, reason }` (default `AdminOnly`; audited).
- `PUT /api/tenant/staff/{userId}/refund-code-permission` `{ canIssueRefundApprovalCodes, reason }` grants or revokes the right to issue codes to a `Doctor` or `Nurse` of the tenant (`400 ROLE_NOT_ELIGIBLE` otherwise, `404 USER_NOT_FOUND` for another tenant's user). Revoking also revokes the user's unused codes.
- `POST /api/tenant/payments/{paymentId}/approval-codes` (policy `RefundCodeIssuer`: `TenantAdmin` or an authorized `Doctor` or `Nurse`) issues a 6-digit code for one hospital payment in `RefundPending` or `RequiresManualReview`: `201 { codeId, paymentId, code, expiresAtUtc }`. The code is returned once; valid 5 minutes, single use, bound to the payment, locked after 5 wrong attempts; a new code revokes the previous one. Errors: `403 FORBIDDEN`, `409 APPROVAL_CODE_NOT_ENABLED` (mode is not `ReceptionWithApprovalCode`), `404 PAYMENT_NOT_FOUND`, `409 INVALID_PAYMENT_STATE`.
- `GET /api/tenant/payments?status=&pageNumber=&pageSize=` (policy `TenantRefundApprove`: `TenantAdmin`, `Reception`) lists the tenant's hospital booking payments.
- `POST /api/tenant/payments/{paymentId}/approve-refund` `{ reason, approvalCode? }`. `Reception` gets `403 REFUND_APPROVAL_NOT_PERMITTED` in `AdminOnly`; in `ReceptionWithApprovalCode` a missing code is `400 APPROVAL_CODE_REQUIRED`, a wrong, expired, used, revoked or other-payment code (or one whose issuer lost authorization) `403 INVALID_APPROVAL_CODE`, a locked code `403 APPROVAL_CODE_LOCKED`. The code is used in the same transaction that claims the payment: a claim that loses a race (`409 PAYMENT_ALREADY_REFUNDED`, `INVALID_PAYMENT_STATE`) leaves the code unused, while a gateway refund that fails after the claim needs a new code. `SuperAdmin` gets `403`. The payment is claimed atomically into `Refunding`, the gateway is called with the payment id as idempotency key, and the result is `Refunded`; from the claim on, a client disconnect does not interrupt the refund. A gateway decline reverts the status and answers `409 REFUND_GATEWAY_FAILED` (never raw gateway text). A gateway error or timeout is an unknown outcome: the payment moves to `RequiresManualReview`, the refund owners get `REFUND_STUCK`, and the answer is `409 PAYMENT_REQUIRES_MANUAL_REVIEW`. Duplicates `409 PAYMENT_ALREADY_REFUNDED` or `INVALID_PAYMENT_STATE`; another tenant's payment `403 FORBIDDEN`. If the payment left `Refunding` while the gateway call ran (stuck-refund sweep, or another approver) and is not `Refunded`, the answer is `409 PAYMENT_REQUIRES_MANUAL_REVIEW`: the payment is in manual review with the gateway refund reference and nothing else changes; if another approver already completed it, `409 PAYMENT_ALREADY_REFUNDED`. Approving a payment in manual review again replays the same gateway refund (same idempotency key) and completes it once. The consultant route `POST /api/consultations/payments/{paymentId}/approve-refund` follows the same rules. Every refund route refuses a payment without a gateway transaction id (`409 PAYMENT_TRANSACTION_ID_MISSING`) before any gateway call.
- `POST /api/tenant/payments/{paymentId}/gateway-transaction` (`TenantAdmin`) `{ gatewayTransactionId, reason }` records the reconciled transaction id on a hospital payment in `RequiresManualReview` that has none (for example one from the stale-charge sweep): `404 PAYMENT_NOT_FOUND`, `409 PAYMENT_TRANSACTION_ID_ALREADY_SET`, `409 INVALID_PAYMENT_STATE`, `409 DUPLICATE_RESOURCE` (id on another payment). Audited.
- Consultation payments (`Consultant`, policy `ClinicalStaff`): `GET /api/consultations/payments?status=&pageNumber=&pageSize=` lists the caller's; `POST /api/consultations/payments/{paymentId}/approve-refund` claims and refunds (`403 FORBIDDEN` for a payment of another consultant). Besides `RefundPending` and `RequiresManualReview`, a `Paid` payment of a cancelled consultation can be refunded (a patient cancellation after the consultant started is not refunded automatically); a `Paid` payment of a consultation that is not cancelled is `409 INVALID_PAYMENT_STATE`.
- Charge and refund routes answer `503 PAYMENTS_UNAVAILABLE` when no payment gateway is registered (only the Development mock exists; a paid `POST /bookings/online` answers the same, a free follow-up still works).

---

## 6. Notifications

The inbox lives in `core.notifications`; `/hubs/notifications` pushes `ReceiveNotification` in real time ([SignalR_Contract.md](SignalR_Contract.md)). Clients should re-read state on a notification rather than rely on its text.

- `GET /api/core/notifications?unreadOnly=false&pageNumber=&pageSize=` (authenticated).
- `GET /api/core/notifications/unread-count` returns `{ unreadCount }`.
- `PATCH /api/core/notifications/{id}/read`; `PATCH /api/core/notifications/read-all`; `DELETE /api/core/notifications/{id}` (soft delete; `404 NOTIFICATION_NOT_FOUND` for missing or another user's).

Types: `BOOKING_CONFIRMED`, `BOOKING_CANCELLED`, `BOOKING_RESCHEDULED`, `BOOKINGS_SWAPPED`, `BOOKING_NO_SHOW`, `BOOKING_REMINDER` (metadata `bookingId`, `scheduledStartUtc`, `confirmToken`, `cancelToken`, `tokensExpireAtUtc`, `confirmUrl`, `cancelUrl`), `WAITLIST_SLOT_OFFERED`, `FEEDBACK_REQUESTED`, `SCHEDULE_BLOCK_CONFLICT`, `REFUND_PENDING`, `REFUND_APPROVED`, `REFUND_STUCK`, `PAYMENT_REQUIRES_MANUAL_REVIEW`, `CONSULTATION_REQUESTED`, `CONSULTATION_ACCEPTED`, `CONSULTATION_FEE_CHANGED`, `CONSULTATION_REJECTED`, `CONSULTATION_CONFIRMED`, `CONSULTATION_CANCELLED`, `CONSULTATION_EXPIRED`, `SUBSCRIPTION_UPDATED`, `SUBSCRIPTION_RENEWAL_DUE`, `SUBSCRIPTION_EXPIRED`, `CONSULTANT_STATUS_UPDATED`, `PAYOUT_PAID`, `PAYOUT_FAILED`, `PAYOUT_ACCOUNT_CHANGED`, `REPORT_READY`, inpatient types (`ADMISSION_REQUESTED`, `PATIENT_ADMITTED`, `DISCHARGE_ORDERED`, `PATIENT_DISCHARGED`, `DISCHARGE_SUMMARY_PENDING`, `HANDOVER_PENDING_ACK`) and `ClinicalAlerts` (`EWS_ESCALATION`, `MEDICATION_DUPLICATE_FLAGGED`).

Push tokens, preferences, templates and delivery counts: [Devices, branch sessions and notification channels](#14-devices-branch-sessions-and-notification-channels).

---

## 7. Patients, Consents and Documents

### 7.1 Clinical summary (`/api/core/patients`)

`GET /api/core/patients/me/clinical-summary` (patient) returns `{ patient: { id, userId, fullName, email, nationalId, dateOfBirth, gender, bloodType, weightKg, heightCm, emergencyContactName, emergencyContactPhone, nationality, passportNumber }, clinicalSummary: { id, patientId, allergiesJson, chronicConditionsJson, activeMedicationsJson, activeHerbalPrescriptionsJson, majorSurgeriesJson, lastUpdatedAtUtc, rowVersion } }`. Only this own view shows `nationalId` and `passportNumber` in full; clinicians and desks see them masked (`**********4567`, `****4567`). A foreign patient has `nationality` and `passportNumber` and a null `nationalId`.

`PUT /api/core/patients/me/clinical-summary` replaces the lists: `{ allergiesJson, chronicConditionsJson, activeMedicationsJson, majorSurgeriesJson, activeHerbalPrescriptionsJson?, expectedRowVersion? }` (each a valid JSON array). Send `expectedRowVersion` (the `rowVersion` last read): if a visit or prescription added an entry since, the answer is `409 CONCURRENCY_CONFLICT` instead of a silent overwrite; reload and merge. Returns the updated summary with the new `rowVersion`.

`GET /api/core/patients/{patientId}/clinical-summary` (`Doctor`, `Nurse`, `Consultant`, `Pharmacist`) returns the profile and the consultant brief. A relationship is checked before any lookup:
- `Doctor`: the doctor of a `Confirmed`, `CheckedIn` or `Completed` booking of the patient in the doctor's tenant, from confirmation until 30 days after the visit.
- `Nurse`: assigned (not removed) to the care team of such a booking, same window.
- `Consultant`, `Pharmacist` (and a `Doctor` with a consultant profile): a consultation with the patient with `clinicalSummaryConsentGranted`, from the request until 30 days after it was completed, cancelled, rejected or expired.

Otherwise `403 FORBIDDEN`; `SuperAdmin`, `TenantAdmin`, `Reception` and `Patient` are refused by the policy. Every read is audited (`AccessClinicalSummary`, with view `Full` or `ConsultantBrief`, `HistorySharing`, `CrossTenant`).
- Treating `Doctor` and `Nurse`: the full profile (identity numbers masked); allergies, chronic conditions, surgeries and the medications the patient typed are always returned. Medication entries from a hospital visit are returned for the caller's own tenant; entries of another tenant (or with no source) and consultation entries only while history sharing is active and the tenant is approved ([Cross-tenant history](#82-cross-tenant-history)). `clinicalSummary.otherProviderRecordsHidden: true` means entries were left out.
- Consultant brief: in `patient` only `id`, `userId`, `fullName`, `gender` and `ageYears` are filled (everything else null, `weightKg` and `weightRecordedAtUtc` only for a child whose guardian recorded them); copied medication and herbal entries keep only `Medications` or `Herbs` and `IssuedAtUtc`; `otherProviderRecordsHidden` is null.

### 7.2 Dependents (`PatientOnly`)

- `GET /api/core/patients/me/dependents` returns `[{ patientId, fullName, dateOfBirth, gender, relationship, linkedAtUtc, verifiedByDesk, createdByGuardian, lastWeightKg, lastWeightRecordedAtUtc }]`. Use `patientId` as `dependentPatientId` when booking, requesting a consultation or reading for a dependent. `lastWeightKg` is offered for confirmation on a consultation request.
- `POST /api/core/patients/me/dependents` adds a new child: `{ fullName, dateOfBirth, gender, relationship: Parent | LegalGuardian, healthDataConsentVersionId, historySharingConsentVersionId?, nationalId?, passportNumber?, nationality?, id?, linkId?, locale?, clientInfo? }`. `healthDataConsentVersionId` is the current `HealthDataConsent` text, recorded as given by the guardian. `201 { patientId, fullName, dateOfBirth, gender, relationship, linkedAtUtc, verifiedByDesk: false, createdByGuardian: true }`. Errors: `409 GUARDIANSHIP_NOT_ELIGIBLE` (caller under 18, or child 18 or older: an adult dependent is linked at a front desk), `400 NATIONAL_ID_INVALID`, `409 DEPENDENT_REQUIRES_DESK_VISIT` (the child may already be registered: same document, same name and birth date among the caller's dependents or among records without an app account; ask the guardian to visit a desk with the birth certificate; the other record is never named), `404 LEGAL_DOCUMENT_NOT_FOUND`, `409 LEGAL_VERSION_OUTDATED`, `409 DUPLICATE_RESOURCE`. Staff and `SuperAdmin` get `403`. The child has no history and cannot sign in. Linking an existing record is desk-only ([Front desk](#17-front-desk-and-patient-experience)).

### 7.3 Patient documents (`/api/core/patients/me/documents`, `PatientOnly`)

Documents the patient uploaded or saved from a consultation chat; the patient reads them, and so does a guardian with an open family link to the patient (read only, see below). Files follow the [chat attachment flow](#187-chat-attachments) with the same types and limits, a document-space quota (`Media:PatientDocumentsQuotaBytes`, 500 MB) and the patient's own storage partition.
- `POST /uploads` `{ fileName, contentType, sizeBytes, title?, durationSeconds?, documentId? }` returns `201 { documentId, upload }` (the same signed-link ticket as attachments).
- `POST /{documentId}/confirm` after the upload (`404 DOCUMENT_NOT_FOUND`).
- `GET /?pageNumber=&pageSize=` newest first (`id`, `title`, `source` `Upload` or `ConsultationChat`, `sourceConsultationId`, `file`, `createdAtUtc`); `GET /{documentId}` adds signed `links` once the file is `Ready`.
- Both `GET` routes take `?dependentPatientId=` to read a dependent's documents while the caller has an open family link to the dependent (desk-verified or created in the app); otherwise `403 DEPENDENT_NOT_LINKED`, also after the link ends. A guardian of a dependent under 18 reads the whole library; a guardian of an adult dependent reads only the copies that guardian saved from consultations (`source: "ConsultationChat"` written by the guardian's `save-to-documents`), never the adult's own documents. A document of another library, or one the guardian may not read, answers `404 DOCUMENT_NOT_FOUND`. Every such read is audited `ReadDependentRecord`. Upload, confirm and hide stay on the caller's own documents.
- `DELETE /{documentId}` hides the document (`204`): list, get and attach-from-document then answer `404 DOCUMENT_NOT_FOUND`, and it leaves the quota. The stored file is kept for `Media:HiddenDocumentRetentionDays` and then purged by a background job (nothing is purged while the setting is unset). Chat files in the medical record are never hidden or purged this way. Staff and `SuperAdmin` get `403`. Audited `HidePatientDocument`.

---

## 8. Legal Documents, Consents and Cross-Tenant History

### 8.1 Legal documents and patient consent

Legal texts are versioned per document type and audience in Arabic and English (Markdown bodies). Until a user accepts the required versions only new activity is blocked; clinical and front-desk work never is. Development publishes placeholder texts titled "DRAFT - to be replaced by a lawyer"; elsewhere they stay drafts until the platform administrator publishes real texts, so nothing is required there yet.

| Route (`/api/v1`) | Who | Notes |
|---|---|---|
| `GET /legal/documents?audience=` | Anonymous | Documents with `current` (in force) and `upcoming` (published, effective date ahead) versions: Arabic and English title and body, `contentSha256`, `isPlaceholder` |
| `GET /legal/documents/{documentId}/versions/{versionNumber}` | Anonymous | One published or retired version; draft or unknown `404 LEGAL_DOCUMENT_NOT_FOUND` |
| `GET /legal/me/pending` | Signed in | `{ documentVersionIds, documents }`, the same object as `pendingLegalDocuments` |
| `POST /legal/acceptances` | Signed in | `{ documentVersionIds (0 to 20), channel, locale: ar/en, clientInfo? }` returns `{ acceptances, pending }`; accepting again returns the existing rows; a patient accepting a consent text also grants that consent. `404 LEGAL_DOCUMENT_NOT_FOUND` (unknown, draft, `Website`, other audience), `409 LEGAL_VERSION_OUTDATED` |
| `GET /legal/me/acceptances` | Signed in | Own history, newest first |
| `GET /admin/legal/documents?audience=&documentType=` | `SuperAdmin` | All documents with all versions (drafts included), without texts |
| `POST /admin/legal/documents/{documentId}/versions` | `SuperAdmin` | `{ titleAr, titleEn, bodyAr, bodyEn }` creates the next draft (`201`); audited |
| `PUT /admin/legal/versions/{versionId}` | `SuperAdmin` | Edits a draft only (`409 LEGAL_VERSION_NOT_DRAFT`); the edited draft is no longer a placeholder |
| `POST /admin/legal/versions/{versionId}/publish` | `SuperAdmin` | `{ reason, requiresReacceptance = true, effectiveAtUtc? }`; retires the previous version; a future `effectiveAtUtc` (at most a year ahead) is a notice period; `requiresReacceptance: false` (editorial fix) keeps earlier acceptances valid. Outside Development a version that still holds the seeded placeholder text is refused (`409 LEGAL_PLACEHOLDER_NOT_PUBLISHABLE`; edit the draft first). The first version of a document, and any version with `requiresReacceptance`, is announced in the app (`LEGAL_DOCUMENT_UPDATED`) to every active user whose role must accept it. Audited |
| `GET /tenant/staff/legal-status` | `TenantAdmin` | The tenant's staff with pending document types and versions and last acceptance time; never texts |
| `GET /core/patients/me/consents`, `GET .../consents/status` | `Patient` | History; `{ patientId, healthDataProcessing, historySharing, telemedicine }`, each `{ active, grantedAtUtc, method }` |
| `POST /core/patients/me/consents` | `Patient` | `{ consentType, documentVersionId, locale?, clientInfo? }` (the version is that type's consent text, in force or upcoming); also records the acceptance; a newer version replaces the active grant |
| `POST /core/patients/me/consents/{consentType}/withdraw` | `Patient` | `404 CONSENT_NOT_FOUND` when none is active. Withdrawing `HealthDataProcessing` blocks new activity; withdrawing `HistorySharing` applies at the next history read. Records are never deleted |
| `POST /tenant/patients/{patientId}/consents` | `TenantAdmin`, `Reception` | Paper-signed consent: `{ id?, consentType (HealthDataProcessing or HistorySharing), documentVersionId, signedFormFileId?, paperReference? }` (one of the last two required); `201`; works in a batch. A `signedFormFileId` must be a `Ready` file in the tenant's partition (`404 FILE_NOT_FOUND`) |
| `GET /tenant/patients/{patientId}/consent-status` | `TenantAdmin`, `Reception` | Booleans, dates and method only |

The front desk reaches a patient through these routes only with a `Confirmed`, `CheckedIn` or `Completed` booking at its tenant inside the 30-day window (or a file at the tenant, [Front desk](#17-front-desk-and-patient-experience)); any other patient is `404 PATIENT_NOT_FOUND`.

Requirements per role (only when a version is in force): `Patient` accepts `TermsOfUse` and `PrivacyPolicy` and grants `HealthDataProcessing` (text `HealthDataConsent`) before new activity, and `Telemedicine` (`TelemedicineConsent`) before a consultation request; `TenantAdmin` accepts `TenantSubscriptionAgreement` and `AcceptableUsePolicy` (audience `Tenant`); `Doctor`, `Nurse` and `Reception` accept `AcceptableUsePolicy` (`Staff`) but are never blocked; `Consultant` and `Pharmacist` accept `ConsultantAgreement` and `AcceptableUsePolicy` (`Consultant`); `SuperAdmin` nothing.

Blocked routes answer `403 LEGAL_ACCEPTANCE_REQUIRED` (a document to accept) or `403 CONSENT_REQUIRED` (a consent to grant) with `errors.documentVersionIds`:
- patient: `POST /schedules/slots/{slotId}/hold`, `POST /bookings/online`, `POST /api/consultations` (also needs telemedicine consent), `POST /api/core/payments/checkout`, `POST /api/core/patients/me/documents/uploads`;
- consultant and pharmacist: `POST /api/consultations/{id}/accept`, `POST /api/consultations/consultants/me/slots`;
- `TenantAdmin`: staff creation and status, refund settings and code permissions, `register-staff`, hospital creation and settings, tenant settings, departments, schedule slot creation and deletion.

Pending item fields: `documentId`, `documentType`, `audience`, `documentVersionId`, `versionNumber`, `titleAr`, `titleEn`, `effectiveAtUtc`, `kind` (`Acceptance` or `Consent`), `consentType`, `requiredFor` (`NewActivity` or `ConsultationRequest`). The pending state is cached up to 5 minutes and refreshed at once on accept, grant, withdraw or publication.

### 8.2 Cross-tenant history

A treating doctor, or a nurse assigned to the booking, sees visits, diagnoses, prescriptions and medications recorded by other tenants only when the patient's `HistorySharing` consent is active and the tenant is approved. The own tenant's records and the patient-entered safety data are always shown; otherwise the clinical summary carries `otherProviderRecordsHidden: true`. A tenant is approved by the patient (or a guardian for a dependent) in the app, or by a confirmed online booking the patient (or guardian) made at that tenant in the app (recorded as a `SelfBooked` approval; after a revoke only a new confirmed online booking there approves it again). A walk-in, desk registration or link never approves by itself, and staff cannot approve on the patient's behalf. Older `Grandfathered` approvals (files that existed before approvals were introduced) are closed: tenants where the patient had an online booking that was confirmed at some point were approved again as `SelfBooked`, unless the patient had revoked them; the closed rows still appear in the list with `isActive: false`. History audit rows record `HistorySharing` and `TenantApproved`.

| Route (`/api/v1`) | Who | Notes |
|---|---|---|
| `GET /core/patients/me/history-access?dependentPatientId=` | `Patient` | `[{ id, tenantId, tenantName, source (App, SelfBooked; Grandfathered only on closed rows), grantedAtUtc, revokedAtUtc, isActive }]`; `403 DEPENDENT_NOT_LINKED` |
| `POST /core/patients/me/history-access` | `Patient` | `{ tenantId? , hospitalCenterId?, dependentPatientId? }` (exactly one of the first two; `hospitalCenterId` is the center shown on a booking). Idempotent (`200` with the active approval); audited `GrantTenantHistoryAccess`; `404 TENANT_NOT_FOUND`, `403 DEPENDENT_NOT_LINKED`; staff `403` |
| `POST /core/patients/me/history-access/{tenantId}/revoke?dependentPatientId=` | `Patient` | The tenant's clinicians see only its own records from the next read; clinical feeds then refuse the old cursor (`SYNC_CURSOR_INVALID`). Audited `RevokeTenantHistoryAccess`; `404 HISTORY_ACCESS_NOT_FOUND` |

---

## 9. Platform Billing and Module Gating

Tenants pay per module (`HospitalBookings`, `Consultations`; `Inpatient` and `Surgery` need `HospitalBookings` and are sold to hospitals only; `Pharmacy`, `Accounting`, `HR`, `Laboratory` can be priced and paid ahead of being built). Payments are received outside the system and recorded by the platform administrator. Amounts are in `Payments:Currency`. Every `SuperAdmin` mutation is audited with its reason; responses carry tenant business data only. Behavior: [Architecture.md](Architecture.md).

| Route (`/api/v1`) | Who | Notes |
|---|---|---|
| `GET /admin/billing/module-prices` | `SuperAdmin` | `{ currency, modules: [{ name, requires, allowedTenantTypes, isBuilt, currentMonthly, currentYearly }] }` |
| `GET /admin/billing/module-prices/history?module=&billingPeriod=` | `SuperAdmin` | Newest first; `effectiveToUtc` null on the current price |
| `POST /admin/billing/module-prices` | `SuperAdmin` | `{ module, billingPeriod, amount, reason }` (`201`); closes the current price. `400 INVALID_AMOUNT` when a yearly price is not below 12 monthly prices; `Core` is never priced |
| `GET /admin/billing/plans` | `SuperAdmin` | Plans with `storageQuotaBytes`, `uploadsPerMinutePerTenant`, `uploadsPerMinutePerUser`, `apiRequestsPerMinute` (null: platform default), the `effective*` values (`effectiveApiRequestsPerMinute` included), `maxBranches`, `maxActiveStaff`, `maxBeds` (reserved, not enforced), `isDefault` |
| `POST /admin/billing/plans`, `PUT .../plans/{planId}` | `SuperAdmin` | `{ code, name, storageQuotaBytes?, uploadsPerMinutePerTenant?, uploadsPerMinutePerUser?, apiRequestsPerMinute? (1 to 1000000), maxBranches?, maxActiveStaff?, maxBeds?, isDefault, reason? }`; `409 DUPLICATE_RESOURCE` for a code in use; `404 PLAN_NOT_FOUND`; a plan applies to every tenant on it at once |
| `PUT /admin/tenants/{tenantId}/plan` | `SuperAdmin` | `{ planId, reason }` |
| `GET /admin/tenants/{tenantId}/subscription` | `SuperAdmin` | `{ tenantId, tenantName, tenantType, plan, status, isSuspended, earliestPaidThroughUtc, graceDays, currency, modules: [{ module, state, access, billingPeriod, listPrice, agreedPrice, paidThroughUtc, graceEndsAtUtc, isLegacyOpenEnded, activatedAtUtc, removedAtUtc }] }` |
| `GET /admin/tenants/{tenantId}/subscription/payments` | `SuperAdmin` | Payments newest first with lines and `notes` |
| `POST /admin/tenants/{tenantId}/subscription/payments` | `SuperAdmin` | Below; `201 { payment, subscription }`; client id |
| `POST .../subscription/payments/{paymentId}/void` | `SuperAdmin` | `{ reason }`; each module's end becomes the later of its manual end and the other payments; a module left without a paid period is `Expired`. `404 SUBSCRIPTION_PAYMENT_NOT_FOUND`, `409 PAYMENT_ALREADY_VOIDED` |
| `POST .../subscription/suspend`, `/resume` | `SuperAdmin` | `{ reason }`; every module read-only while suspended |
| `POST .../subscription/modules/{module}/remove` | `SuperAdmin` | `{ reason }`; data stays, read-only; a later payment brings the module back; `404 MODULE_NOT_SUBSCRIBED` |
| `GET /admin/billing/reports/revenue?from=&to=&groupBy=month\|tenant\|module` | `SuperAdmin` | Cash basis by month of `receivedAtUtc` (UTC), voided excluded: `{ fromUtc, toUtc, groupBy, currency, total, rows: { items: [{ key, label, amount, count }] } }`; `400 INVALID_DATE_RANGE` (both required, at most 366 days) |
| `GET /admin/billing/reports/expected-income` | `SuperAdmin` | `{ currency, monthlyTotal, byModule: [{ module, tenants, monthlyAmount }], withoutAgreedPrice }` (yearly prices divided by 12) |
| `GET /admin/billing/reports/renewals?withinDays=30` | `SuperAdmin` | Active modules ending within 1 to 366 days: `{ tenantId, tenantName, module, state, paidThroughUtc, daysLeft, agreedPrice, billingPeriod }` |
| `GET /admin/billing/reports/overdue` | `SuperAdmin` | Modules whose paid period ended; `daysLeft` negative |
| `GET /tenant/subscription`, `GET /tenant/subscription/payments` | `TenantAdmin` | Own subscription (same shape) and payments (`notes` always null) |

Recording a payment:

```json
{ "id": "6f0b6a39-...", "amountReceived": 900, "method": "BankTransfer", "receivedAtUtc": "2026-12-10T09:00:00Z",
  "reference": "TRX-55821", "notes": "Paid by the finance office", "reason": "Two months of consultations",
  "lines": [ { "module": "Consultations", "billingPeriod": "Monthly", "periodsCount": 2, "discountAmount": 100 } ] }
```

- `id` is an optional client id. `receivedAtUtc` cannot be in the future. 1 to 10 lines, each module once, `periodsCount` 1 to 36.
- The list amount is the current price times `periodsCount` (`409 MODULE_PRICE_NOT_SET`). Send `discountAmount` or `agreedAmount` (or neither); when both are sent they must agree. Agreed amounts must add up to `amountReceived` (`400 INVALID_AMOUNT`).
- `409 MODULE_NOT_AVAILABLE` (module not sold to the tenant's type); `409 MODULE_DEPENDENCY_MISSING` (a required module is neither in the same payment nor active through the line's end).
- Coverage continues from the module's current end while it is paid or in its grace period, otherwise from now. Tenant admins receive `SUBSCRIPTION_UPDATED`.

### Module gating (every client)

- Each module's routes are gated by the caller's tenant. A module never subscribed answers `403 MODULE_NOT_ENABLED` to every request. A read-only module (pending, expired after the `Billing:GraceDays` grace period, suspended or removed) keeps reads, login and refresh and answers new activity (bookings, holds, slots, centers, departments, settings, accepting a consultation request) with `403 SUBSCRIPTION_INACTIVE`. Writes that finish work already started stay allowed: check-in, no-show, cancellation, refunds and approval codes, desk refund, reschedule and swap, visit completion and prescription items, care team, slot deletion; in Consultations every consultation write except accepting a request, plus availability and slot deletion. The check runs before request validation.
- Gated: every `/api/hospital-bookings/*` route, `PATCH /api/tenant/settings` and `/api/tenant/payments*` (as `HospitalBookings`); `/api/consultations/consultants/*`, `/api/consultations/{id}*`, `GET /api/consultations` and `/api/consultations/payments*` (as `Consultations`); `/api/billing/*` (as `HospitalBookings`); `/api/inpatient/*` (as `Inpatient`). Not gated: Core routes, legal routes, the herbs catalog, reports as a group (a read-only module keeps its reports), `SuperAdmin`, patients and independent consultants.
- Patient actions are gated by the target's tenant: a hold or online booking needs the center's tenant to have `HospitalBookings`; a consultation request to a tenant consultant needs that tenant's `Consultations`. `GET /api/hospital-bookings/hospitals` lists only centers that can take bookings (staff also see their own; `SuperAdmin` all); `GET /api/consultations/consultants` hides consultants of tenants whose `Consultations` cannot take requests.
- Notifications to tenant admins: `SUBSCRIPTION_UPDATED`, `SUBSCRIPTION_RENEWAL_DUE` (30, 7 and 1 days before a module ends), `SUBSCRIPTION_EXPIRED` (grace over); the last two also go to every `SuperAdmin`.
- `GET /api/v1/core/me` returns `modules: [{ name, access }]` for the caller's tenant, so clients show options (for example admission) only when the module is `Enabled`.

---

## 10. Platform Console (`SuperAdmin` only)

Routes are under `/api/v1/admin/console`. Every route answers `403 FORBIDDEN` to any other role. No response or export contains patient personal or clinical data; only tenant and consultant business data and aggregates. Behavior: [Architecture.md](Architecture.md).

| Route | Notes |
|---|---|
| `GET /summary` | `{ generatedAtUtc, tenants: { total, active, pending, suspended, expired, atRisk, withOverdueModules, renewalDue, inactive }, consultants: { total, active, suspended, ... }, pharmacies: { total }, revenue: { currency, thisMonth, previousMonth, expectedMonthlyIncome }, previousMonthChurn, consultantPayouts: { currency, withoutCommissionRate, commissionThisMonth, pendingBalances, availableBalances, failedPayoutsLast30Days, payoutsInManualReview } }`. Consultant `pending`, `expired` and `expiringWithin30Days` are always 0 |
| `GET /subscribers?type=&status=&module=&plan=&expiringWithinDays=&overdue=&inactiveDays=&atRisk=&search=&sort=&pageNumber=&pageSize=` | Paged `SubscriberRow`. `type`: `Tenant` (default), `Consultant`, `Pharmacy`. `status`: tenants `Active`, `Pending`, `Suspended`, `Expired`; consultants `Active`, `Suspended`. `module`, `plan`, `expiringWithinDays` (1 to 366), `overdue`, `atRisk` filter tenants only; `inactiveDays` 1 to 3650; `search` (max 100) matches tenant name or contact, or consultant name, email or phone. `sort`: tenants `name` (default), `createdAt`, `expiry`, `lastActivity`, `lastPayment`; consultants `createdAt`; prefix `-` for descending. `pageSize` 1 to 100. Invalid values `400 VALIDATION_ERROR` |
| `GET /subscribers/export?format=csv\|xlsx&...` | Same filters; `400 EXPORT_TOO_LARGE` above `Console:MaxExportRows` (10 000); audited `ExportConsoleData`; formula-injection safe |
| `GET /tenants/{tenantId}` | `{ profile, contacts, branches, staffCounts, subscription, payments (first 20), usage, health, notes (50 newest), notesTotal }`; `404 TENANT_NOT_FOUND` |
| `POST /tenants/{tenantId}/contacts`, `PUT .../contacts/{contactId}`, `DELETE .../contacts/{contactId}?reason=` | `{ name, title?, phone?, email?, isPrimary, reason? }` (a new primary replaces the previous); delete is `204`; audited; `404 CONTACT_NOT_FOUND` |
| `GET /subscribers/{type}/{subscriberId}/notes`, `POST .../notes` | `{ body }` (1 to 4000 characters). Append-only: no edit or delete, a correction is a new note; never put patient data in a note. `subscriberId` is the tenant id or the consultant's user id; `404 SUBSCRIBER_NOT_FOUND` |
| `GET /reports/churn?from=&to=`, `GET /reports/churn/export?format=&from=&to=` | One row per UTC month: `{ month, monthStartUtc, subscribedAtStart, churned, logoChurnRatePercent, monthlyIncomeAtStart, churnedMonthlyIncome, revenueChurnRatePercent, isFinal }` plus totals; `400 INVALID_DATE_RANGE` (both required, at most 366 days) |

`SubscriberRow` (one shape; fields of the other type are null): `type`, `id`, `name`, `status`, `isActive`, `createdAtUtc`, `expiresAtUtc` (tenants only), `lastActivityAtUtc` (latest sign-in or refresh), `daysSinceLastActivity`, contact name, email and phone; tenants: `tenantType`, `plan`, `modules: [{ module, state, paidThroughUtc }]`, `lastPaymentAtUtc`, `lastPaymentAmount`, `currency`, `health: { atRisk, flags, overdueModules, renewalDue, daysSinceLastActivity, usageTrendPercent, usageLast30Days, usagePrevious30Days }`; consultants: `specialization`, `verificationStatus`, `isAvailableForRequests`, `affiliatedTenantId`, `affiliatedTenantName`, `consultationsCompletedLast30Days`, `commissionPercent` (null when no rate is set), `statusReason`. Health flags: `Overdue`, `RenewalDue` (a module ends within 30 days), `Inactive` (no sign-in for 14 days), `UsageDropping` (last 30 days of usage 30 % or more below the 30 days before); `atRisk` is overdue, inactive or dropping. Usage counts sign-ins, bookings, visits and consultations from the daily snapshot (UTC days, current day excluded). Tenant detail `usage` is monthly for the last 12 months: `{ month, peakActiveStaffUsers, signIns, bookingsCreated, visitsCompleted, consultationsCompleted, storageBytes, daysRecorded }`.

---

## 11. Consultant Commission and Payouts

Consultants pay no subscription; the platform keeps a commission on consultations paid through the app and pays the rest weekly. Admin routes are `SuperAdmin` only and identify a consultant by profile id; consultant routes (`ClinicalStaff`: `Consultant`, `Pharmacist`, `Doctor`) read and change only the caller's own data; `SuperAdmin` and patients get `403` on those. No route returns patient data. Behavior: [Architecture.md](Architecture.md).

| Route (`/api/v1`) | Who | Notes |
|---|---|---|
| `PUT /admin/consultants/{consultantId}/commission` | `SuperAdmin` | `{ percent, effectiveFromUtc?, reason }`: 0 to 100, from now or a future moment (a past moment is `400 VALIDATION_ERROR`); returns the history; audited `ChangeCommissionRate`; the same instant twice `409 DUPLICATE_RESOURCE` |
| `GET /admin/consultants/{consultantId}/commission` | `SuperAdmin` | `{ consultantProfileId, consultantUserId, currentPercent (null until set), rates: [{ id, percent, effectiveFromUtc, setByUserId, reason, createdAtUtc }] }` |
| `POST /admin/consultants/{consultantId}/payout-hold`, `DELETE .../payout-hold?reason=` | `SuperAdmin` | `{ reason }` required (query parameter on delete); audited `PlacePayoutHold`, `ReleasePayoutHold` |
| `POST /admin/consultants/{consultantId}/ledger-adjustments` | `SuperAdmin` | `{ amount, reason }`: signed, non-zero, two decimals, at most 1 000 000 (`400 INVALID_AMOUNT`); available at once; `201`; audited |
| `GET /admin/payouts?status=&consultantUserId=&from=&to=` | `SuperAdmin` | Newest first: `{ id, consultantUserId, consultantName, periodStartUtc, periodEndUtc, amount, currency, status, method, accountMaskedSuffix, gatewayProvider, gatewayPayoutId, failureCode, createdAtUtc, paidAtUtc, failedAtUtc, resolvedByUserId, resolutionReason }` |
| `POST /admin/payouts/{payoutId}/resolve` | `SuperAdmin` | `{ outcome: Paid \| Failed, gatewayReference?, reason }`; `Paid` keeps the balance claimed, `Failed` returns the money; audited; `404 PAYOUT_NOT_FOUND`, `409 PAYOUT_NOT_RESOLVABLE` (not in `RequiresManualReview`) |
| `GET /admin/reports/commission?from=&to=&groupBy=month\|consultant` | `SuperAdmin` | `{ ..., totalCommission, rows: { items: [{ key, label, consultationsPaid, gross, refunded, commission }] } }` (commission net of refunds); `400 INVALID_DATE_RANGE` |
| `GET /admin/reports/payouts?from=&to=` | `SuperAdmin` | `{ ..., byStatus: [{ status, count, amount }] }` |
| `GET /admin/reports/consultant-balances` | `SuperAdmin` | Consultants with a non-zero balance: `{ consultantUserId, consultantName, currency, pendingAmount, availableAmount, onPayoutHold, hasPayoutAccount, payoutAccountUsableFromUtc, commissionPercent }` |
| `GET /consultants/me/earnings` | Consultant | `{ currency, pendingAmount, availableAmount, onPayoutHold, commissionPercent, minimumPayoutAmount, nextPayoutRunAtUtc, entries }` with entries `{ id, entryType, amount, commissionPercent, consultationId, paymentId, payoutId, state, availableAtUtc, createdAtUtc, reason }`; `availableAmount` can be negative after a refund that followed a payout |
| `GET /consultants/me/statements` | Consultant | Weekly: `{ id, weekStartUtc, weekEndUtc, consultationsPaid, gross, commission, refunds, adjustments, net, currency, payoutId, payoutAmount, payoutStatus }` |
| `GET /consultants/me/statements/{statementId}/print?columns=`, `.../print.pdf` | Consultant | `PrintableDocument` (`ConsultantStatement`) and PDF; consultation ids only, never patient names; `404 STATEMENT_NOT_FOUND` |
| `GET /consultants/me/payout-account`, `PUT .../payout-account` | Consultant | `{ method: BankAccount \| MobileWallet, holderName, accountNumber, bankName? }` (bank name required for a bank account; number 6 to 64 letters, digits, `-`, `+`; wallet 7 to 15 digits). Stored encrypted, only the last 4 characters are returned (`{ method, holderName, bankName, maskedSuffix, changedAtUtc, usableFromUtc }`). A change restarts the 48-hour payout hold, is audited and notified (`PAYOUT_ACCOUNT_CHANGED`); the same account again changes nothing; allowed while the module is read-only. `404 PAYOUT_ACCOUNT_NOT_FOUND` |

The weekly run (no route) is Sunday 06:00 Cairo time: it releases earnings whose hold ended (`Payouts:HoldDays` after completion, or after a cancellation without a refund), writes the statements and pays each consultant whose available balance reaches `Payouts:MinimumAmount` and whose payout account is past its change hold and not on hold. The consultant receives `PAYOUT_PAID` or `PAYOUT_FAILED`. A payout with an unknown outcome waits in `RequiresManualReview` and is never retried automatically. Outside Development payouts stay disabled until a payout provider is integrated: statements are still written and balances wait.

---

## 12. Price Lists, Chargeable Items and Running Bills

Routes are under `/api/v1/billing`. The `Accounting` foundation ([Architecture.md](Architecture.md)). Every route is gated by `HospitalBookings` (`403 MODULE_NOT_ENABLED`; read-only: reads work, writes `403 SUBSCRIPTION_INACTIVE`). Tenant staff only, except the patient's own bill; `SuperAdmin` gets `403`; another tenant's list, service, payer or encounter is `404`. Changes honor `Idempotency-Key`, run inside a batch, and creates accept a client `id`. List routes take `pageNumber` and `pageSize` (default 20, at most 100).

| Route | Roles | Notes |
|---|---|---|
| `GET /billing/services` | `TenantStaff` | Filters `serviceType`, `q`, `activeOnly`. Item `{ id, serviceType, code, name, nameAr, unit, doctorUserId, departmentId, taxCategory, isActive, createdAt, updatedAt }` |
| `POST /billing/services` | `TenantAdmin` | `{ serviceType, code, name, unit, nameAr?, doctorUserId?, departmentId?, taxCategory?, id? }`. Code 1 to 50 letters, digits, `_`, `.`, `-` (stored upper case, unique per tenant, `409 DUPLICATE_RESOURCE`); doctor and department only for examinations (`400 VALIDATION_ERROR`), the doctor an active `Doctor` of the tenant (`404 DOCTOR_NOT_FOUND`). `201`; audited |
| `PUT /billing/services/{serviceId}` | `TenantAdmin` | `{ name, unit, isActive, nameAr?, taxCategory? }` (code, type and qualifiers never change); `404 BILLABLE_SERVICE_NOT_FOUND` |
| `GET`, `POST /billing/payers`, `PUT /billing/payers/{payerId}` | read `TenantStaff`, write `TenantAdmin` | `{ name, payerType, isActive (PUT), id? (POST) }`; `404 PAYER_NOT_FOUND`. Structure only (no coverage or claims yet) |
| `GET /billing/price-lists` | `TenantStaff` | Filters `kind`, `payerId`, `branchId`, `status`. Item `{ id, name, kind, payerId, branchId, currency, isDefault, status, archivedAtUtc, createdAt, updatedAt }` |
| `GET /billing/price-lists/{priceListId}?at=` | `TenantStaff` | `{ priceList, atUtc, items: [{ id, priceListId, billableServiceId, serviceType, code, name, unit, unitPrice, validFromUtc, validToUtc, changedByUserId, changeReason }] }` (prices valid now or at `at`); `404 PRICE_LIST_NOT_FOUND` |
| `POST /billing/price-lists` | `TenantAdmin` | `{ name, kind, payerId? (required for `Payer`, refused for `SelfPay`), branchId?, isDefault, id? }`; currency is `Payments:Currency`; `isDefault` moves the flag from the previous default of the same scope (tenant, kind, payer, branch). `404 PAYER_NOT_FOUND`, `404 BRANCH_NOT_FOUND` |
| `POST /billing/price-lists/{priceListId}/make-default` | `TenantAdmin` | Audited |
| `PUT /billing/price-lists/{priceListId}/items/{serviceId}` | `TenantAdmin` | `{ unitPrice (0 to 10 000 000, 2 decimals), reason? }`: closes the current row and opens a new one from now (history rows are never edited; the same price changes nothing). `400 INVALID_AMOUNT`, `409 INVALID_STATUS_TRANSITION` (archived list or inactive service), `409 CONCURRENCY_CONFLICT`. Audited `ChangePrice` |
| `POST /billing/price-lists/{priceListId}/archive` | `TenantAdmin` | `{ reason }`; `409 PRICE_LIST_IN_USE` for the default list of its scope |
| `GET /billing/price-lists/{priceListId}/history?serviceId=` | `TenantAdmin` | Every price row of the service, newest first |
| `GET /billing/price-quote?serviceType=&code=&branchId=&doctorUserId=&departmentId=&payerId=` | `TenantStaff` | `{ priceListItemId, priceListId, billableServiceId, serviceType, code, name, unit, unitPrice, currency, isPayerPrice, payerId }`; `404 PRICE_NOT_SET`, `404 PAYER_NOT_FOUND`. Resolution: payer list of the branch, payer tenant-wide list, self-pay list of the branch, tenant-wide self-pay list; inside a list the most specific item (doctor and department, doctor, department, none) |
| `GET /billing/running-bills/{encounterType}/{encounterId}` | `TenantAdmin`, `Reception` | `encounterType` `Outpatient` (booking id) or `Inpatient` (admission id). `{ encounterType, encounterId, patientId, currency, groups: [{ serviceType, itemized, count, quantity, total, lines }], chargesTotal, paidAtPointOfServiceTotal, onAccountTotal, depositsTotal, depositRefundsTotal, balance, unpricedCount, voidedCount }`. `InpatientProcedure` and `InpatientMedication` groups are subtotals with a count (`itemized: false`, no lines). Line `{ chargeItemId, encounterType, encounterId, branchId, serviceType, serviceCode, description, quantity, unitPrice, listUnitPrice, amount, currency, priceSource, paymentMethod, settlementStatus, status, renderedAtUtc, voidReasonCode, voidedAtUtc }`. Totals exclude voided lines; balance = on account - deposits + deposit refunds. `404 ENCOUNTER_NOT_FOUND`; an admission with deposits but no charge still answers |
| `GET /billing/me/running-bills/Outpatient/{bookingId}?dependentPatientId=` | `Patient` | The caller's own outpatient bill, every line itemized (a guardian: a dependent's, `403 DEPENDENT_NOT_LINKED`). There is no inpatient bill in the app: `Inpatient` is always `404 ENCOUNTER_NOT_FOUND` |
| `GET /billing/patients/{patientId}/charges` | `TenantAdmin`, `Reception` | Charge lines at the tenant, newest first; filters `from`, `to` (`400 INVALID_DATE_RANGE`), `encounterType`, `status`; procedure and medicine lines carry no `serviceCode` or `description` |
| `GET /billing/sync/billable-services`, `/sync/price-lists`, `/sync/price-list-items` | `TenantStaff` | Change feeds ([Change feeds](#35-change-feeds)); a closed price row arrives again with its `validToUtc` |

Related behavior: a schedule slot created without `consultationFee` takes the examination price of its doctor and department (`409 PRICE_NOT_SET` when none applies), and a walk-in without `fee` takes the list price. The `billing.charges` report ([Reporting](#15-reporting-engine)) is for `TenantAdmin`.

---

## 13. Inpatient

Gated by the `Inpatient` module (`403 MODULE_NOT_ENABLED`; read-only: reads and the writes marked RO work, setup writes and new admissions answer `403 SUBSCRIPTION_INACTIVE`). Tenant staff only except the patient route; `SuperAdmin` gets `403`; another tenant's resource is `404`. Changes honor `Idempotency-Key` and run in a batch; creates accept a client `id`. Behavior: [Architecture.md](Architecture.md).

Enums: `WardType` (`General`, `Surgical`, `Medical`, `Pediatric`, `Maternity`, `IntensiveCare`, `Isolation`, `Emergency`, `Other`), `GenderPolicy` (`Mixed`, `Male`, `Female`), `BedStatus` (`Available`, `Reserved`, `Occupied`, `Cleaning`, `OutOfService`), `AdmissionType` (`Elective`, `Emergency`), `AdmissionRequestStatus` (`Pending`, `BedReserved`, `Admitted`, `Cancelled`, `Expired`), `AdmissionStatus` (`Admitted`, `DischargeOrdered`, `Discharged`, `Cancelled`), `DischargeType` (`Routine`, `TransferToOtherFacility`, `AgainstMedicalAdvice`, `Death`), `CareTeamRole` (`Attending`, `Consulting`, `PrimaryNurse`), `DepositMethod` (`Cash`, `Card`, `POS`, `BankTransfer`).

### 13.1 Setup, admissions, bed board and deposits (`/api/v1/inpatient`)

| Route | Roles | Notes |
|---|---|---|
| `GET`, `POST /room-types`, `PUT /room-types/{roomTypeId}` | read `TenantStaff`; write `TenantAdmin` | `{ code, name, electiveDepositAmount?, id? }` / `{ name, electiveDepositAmount, isActive }`; the code is unique per tenant and is the `InpatientStay` price code; `400 INVALID_AMOUNT`, `404 ROOM_TYPE_NOT_FOUND`; audited |
| `GET /wards?branchId=`, `POST /wards`, `PUT /wards/{wardId}` | read `TenantStaff`; write `TenantAdmin` | `{ branchId, code, name, wardType, genderPolicy, id? }`; `404 BRANCH_NOT_FOUND`, `404 WARD_NOT_FOUND` |
| `POST /wards/{wardId}/rooms` | `TenantAdmin` | `{ code, roomTypeId, id? }` |
| `POST /rooms/{roomId}/beds`, `PUT /beds/{bedId}` | `TenantAdmin` | `{ label, id? }` / `{ label, isActive }`; `404 ROOM_NOT_FOUND`, `404 BED_NOT_FOUND`, `409 BED_IN_USE` |
| `POST /beds/{bedId}/mark-clean`, `/out-of-service`, `/back-in-service` | `TenantAdmin`, `Reception`, `Nurse` | RO; `{ reason? }` (required for out of service); `409 INVALID_STATUS_TRANSITION`; audited |
| `GET`, `PUT /settings` | read `TenantStaff`; write `TenantAdmin` | `{ censusLocalTime: "HH:mm", minimumChargedDays (0 to 30), requireElectiveDeposit }`, response adds `timeZone` |
| `POST /admission-requests` | `Doctor`, `Reception`, `TenantAdmin` | `{ patientId, branchId, attendingDoctorUserId, admissionType, sourceBookingId?, requestedWardType?, requestedRoomTypeId?, expectedAdmissionDate?, expectedLengthOfStayDays?, payerId?, clinicalReason?, provisionalDiagnosisCode?, id? }`. Clinical fields only from a doctor (`403`); a doctor only from the own booking (`403`). `404 PATIENT_NOT_FOUND` (also a patient with no file and no current booking at the tenant), `BRANCH_NOT_FOUND`, `DOCTOR_NOT_FOUND`, `PAYER_NOT_FOUND`, `BOOKING_NOT_FOUND`, `ROOM_TYPE_NOT_FOUND`; `409 ADMISSION_SOURCE_INVALID` |
| `GET /admission-requests?branchId=&status=`, `GET .../{requestId}` | `TenantStaff` | The list has no clinical fields; one request shows `clinicalReason` and `provisionalDiagnosisCode` to the tenant's `Nurse` and to a `Doctor` who is the attending or requesting doctor or on the care team of the resulting admission (audited `ReadInpatientChart`); `404 ADMISSION_REQUEST_NOT_FOUND` |
| `POST /admission-requests/{requestId}/cancel` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | RO; `{ reason }`; `409 INVALID_STATUS_TRANSITION` |
| `POST /admissions` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | `{ bedId, admissionRequestId? or (patientId, attendingDoctorUserId, admissionType), expectedDischargeDate?, payerId?, overrideGenderPolicy, overrideReason?, initialDeposit?: { amount, method, provisionalReceiptReference? }, id? }`; `201` (with `initialDeposit` and its receipt number). `404 ADMISSION_REQUEST_NOT_FOUND`, `BED_NOT_FOUND`, `PATIENT_NOT_FOUND`, `DOCTOR_NOT_FOUND`, `PAYER_NOT_FOUND`; `409 BED_NOT_AVAILABLE`, `PATIENT_ALREADY_ADMITTED`, `WARD_GENDER_MISMATCH`, `ELECTIVE_DEPOSIT_REQUIRED` (names the room type and minimum), `INVALID_STATUS_TRANSITION` (closed request); `403` when a clinician sends `initialDeposit` |
| `GET /admissions?branchId=&wardId=&status=&attendingDoctorUserId=`, `GET .../{admissionId}`, `GET .../{admissionId}/history` | `TenantStaff` | Admission `{ id, admissionNumber, branchId, patientId, patientName, fileNumber, admissionRequestId, sourceBookingId, wardId, wardName, bedId, bedLabel, roomTypeCode, attendingDoctorUserId, attendingDoctorName, payerId, admissionType, status, admittedAtUtc, expectedDischargeDate, dischargeType, dischargeOrderedAtUtc, dischargedAtUtc, summaryPending, cancelReason, careTeam: [{ id, userId, name, role, addedAtUtc }] }`, no clinical field. History `{ action, actorUserId, actorRole, fromBedId, toBedId, reason, occurredAtUtc }`; `404 ADMISSION_NOT_FOUND` |
| `POST /admissions/{admissionId}/transfer` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | RO; `{ toBedId, reason, overrideGenderPolicy?, id? }`; `409 TRANSFER_NOT_ALLOWED` (another branch: discharge and admit again), `BED_NOT_AVAILABLE`, `WARD_GENDER_MISMATCH`, `INVALID_STATUS_TRANSITION` |
| `PUT /admissions/{admissionId}/attending-doctor` | `TenantAdmin`, `Reception`, the attending doctor | RO; `{ doctorUserId, reason? }`; `404 DOCTOR_NOT_FOUND` |
| `POST /admissions/{admissionId}/care-team`, `DELETE .../care-team/{memberId}` | the attending doctor (doctors and nurses); `TenantAdmin`, `Reception` (nurses only) | RO; `{ userId, role: Consulting \| PrimaryNurse, id? }`; adding an open member again returns it; `404 DOCTOR_NOT_FOUND`, `400 NURSE_NOT_ELIGIBLE`, `404 CARE_TEAM_MEMBER_NOT_FOUND` |
| `POST /admissions/{admissionId}/discharge-order`, `DELETE .../discharge-order?reason=` | `Doctor` on the care team (attending or consulting) | RO; `{ dischargeType, summary: { primaryDiagnosisCode, summary, secondaryDiagnosisCodes?, dischargeMedications?: [{ name, dose?, frequency?, duration?, instructions? }], followUpInstructions? }, expectedDischargeDate? }`; `409 INVALID_STATUS_TRANSITION` |
| `GET /admissions/{admissionId}/discharge-summary` | `Doctor` on the care team; `Nurse` of the tenant | Both only while the admission is open or closed within `Inpatient:ChartAccessDaysAfterDischarge` (30). Audited `ReadInpatientChart`; `404 DISCHARGE_SUMMARY_NOT_FOUND`. `Reception`, `TenantAdmin` and patients never read it here |
| `POST /admissions/{admissionId}/discharge` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | RO; `{ dischargedAtUtc?, dischargeType? }`. Without an order only `AgainstMedicalAdvice` (doctor or nurse) or `Death` (doctor); turning an ordered discharge into `AgainstMedicalAdvice` is doctor or nurse only and `Death` only a doctor of the care team (`403` otherwise); `409 INVALID_STATUS_TRANSITION`. Discharge discontinues active medication orders and cancels open tasks |
| `POST /admissions/{admissionId}/cancel` | `TenantAdmin`, `Reception` | RO; `{ reason }`; `409 ADMISSION_CANCEL_NOT_ALLOWED` (also when clinical records exist) |
| `POST /admissions/{admissionId}/deposits`, `GET .../deposits` | `TenantAdmin`, `Reception` | RO; `{ amount, method, provisionalReceiptReference?, id? }` returns `{ id, admissionId, amount, currency, method, receiptNumber, provisionalReceiptReference, receivedByUserId, receivedAtUtc }`; the list adds refunds, totals and balance; `400 INVALID_AMOUNT`, `409 INVALID_STATUS_TRANSITION` (cancelled admission). Cash deposits join the cashier's drawer |
| `POST /admissions/{admissionId}/deposit-refunds` | `TenantAdmin`; `Reception` in the `ReceptionAllowed` mode, or in `ReceptionWithApprovalCode` with a code | RO; `{ amount, method, reason, id?, overrideUnpaidCharges?, approvalCode? }`; `409 DEPOSIT_REFUND_NOT_ALLOWED`, `DEPOSIT_REFUND_EXCEEDS_BALANCE`, `DEPOSIT_REFUND_UNPAID_CHARGES` (the refund would leave unpaid on-account charges of the running bill uncovered; the message gives the refundable amount). `overrideUnpaidCharges: true` only from the `TenantAdmin` (`403` otherwise), audited with the reason. `Reception` in `ReceptionWithApprovalCode`: `400 APPROVAL_CODE_REQUIRED`, `403 INVALID_APPROVAL_CODE` (wrong, expired, used, revoked, issued for another admission or another amount), `403 APPROVAL_CODE_LOCKED`; the balance and running-bill rules are checked before the code is used, so a refused refund never spends it |
| `POST /admissions/{admissionId}/deposit-refunds/approval-codes` | `TenantAdmin`; `Doctor` or `Nurse` with the refund-code grant (policy `RefundCodeIssuer`) | `{ amount }` returns `201 { codeId, admissionId, amount, code, expiresAtUtc }` (no `Idempotency-Key`, the response holds the code). The code approves one refund of exactly that amount by `Reception`: 6 digits, 5 minutes, single use, locked after 5 wrong attempts, a new code for the admission revokes the previous one. The caller and the mode are checked first, so `403 FORBIDDEN` (no grant) and `409 APPROVAL_CODE_NOT_ENABLED` never reveal the admission or its balance; then `404 ADMISSION_NOT_FOUND` and the refund's own `409 DEPOSIT_REFUND_NOT_ALLOWED`, `DEPOSIT_REFUND_EXCEEDS_BALANCE`, `DEPOSIT_REFUND_UNPAID_CHARGES` |
| `GET /deposits/{depositId}/receipt`, `/receipt.pdf` | `TenantAdmin`, `Reception` | `PrintableDocument` (`DepositReceipt`) and PDF; `404 DEPOSIT_NOT_FOUND` |
| `GET /bed-board?branchId=` | `TenantStaff` | `{ branchId, today, pendingAdmissionRequests, wards: [{ wardId, code, name, wardType, genderPolicy, bedsByStatus, occupancyRate, expectedDischargesToday, beds: [{ bedId, label, roomId, roomCode, roomTypeCode, status, statusSinceUtc, admissionId, admissionNumber, patientName, fileNumber, admittedAtUtc, expectedDischargeDate, dischargeOrdered, attendingDoctorName }] }] }`; `404 BRANCH_NOT_FOUND` |
| `GET /patients/me/admissions?dependentPatientId=` | `Patient` | `[{ admissionId, status, branchId, branchName, wardName, admittedAtUtc, dischargedAtUtc, statusOnly, admissionNumber, dischargeSummary: { summary, dischargeMedications, followUpInstructions, writtenAtUtc } }]`. The patient sees own admissions with the discharge summary after discharge, never vitals, notes, bed, deposits or bill. A guardian gets `statusOnly` rows (a minor's open and closed admissions, an adult dependent's closed ones only) and needs a desk-verified link (an app-created link answers `403 DEPENDENT_NOT_LINKED`); `400 INVALID_PATIENT_IDENTITY` |
| `GET /sync/beds`, `/sync/admissions` | `TenantStaff` | Change feeds: `{ roomId, wardId, label, status, statusChangedAtUtc, currentAdmissionId, isActive }`, `{ admissionNumber, branchId, patientId, currentWardId, currentBedId, attendingDoctorUserId, admissionType, status, admittedAtUtc, expectedDischargeDate, dischargedAtUtc }` |

Cash drawer reports add `deposits` and `depositRefunds` lines and include cash deposits and refunds in their totals.

### 13.2 Clinical chart (`/api/v1/inpatient/...`)

Every write is RO and honors `Idempotency-Key` and the batch. Readers: a `Doctor` on the admission's care team (`Attending`, `Consulting`) and every `Nurse` of the tenant, while the admission is open or closed within 30 days; `TenantAdmin`, `Reception`, `SuperAdmin` and patients get `403`; another tenant's admission is `404 ADMISSION_NOT_FOUND`. New records need an open admission (`409 ADMISSION_NOT_OPEN`). Every list is audited `ReadInpatientChart`. Records are append-only: they accept `id` (a replay returns `200` with the stored record) and a correction `{ correctsRecordId, correctionKind: EnteredInError | Amended, correctionReason }` (`404 CLINICAL_RECORD_NOT_FOUND`); lists mark corrected records `superseded: true`.

Enums: `SpO2Scale` (`Scale1`, `Scale2`), `Consciousness` (`Alert`, `NewConfusion`, `Voice`, `Pain`, `Unresponsive`), `EarlyWarningBand` (`Low`, `LowMedium`, `Medium`, `High`), `MedicationRoute` (`Oral`, `Intravenous`, `Intramuscular`, `Subcutaneous`, `Topical`, `Inhaled`, `Rectal`, `Sublingual`, `Other`), `MedicationScheduleType` (`Scheduled`, `Prn`, `Once`), `MedicationOrderStatus` (`Active`, `Discontinued`), `AdministrationOutcome` (`Given`, `Held`, `Refused`, `NotAvailable`), `DoseStatus` (`Upcoming`, `Due`, `Overdue`, `Given`, `Held`, `Refused`, `NotAvailable`), `ClinicalNoteKind` (`Nursing`, `DoctorProgress`), `WardTaskStatus` (`Open`, `Done`, `Cancelled`), `HandoverStatus` (`Draft`, `Given`, `Acknowledged`).

| Route (under `admissions/{admissionId}` unless shown) | Writers | Request and response |
|---|---|---|
| `POST`, `GET /vitals` | `Nurse`; care-team `Doctor` | `{ respirationRate?, spO2?, spO2Scale?, onOxygen?, oxygenFlowLitresPerMinute?, oxygenDevice?, systolicPressure?, diastolicPressure?, pulse?, consciousness?, temperatureCelsius?, painScore?, bloodGlucose?, weightKg?, takenAtUtc?, recordedOnDeviceAtUtc?, correction fields, id? }` returns the record with `earlyWarningScore`, `earlyWarningBand`, `anySingleParameterThree`, `scoringScheme`, `policyVersion`, `earlyWarningPolicyReviewed` (false: advisory), `notScoredReason` (`UnderMinimumAge`, `ExcludedByDoctor`, `IncompleteSet`, `EnteredInError`), `nextObservationDueAtUtc`, `alertId`, `superseded` |
| `PUT /early-warning-exclusion` | attending `Doctor` | `{ reason? }` (null includes the admission again); `204`; audited |
| `GET /early-warning-alerts`; `POST .../early-warning-alerts/{alertId}/acknowledge` | acknowledge: care-team `Doctor` | `{ responseNote? }` returns `{ id, admissionId, wardId, vitalSignsRecordId, band, score, openedAtUtc, acknowledgedAtUtc, acknowledgedByUserId, responseNote }`; `404 EARLY_WARNING_ALERT_NOT_FOUND`, `409 ALERT_ALREADY_ACKNOWLEDGED` |
| `POST`, `GET /medication-orders` | care-team `Doctor` | `{ drugName, drugCatalogCode?, doseAmount, doseUnit, route, scheduleType, timesOfDay? ("HH:mm" list), intervalHours?, prnMinIntervalMinutes, prnMaxDosesPer24Hours, startAtUtc?, endAtUtc?, instructions?, isHighAlert, isTimeCritical, priceListCode?, replacesOrderId?, id? }`; start and end are whole minutes; `404 MEDICATION_ORDER_NOT_FOUND` (replaced order) |
| `POST /medication-orders/{orderId}/discontinue` | care-team `Doctor` | `{ reason }`; `409 INVALID_STATUS_TRANSITION` |
| `GET /medication-schedule?fromUtc=&toUtc=` | readers | `{ admissionId, fromUtc, toUtc, doses: [{ doseId, medicationOrderId, drugName, doseAmount, doseUnit, route, isHighAlert, isTimeCritical, scheduledForUtc, status, administrationId }], prnOrders }`; at most 7 days (`400 VALIDATION_ERROR`) |
| `POST`, `GET /medication-administrations` | `Nurse`; care-team `Doctor` | `{ medicationOrderId, scheduledForUtc? (required unless Prn), outcome, outcomeReason? (required unless Given), amountGiven?, unit?, route?, site?, administeredAtUtc?, patientIdScanned, medicationScanned, witnessUserId?, recordedOffline, acknowledgeDuplicate, duplicateReason?, correction fields, id? }`; response adds `doseId`, `possibleDuplicate`, `duplicateAcknowledged`, `safetyFlagId`, `superseded`. Online: `400 DOSE_NOT_SCHEDULED`, `400 WITNESS_REQUIRED` (high-alert dose), `409 DOSE_ALREADY_GIVEN`, `409 PRN_INTERVAL_NOT_REACHED`, `409 PRN_MAX_DOSES_REACHED`, `409 MEDICATION_ORDER_NOT_ACTIVE`; a duplicate-type refusal can be overridden with `acknowledgeDuplicate` and a reason. A record with `recordedOffline: true` is always stored and flagged for review |
| `GET /medication-safety-flags`; `POST .../medication-safety-flags/{flagId}/review` | `Nurse`; care-team `Doctor` | `{ outcome }` returns `{ id, admissionId, medicationOrderId, administrationId, kind, raisedAtUtc, reviewedAtUtc, reviewedByUserId, reviewOutcome }`; `404 SAFETY_FLAG_NOT_FOUND`, `409 SAFETY_FLAG_ALREADY_REVIEWED` |
| `POST`, `GET /procedures` | `Nurse`; care-team `Doctor` | `{ serviceCode (InpatientProcedure), performedAtUtc?, performedByUserId?, notes?, correction fields, id? }`; one charge item; `404 USER_NOT_FOUND` (performer) |
| `POST`, `GET /consumables` | same | `{ serviceCode (Consumable), quantity, procedureRecordId?, usedAtUtc?, correction fields, id? }`; one charge item with the quantity |
| `POST`, `GET /notes` | `Nurse` (`Nursing`); care-team `Doctor` (`DoctorProgress`) | `{ kind, text, recordedOnDeviceAtUtc?, correction fields, id? }` |
| `POST`, `GET /tasks`; `POST .../tasks/{taskId}/complete`, `/cancel` | `Nurse`; care-team `Doctor` | `{ title, details?, dueAtUtc?, shiftCode?, id? }`; cancel `{ reason }`; a repeated completion returns the done task; `404 WARD_TASK_NOT_FOUND`, `409 INVALID_STATUS_TRANSITION` |
| `GET wards/{wardId}/handover-draft` | `Nurse` | `{ wardId, generatedAtUtc, lastAcknowledgedHandoverAtUtc, patients: [{ admissionId, admissionNumber, patientId, patientName, bedLabel, admittedAtUtc, latestEarlyWarningScore, latestEarlyWarningBand, latestVitalsAtUtc, openAlerts, activeMedicationOrders, dosesDueOrOverdueNextHours, notesSinceLastHandover }] }`; `404 WARD_NOT_FOUND` |
| `POST handovers`; `GET handovers?wardId=`; `GET handovers/{id}` | `Nurse` | `{ wardId, shiftDate, shiftCode, receivingNurseUserId, entries: [{ admissionId, situation, background, assessment, recommendation }], id? }` returns `{ id, wardId, shiftDate, shiftCode, outgoingNurseUserId, receivingNurseUserId, status, givenAtUtc, acknowledgedAtUtc, acknowledgmentNote, createdAtUtc, entries }`; `400 NURSE_NOT_ELIGIBLE`, `404 ADMISSION_NOT_FOUND` (entry not open in the ward), `404 HANDOVER_NOT_FOUND` |
| `PUT handovers/{id}/entries`; `POST handovers/{id}/give`; `POST handovers/{id}/acknowledge` | edit and give: the outgoing nurse (`Draft` only); acknowledge: the receiving nurse only | `{ entries }`; `{ note? }`; `403 FORBIDDEN`, `409 INVALID_STATUS_TRANSITION`, `409 HANDOVER_ALREADY_ACKNOWLEDGED` |

Charge items: a `Given` dose of an order with a `priceListCode` produces an `InpatientMedication` item; procedures and consumables always produce an item (`Unpriced` at 0 without a price); all are `OnAccount` on the admission.

---

## 14. Devices, Branch Sessions and Notification Channels

Behavior: [Architecture.md](Architecture.md). Routes are `/api/v1`. List routes take `pageNumber` and `pageSize`.

### 14.1 Devices and sessions

| Route | Who | Notes |
|---|---|---|
| `POST /tenant/devices` | `TenantAdmin` | `{ name, branchId, kind? }` (`Workstation` default or `QueueDisplay`; an active branch of the caller's tenant else `404 BRANCH_NOT_FOUND`); `201 { device, deviceKey }`. The key (`erpdev_...`) is shown once and only its hash is stored. No idempotency. Audited |
| `GET /tenant/devices?branchId&status&kind` | `TenantAdmin` | `DeviceResponse`: `id, name, branchId, branchName, keyPrefix, status, registeredByUserId, registeredAtUtc, lastSeenAtUtc, revokedAtUtc, revokeReason, kind`; never the key |
| `PATCH /tenant/devices/{deviceId}` | `TenantAdmin` | `{ name?, branchId? }`; `404 DEVICE_NOT_FOUND`, `403 DEVICE_REVOKED` |
| `POST /tenant/devices/{deviceId}/rotate-key` | `TenantAdmin` | New key shown once, old key stops at once; no idempotency |
| `POST /tenant/devices/{deviceId}/revoke` | `TenantAdmin` | `{ reason }`; ends the device's open sessions (refresh tokens revoked, hub connections closed) |
| `POST /core/auth/select-branch` | Tenant staff | `{ branchId }` starts the branch session of staff who signed in without one, or switches branch on an unregistered device. Returns `{ token, accessToken, accessTokenExpiresAtUtc, branchId, branchName, sessionId }`; the previous token fails with `401 SESSION_REVOKED`. `404 BRANCH_NOT_FOUND`, `409 BRANCH_SWITCH_NOT_ALLOWED` (registered device), `403 FORBIDDEN` (not tenant staff). No idempotency |
| `GET /core/me/sessions?includeEnded` | Authenticated | `id, branchId, branchName, deviceId, deviceName, branchSource, signedInAtUtc, lastSeenAtUtc, signedOutAtUtc, endReason, isOpen, isCurrent` |
| `POST /core/me/sessions/{sessionId}/sign-out` | Authenticated | Signs out one of the caller's own sessions; revokes its refresh tokens and closes its hub connections; `404 SESSION_NOT_FOUND` for anyone else's. Signing out another session (not the one in use) notifies the owner (`SESSION_SIGNED_OUT_REMOTELY`, `signedOutBy: "Self"`); the TenantAdmin's remote sign-out of a staff session does the same with `signedOutBy: "TenantAdmin"` |
| `GET /tenant/staff/{userId}/sessions?includeEnded`, `POST /tenant/staff/{userId}/sessions/{sessionId}/sign-out` | `TenantAdmin` | Sessions of staff of the caller's tenant; audited `SignOutStaffSession`; `404 USER_NOT_FOUND`, `404 SESSION_NOT_FOUND` |
| `GET /tenant/reports/branch-activity?from&to&branchId` | `TenantAdmin` | `from` and `to` required, at most 366 days. Rows `branchId, branchName, userId, fullName, role, sessions, openSessions, firstSignInAtUtc, lastSignOutAtUtc, signedInSeconds` (clipped to the range; null `branchId` means no branch); `404 BRANCH_NOT_FOUND` |
| `GET /hospital-bookings/queue-display/device?departmentId` | A `QueueDisplay` device (header `X-Display-Key`, no bearer token) | The queue feed of the device's own branch, rate limited per client address. `401 DISPLAY_KEY_INVALID` (missing, wrong, rotated, revoked or workstation key); `403 MODULE_NOT_ENABLED`. The display key works nowhere else |

### 14.2 Push tokens, preferences, templates and delivery counts

External channels carry no clinical data. Push messages carry the generic title `New notification` plus `type` and `notificationId`; the app reads the details with `GET /api/v1/core/notifications`.

| Route | Who | Notes |
|---|---|---|
| `POST /core/me/push-tokens` | Authenticated | `{ platform, token, appVersion? }`; upserts by token (a token of another user moves to the caller); `400 PUSH_TOKEN_INVALID` (shorter than 16 characters or with whitespace); returns `{ id, platform, appVersion, lastSeenAtUtc }` |
| `DELETE /core/me/push-tokens/{tokenId}` | Authenticated | `404 PUSH_TOKEN_NOT_FOUND` for anyone else's |
| `GET /core/me/notification-preferences` | Authenticated | `{ preferredLocale, categories: [{ category, mandatory, channels: [{ channel, enabled, providerAvailable }] }] }` for Push, Sms, Email and WhatsApp. Push and email default on; SMS and WhatsApp are opt-in; booking and consultation notifications never go by SMS or WhatsApp |
| `PUT /core/me/notification-preferences` | Authenticated | `{ preferredLocale?: ar \| en, preferences?: [{ category, channel, enabled }] }`; `400 VALIDATION_ERROR` for an unknown category, the `InApp` channel, or switching push or email off in a mandatory category |
| `GET /admin/notifications/templates?notificationType&channel&locale&includeHistory` | `SuperAdmin` | `{ id, notificationType, channel, locale, version, subject, body, isActive, createdAtUtc }` for Email, Sms and WhatsApp (type `DEFAULT` is the fallback) |
| `POST /admin/notifications/templates` | `SuperAdmin` | `{ notificationType, channel, locale, subject?, body }` adds the first template; `409 DUPLICATE_RESOURCE` when an active one exists; audited |
| `PUT /admin/notifications/templates/{templateId}` | `SuperAdmin` | `{ subject?, body }` publishes a new version and deactivates the previous; only the placeholders `{{fullName}}` and `{{appName}}` (plus the signed links a type defines) are accepted (`400 VALIDATION_ERROR`); `subject` only for email; `404 NOTIFICATION_TEMPLATE_NOT_FOUND` |
| `GET /admin/notifications/deliveries/summary?from&to` | `SuperAdmin` | Counts per channel and status and each channel's provider (`Fcm`, `Smtp`, `Development`, `Disabled`); default last 7 days; no recipients or content |

---

## 15. Reporting Engine

Routes are under `/api/v1/reports`. Behavior, report catalog and measure definitions: [Architecture.md](Architecture.md). Policy `ReportsRead` (`SuperAdmin`, `TenantAdmin`, `Reception`, `Doctor`); each report lists the roles that may run it and the scope each gets, checked on every call (`403 FORBIDDEN`, `403 MODULE_NOT_ENABLED` when the tenant never subscribed to the report's module, `404 REPORT_NOT_FOUND`). A read-only module keeps its reports. Changes, runs and drill-downs honor `Idempotency-Key`.

Query (body of `run`, `drill-down`, and `query` of saved reports and exports):

```json
{ "from": "2026-12-01T00:00:00Z", "to": "2027-01-01T00:00:00Z", "relativePeriod": null,
  "filters": { "branchId": "8c5c...", "status": "Completed" }, "groupBy": ["department", "month"],
  "measures": ["bookings", "noShowRatePercent"], "compareTo": "PreviousPeriod", "sortBy": "bookings", "sortDescending": true }
```

- Give `from` and `to` (to after from, at most the report's `maxRangeDays`, else `400 INVALID_DATE_RANGE`) or a `relativePeriod`, never both (`400 VALIDATION_ERROR`). Periods and time buckets use the catalog's `timeZone` (`Africa/Cairo`); reports with `alignment` `Day` or `Month` widen the range to whole local days or months and the response shows the range used (`fromUtc`, `toUtc`, end exclusive).
- `groupBy` takes the report's dimension keys (at most `maxDimensions`, one time grain at most, `requiredDimensions` included; default `defaultGroupBy`; `[]` gives totals). `measures` defaults to `defaultMeasures`. Filters take the report's filter keys. `compareTo` needs `supportsComparison` and no time grain. Anything else is `400 REPORT_QUERY_INVALID`.

| Route | Who | Notes |
|---|---|---|
| `GET /reports/catalog` | `ReportsRead` | `{ timeZone, currency, minimumGroupSize, relativePeriods, reports: [{ key, module, title, description, scope, privacyClass, dimensions: [{ key, label, isTime }], measures: [{ key, label, kind, additive, definition }], filters: [{ key, label, type, choices }], defaultGroupBy, defaultMeasures, requiredDimensions, maxDimensions, maxRangeDays, alignment, supportsComparison, supportsDrillDown, dateBasis }] }`: the reports the caller may run |
| `POST /reports/{reportKey}/run` | Per report | The query plus `pageNumber`, `pageSize` (1 to 100). `{ reportKey, title, privacyClass, fromUtc, toUtc, timeZone, compareTo, compareFromUtc, compareToUtc, dimensions, measures, totals, previousTotals, totalsCoverShownGroupsOnly, minimumGroupSize, suppressedGroups, currency, generatedAtUtc, rows: { items: [{ keys, labels, values, previousValues }], totalCount, pageNumber, pageSize } }`; `values` follow `measures`, `keys` and `labels` follow `dimensions` (a null key is "none") |
| `POST /reports/{reportKey}/drill-down` | Per report | The query plus `groupKeys` (one per `groupBy` entry) and paging; `{ reportKey, fromUtc, toUtc, columns, rows }` newest first, never patient identifiers or clinical fields. Research and clinical aggregate reports answer `400 REPORT_QUERY_INVALID` |
| `POST /reports/{reportKey}/exports` | Per report | `{ query, format }` answers `202` with `{ id, reportKey, format, status: "Queued", rowCount, sizeBytes, failureCode, scheduleId, createdAtUtc, completedAtUtc, expiresAtUtc }`. At most 10 queued or running per user (`429 TOO_MANY_REQUESTS`). The worker runs the report as the requester; more rows than `Reporting:MaxExportRows` (PDF `Reporting:MaxPdfRows`) end `Failed` with `failureCode` `EXPORT_TOO_LARGE`. Audited when produced |
| `GET /reports/exports`, `GET /reports/exports/{exportId}` | Requester | Own exports (manual and scheduled); `404 REPORT_EXPORT_NOT_FOUND` for anyone else's |
| `GET /reports/exports/{exportId}/download` | Requester | `{ url, method, expiresAtUtc, fileName, contentType, sizeBytes }`: a signed link valid `Reporting:DownloadLinkMinutes` (5), downloaded without the bearer token. `409 REPORT_EXPORT_NOT_READY` unless `Ready` (also after `Reporting:ExportRetentionDays`, 7); `503 STORAGE_UNAVAILABLE` |
| `GET /reports/saved`, `GET /reports/saved/{savedReportId}` | `ReportsRead` | `{ id, reportKey, name, query, sharedWithRoles, ownerUserId, isOwner, createdAtUtc, updatedAtUtc }`: the caller's own and those shared with the caller's role in the caller's tenant; `404 SAVED_REPORT_NOT_FOUND` |
| `POST /reports/saved` | Per report | `{ reportKey, name, query, sharedWithRoles? }` (`TenantAdmin`, `Reception`, `Doctor`, `Nurse`; tenant reports only); the caller must be allowed to run the report; `201`; audited |
| `PUT`, `DELETE /reports/saved/{savedReportId}` | Creator | Same body (the report key cannot change, `400 REPORT_QUERY_INVALID`); delete is a soft delete with its schedules (`204`); audited |
| `GET /reports/schedules`, `POST /reports/schedules` | Creator of the saved report | `{ savedReportId, frequency, localTime: "HH:mm", dayOfWeek? (0 = Sunday to 6), dayOfMonth? (1 to 28), format, recipientUserIds (1 to 20) }`. The saved query needs a `relativePeriod` (`400 REPORT_QUERY_INVALID`); every recipient must be an active user of the creator's tenant (another `SuperAdmin` for platform reports) whose role may run the report (`400 REPORT_RECIPIENT_NOT_ALLOWED`). Returns `{ id, savedReportId, frequency, localTime, timeZone, dayOfWeek, dayOfMonth, format, recipientUserIds, nextRunAtUtc, lastRunAtUtc, isActive, deactivationReason }`; audited |
| `PUT`, `DELETE /reports/schedules/{scheduleId}` | Creator | Same body plus `isActive`; `404 REPORT_SCHEDULE_NOT_FOUND` |

At each scheduled time every recipient gets an export computed with their own access and a `REPORT_READY` notification (`metadataJson: { exportId, reportKey }`; push and email carry the generic template only). A schedule whose saved report was deleted or whose creator lost access is deactivated (`isActive: false`, `deactivationReason`).

Research analytics (`hospital.research` and `GET /api/hospital-bookings/analytics/research`) never show groups under 5 distinct patients; the engine report is month-aligned (no `day` grain, `400 REPORT_QUERY_INVALID`) and hides a group with any month below 5. The legacy route's rules are in [Hospital bookings](#16-hospital-bookings).

---

## 16. Hospital Bookings

Routes are under `/api/hospital-bookings`. Tenant isolation: staff (`TenantAdmin`, `Reception`, `Doctor`, `Nurse`) see and change only data of centers owned by their tenant (all its branches). Another tenant's booking, visit or slot addressed by id is `404` (`BOOKING_NOT_FOUND`, `VISIT_NOT_FOUND`, `SLOT_NOT_FOUND`); creating data under another tenant's center is `403 FORBIDDEN`; a staff account without a tenant is `403`. `SuperAdmin` reads bookings, reports and analytics but every operational write is `403`.

### 16.1 Centers, departments and slots

- `GET /hospitals`: paged centers with departments and `allowReceptionRescheduleOrSwap`.
- `POST /hospitals` (`TenantAdmin`, `SuperAdmin`): a `TenantAdmin` creates for its own tenant (`403` for another `tenantId`); a `SuperAdmin` must pass `tenantId`. `404 TENANT_NOT_FOUND`, `403 SUBSCRIPTION_INACTIVE`.
- `PUT /hospitals/{id}/settings` (`TenantAdmin`) `{ allowReceptionRescheduleOrSwap }`.
- `POST /hospitals/{id}/departments` (`TenantAdmin`) `{ name, specialty, roomNumber }`; audited; `403 SUBSCRIPTION_INACTIVE`.
- `POST /schedules/slots` (`TenantAdmin`, `Reception`, `Doctor`): single or bulk slots (`slotDurationMinutes`). `consultationFee` is optional: without it the slot takes the examination price of the doctor and department from the price list (`409 PRICE_NOT_SET`) and keeps it for good. Overlaps with slots or unscheduled walk-ins of the doctor are `409 SLOT_OVERLAP` (checked under a per-doctor lock per UTC day). The center must belong to the caller's tenant; `doctorUserId` must be an active `Doctor` of it (`404 DOCTOR_NOT_FOUND`) and a `Doctor` may only create for self (`403`). `doctorName` comes from the account. Also `409 SLOT_BLOCKED` (vacation or holiday) and `409 SLOT_OUTSIDE_WORKING_HOURS`. Audited.
- `GET /schedules/slots`: paged `Available` future slots; filters `hospitalCenterId`, `departmentId`, `doctorUserId`, `specialty`, `from`, `to`.
- `DELETE /schedules/slots/{slotId}` (`TenantAdmin`, `Reception`): soft delete of an available slot (`409 INVALID_STATUS_TRANSITION` if held or booked).
- `POST /schedules/slots/{slotId}/hold` (`PatientOnly`, optional query `dependentPatientId`): holds the slot for `HospitalBookings:SlotHoldMinutes` (15) and creates a `PendingPayment` booking. A patient may hold at most one slot per doctor per day (local day) and 3 slots in total; `409 HOLD_LIMIT_REACHED`. The same check, under a per-patient lock, applies to the hold, to `bookings/online` and to waitlist offers, counting unexpired holds and upcoming `PendingPayment`, `Confirmed` and `CheckedIn` bookings. On expiry the slot is released, the booking cancelled with a `System` history row, and the patient gets `BOOKING_CANCELLED`.

### 16.2 Bookings

- `POST /bookings/online` (`Patient`): books a slot with immediate online payment. The slot must be `Available`, or `Held` by the caller with an unexpired hold (`409 SLOT_UNAVAILABLE`, no charge). The fee is loaded server-side and charged once (idempotency key `hospital-booking-{bookingId}`); client `priority` and `currency` are ignored (priority is `Normal`; only staff set priority). A declined charge cancels the pending booking, releases the slot and answers `409 PAYMENT_GATEWAY_FAILED`; an unknown capture outcome cancels the booking and answers `409 PAYMENT_REQUIRES_MANUAL_REVIEW` (Core records the payment for review, tenant admins are notified). While the charge runs the booking cannot be cancelled (`409 PAYMENT_IN_PROGRESS`); a plain hold stays cancellable. A client disconnect never interrupts the charge. `503 PAYMENTS_UNAVAILABLE` without a gateway (a free follow-up still works). History rows `Created`, `PaymentConfirmed`.
  ```json
  { "scheduleSlotId": "...", "patientNotes": "Chest tightness when climbing stairs", "referralSourceType": null, "referralReferenceId": null, "referralNotes": null }
  ```
  `patientNotes` (max 1000 characters) is returned only to the patient and the booking's doctor. `useFreeFollowUp` requests a free follow-up. `dependentPatientId` books for a linked dependent (the hold must be the dependent's; limits apply to the dependent; audited `ActForDependent`; `403 DEPENDENT_NOT_LINKED` otherwise).
- `POST /bookings/walk-in` (`TenantAdmin`, `Reception`): records a walk-in with immediate payment (`Cash`, `Card`, `POS`) for an available `scheduleSlotId` or an ad-hoc window (`scheduledStartUtc`, `scheduledEndUtc`). It never displaces a confirmed, paid online slot (`409 ONLINE_PAID_SLOT_PROTECTED`). Without a slot, `doctorUserId` must be an active `Doctor` of the tenant (`404 DOCTOR_NOT_FOUND`) and the window must not overlap any active booking or any slot of that doctor (`409 SLOT_UNAVAILABLE`, checked under a per-doctor, per-day lock). `fee` must not be negative (`400 INVALID_AMOUNT`); without `fee` a slot walk-in pays the slot fee and an unscheduled one the list price (with no price the visit is recorded at 0 as `Unpriced`). A `fee` different from the slot fee or list price is audited `WalkInFeeOverride` and its charge item has source `Override`. Also `id`, `provisionalReceiptReference`, `useFreeFollowUp` (a free follow-up answers `paymentMethod: "FreeFollowUp"`, `paidAmount: 0`, or `409 FOLLOW_UP_NOT_ELIGIBLE`). An existing `id` is `409 DUPLICATE_RESOURCE`, the empty GUID `400 VALIDATION_ERROR`. A patient record merged into another one takes no new booking (`409 PATIENT_MERGED`, also on `POST /bookings/online` and the slot hold for a dependent); book for the surviving record. When the patient has not approved the tenant for history from other hospitals, the patient (and every linked guardian) gets `HISTORY_ACCESS_APPROVAL_AVAILABLE` in the app once per tenant, explaining how to approve it.
- `GET /bookings`, `GET /bookings/{id}` (`Patient`, `SuperAdmin`, `TenantAdmin`, `Reception`, `Doctor`, `Nurse`): each booking carries `queueNumber` (unique per center, department and UTC day, with gaps after cancellations), `queuePosition` (without gaps; null when cancelled or no-show), `careTeam: [{ assignmentId, nurseUserId, nurseName, assignedAtUtc }]`, `receiptNumber`, `provisionalReceiptReference`, `calledInAtUtc`, `attendanceConfirmedAtUtc`, `isFreeFollowUp`, `followUpOfBookingId`, `cashDrawerShiftId`. List filters `from`, `to`, `hospitalCenterId`, `doctorUserId`, `bookingType`, `status`, `paymentStatus`, ordered by `scheduledStartUtc`, `priority`, `bookedAtUtc`. A `Patient` sees own bookings (with `dependentPatientId`, a linked dependent's; `403 DEPENDENT_NOT_LINKED`); staff only their tenant's; a `Doctor` always only own; `SuperAdmin` all without patient fields. Detail adds the immutable `BookingHistory` trail (`403` for another patient's booking, `404` for another tenant's). `Consultant` and `Pharmacist` get `403`.
- `POST /bookings/{id}/care-team`, `DELETE /bookings/{id}/care-team/{assignmentId}` (policy `HospitalCareTeamWrite`: `TenantAdmin`, `Reception`, the booking's `Doctor`): assigns or removes a nurse, which lets the nurse read the patient's history within the 30-day window. `{ nurseUserId, id? }`; the nurse must be an active `Nurse` of the tenant (`400 NURSE_NOT_ELIGIBLE`); the booking `Confirmed`, `CheckedIn` or `Completed` (`409 INVALID_STATUS_TRANSITION`); re-assigning returns the open assignment; `404 CARE_ASSIGNMENT_NOT_FOUND`. Returns the booking; writes history `CareTeamAssigned` or `CareTeamUnassigned` and an audit entry.
- `POST /bookings/{id}/reschedule` `{ newScheduleSlotId }`, `POST /bookings/swap` (`TenantAdmin`, `Reception`): atomic, same doctor only (`409 DOCTOR_MISMATCH`); a vacated slot is released only if it starts in the future. `403 RECEPTION_PERMISSION_DENIED` for `Reception` when `allowReceptionRescheduleOrSwap` is false. Audited; the patient is notified.
- `POST /bookings/{id}/check-in` (`TenantAdmin`, `Reception`): only `Confirmed` (an unpaid hold is `409 INVALID_STATUS_TRANSITION`). `POST /bookings/{id}/no-show`: only `Confirmed` and only 10 minutes or more after `scheduledStartUtc` (`409 NO_SHOW_TOO_EARLY`); no refund, the slot is not released; the patient is notified.
- `POST /bookings/{id}/cancel` (`Patient` owner of an online booking or its guardian, `TenantAdmin`, `Reception`): `{ cancellationReason }` (required). A patient cancellation at least 24 hours before the start is refundable, later is not; staff cancellation is always refundable. An online payment becomes `RefundPending`; a desk-paid booking becomes `RefundedAtDesk` when cancelled by `TenantAdmin` or by `Reception` in the `ReceptionAllowed` mode, otherwise `RefundPending` until the `TenantAdmin` records the desk refund (tenant admins get `REFUND_PENDING`). Releases a future slot, writes history and audit.
- `POST /bookings/{id}/desk-refund` (policy `HospitalFrontDeskWrite`): records the cash refund of a cancelled desk-paid booking whose `paymentStatus` is `RefundPending`; `TenantAdmin` always, `Reception` in `ReceptionAllowed`, or in `ReceptionWithApprovalCode` with `{ approvalCode }` (`400 APPROVAL_CODE_REQUIRED`, `403 INVALID_APPROVAL_CODE`, `403 APPROVAL_CODE_LOCKED`), never in `AdminOnly` (`403 REFUND_APPROVAL_NOT_PERMITTED`); other state `409 INVALID_STATUS_TRANSITION`, a concurrent change `409 CONCURRENCY_CONFLICT` (the code stays usable). Find pending ones with `GET /bookings?paymentStatus=RefundPending`. Every booking response carries `refundedAtUtc`: when the refund was handed out at the desk or completed at the gateway (null before that, and for gateway refunds completed before the field existed).
- `POST /bookings/{id}/desk-refund/approval-codes` (policy `RefundCodeIssuer`: `TenantAdmin` or an authorized `Doctor` or `Nurse`): issues a code bound to this booking's pending desk refund, `201 { codeId, bookingId, code, expiresAtUtc }` (no `Idempotency-Key`, the response holds the code). Same rules as payment codes: 6 digits, 5 minutes, single use, locked after 5 wrong attempts, a new code revokes the previous one, revoked with the issuer's grant. The caller and the mode are checked before the booking is read: `403 FORBIDDEN`, `409 APPROVAL_CODE_NOT_ENABLED`, then `404 BOOKING_NOT_FOUND`, `409 INVALID_STATUS_TRANSITION`.

Another tenant's booking is `404 BOOKING_NOT_FOUND` on all of these.

### 16.3 Visits and prescriptions (`Doctor`)

- `POST /bookings/{bookingId}/visit`: completes the visit with `diagnosis` (required), optional `diagnosisCode` (ICD-10, stored upper case, invalid `400 VALIDATION_ERROR`), `clinicalNotes`, `vitalsJson` (valid JSON, else `400 INVALID_DATA_FORMAT`) and `prescriptionItems`, and updates the patient's clinical summary in Core. The booking must be `CheckedIn`, or a `Confirmed` walk-in already paid (else `409 INVALID_STATUS_TRANSITION`). Only the booking's treating doctor may call it (`403` for any other doctor or role). Client ids `visitId` and `id` per item; audited `CompleteClinicalVisit`.
- `POST`, `PUT`, `DELETE /visits/{visitId}/prescription/items`: treating doctor only (`404 VISIT_NOT_FOUND` for another tenant's visit). Every change is audited with old and new values and replaces the visit's medications in the patient's clinical summary; `POST` accepts an item `id`.
- `GET /visits/{visitId}/print`, `.../print.pdf`, `GET /visits/{visitId}/prescription/print`, `.../print.pdf`: visit report and prescription for the visit's patient (or guardian) and the treating doctor only (audited `PrintClinicalVisit`, `PrintVisitPrescription`); another doctor `404 VISIT_NOT_FOUND`; `Nurse`, `Reception`, `TenantAdmin` and `SuperAdmin` `403`; `404 RESOURCE_NOT_FOUND` when the visit has no prescription.
- `GET /patients/me/visits` (`Patient`; `?dependentPatientId=` for a linked dependent, audited `ReadDependentRecord`) and `GET /patients/{patientId}/visits` (`Doctor`, `Nurse` with the care relationship of [Clinical summary](#71-clinical-summary-apicorepatients)): paged completed visits with date, center, doctor, specialty, diagnosis and prescription. The caller's own tenant's visits always; other tenants' only under [Cross-tenant history](#82-cross-tenant-history). `Reception`, `TenantAdmin`, `SuperAdmin` always `403`. Audited `ReadClinicalHistory` (with `HistorySharing` and `CrossTenant`).
- `GET /reports/visits` (`SuperAdmin`, `TenantAdmin`, `Reception`, `Doctor`, `Nurse`): filters `from`, `to`, `hospitalCenterId`, `doctorUserId`, `specialty`, `bookingType`, `status` plus paging; staff see only their tenant, a `Doctor` only own bookings. `diagnosis` is filled only for `Doctor` callers (audited `ReadVisitReportDiagnoses`); `patientName` is null for `SuperAdmin`.
- `GET /analytics/research` (`SuperAdmin`, `TenantAdmin`, `Doctor`): aggregated, de-identified. Query `from` and `to` only (both required, `from < to`, at most 366 days, else `400 INVALID_DATE_RANGE`); `hospitalCenterId`, `specialty` and `bookingType` are refused with `400 VALIDATION_ERROR` (use the response splits or the `hospital.research` report). Non-`SuperAdmin` callers see only their tenant. Aggregation runs in SQL: a count covering fewer than `minimumGroupSize` (5) distinct patients is `null`, a whole group below it is left out, complementary suppression hides a second group wherever a published total would reveal a hidden one, percentages cover shown groups only, and range figures are `null` when any day of the range has a non-empty cell below 5. No revenue and no free text is returned; `byDiagnosis` groups by ICD-10 code and is filled only for `Doctor` callers.
  ```json
  { "fromUtc": "...", "toUtc": "...", "minimumGroupSize": 5, "totalBookings": 12, "onlineBookingsCount": 7, "walkInBookingsCount": 5,
    "completedVisitsCount": 9, "cancelledCount": null, "noShowCount": null,
    "bySpecialty": [{ "specialty": "Cardiology", "bookingsCount": 12, "completedVisitsCount": 9, "onlineCount": 7, "walkInCount": 5 }],
    "byDiagnosis": [{ "diagnosisCode": "I10", "count": 6, "percentage": 100.00 }],
    "byStatus": [{ "status": "Completed", "count": 9 }], "dailyTrends": [], "suppressedGroupsCount": 4 }
  ```

### 16.4 Printable documents

| Document | JSON | PDF | Who |
|---|---|---|---|
| Queue ticket | `GET /bookings/{id}/queue-ticket` | `.../queue-ticket.pdf` | The booking's patient (or guardian); `TenantAdmin`, `Reception`, `Doctor`, `Nurse` of the booking's tenant |
| Payment receipt | `GET /bookings/{id}/receipt` | `.../receipt.pdf` | The booking's patient (or guardian); `TenantAdmin`, `Reception` of the tenant; `409 RECEIPT_NOT_AVAILABLE` for an unpaid hold |
| Visit report | `GET /visits/{visitId}/print` (`VisitPrintResponse`) | `.../print.pdf` | The visit's patient and treating doctor |
| Prescription | `GET /visits/{visitId}/prescription/print` | `.../prescription/print.pdf` | The visit's patient and treating doctor |

Another tenant's booking is `404 BOOKING_NOT_FOUND`, another patient's `403`; `SuperAdmin` never receives these documents. Receipts carry a gapless number per branch (`R-00000001`) and a `Provisional ref` field when recorded offline. Format rules: [Paging and printable documents](#37-paging-and-printable-documents).

---

## 17. Front Desk and Patient Experience

Routes are `/api/v1`. Behavior: [Architecture.md](Architecture.md).

### 17.1 Profile and letterhead (Core)

| Route | Who | Notes |
|---|---|---|
| `GET /core/me` | Any signed-in user | `{ userId, fullName, email, role, preferredLocale, patientId, tenantId, tenantName, branchId, branchName, sessionId, deviceId, branchSelectionRequired, photoFileId, photoUrl, photoUrlExpiresAtUtc, modules }` |
| `POST /core/me/photo/uploads`, `POST /core/me/photo/{fileId}/confirm`, `DELETE /core/me/photo` | Tenant staff, patients | Upload ticket (`{ fileName, contentType: "image/...", sizeBytes }`, `201`); other roles `400 PHOTO_NOT_SUPPORTED`; the link appears once the media worker marks the file Ready |
| `GET /tenant/branding` | Tenant staff | `{ displayName, legalName, address, phone, email, taxRegistrationNumber, commercialRegistrationNumber, footerText, logoFileId, logoUrl, isConfigured }` |
| `PUT /tenant/branding` | `TenantAdmin` | Same text fields; audited |
| `POST /tenant/branding/logo/uploads`, `POST /tenant/branding/logo/{fileId}/confirm` | `TenantAdmin` | Logo image in the tenant's partition; audited |

Receipts and queue tickets of a tenant with a letterhead print its details; the PDF stays text-only.

### 17.2 Patient registry (Core)

| Route | Who | Notes |
|---|---|---|
| `POST /tenant/patients` | `TenantAdmin`, `Reception` | Registers a patient without an app account: `{ id?, fullName, phoneNumber, nationalId? (14 digits, matches dateOfBirth), passportNumber?, nationality?, dateOfBirth, gender, healthDataConsent: { documentVersionId, paperReference?, signedFormFileId?, id? }, historySharingConsent?, email?, emergencyContactName?, emergencyContactPhone?, preferredLocale?, confirmNotDuplicate }`. An Egyptian sends `nationalId`; a foreign patient `passportNumber` with `nationality` (not `EG`). `201 { patient, created: true }`; the same document and birth date links the existing patient instead (`200`, `linkedExisting: true`). Errors: `NATIONAL_ID_INVALID`, `NATIONAL_ID_ALREADY_EXISTS`, `PASSPORT_ALREADY_EXISTS`, `IDENTITY_DOCUMENT_REQUIRED` (an adult with neither), `VALIDATION_ERROR`, `PHONE_ALREADY_EXISTS`, `EMAIL_ALREADY_EXISTS`, `POSSIBLE_DUPLICATE_PATIENT` (`errors.candidatePatientIds`), `DUPLICATE_RESOURCE`, `FILE_NOT_FOUND`, `LEGAL_DOCUMENT_NOT_FOUND` (the version must be the published health-data consent text). The account cannot sign in |
| `GET /tenant/patients/search?q=&nationality=` | Tenant staff (rate limited per user, `429 TOO_MANY_REQUESTS`) | With `nationality`: an exact passport number. Otherwise 14 digits: national id; `+` or 10 to 13 digits: phone; up to 9 digits: the tenant's file number; otherwise a name among the tenant's own patients. A national id or passport match also lists the patient's dependents. Returns `PatientRegistryCard { patientId, fullName, fileNumber, phone, maskedNationalId, dateOfBirth, gender, knownToTenant, hasAppAccount, registeredByThisTenant, mergedIntoPatientId, nationality, maskedPassportNumber, guardianPatientIds }` (phone masked unless the tenant has a file). Audited without the search text; never clinical data |
| `POST /tenant/patients/{guardianPatientId}/dependents` | `TenantAdmin`, `Reception` | Family link after the desk checked the papers: `{ relationship, dependentPatientId?, newDependent?: { id?, fullName, dateOfBirth, gender, healthDataConsent, historySharingConsent?, nationalId?, passportNumber?, nationality?, confirmNotDuplicate }, id? }` (exactly one of the first two). `201 DependentLinkResponse { id, guardianPatientId, dependentPatientId, relationship, verifiedByDesk, verifiedAtUtc, endedAtUtc, endReason, dependent }`. The guardian must be a patient of the tenant (`404 PATIENT_NOT_FOUND`) aged 18 or more; `Parent` needs a dependent under 18; a dependent without a document must be under 18 (`400 IDENTITY_DOCUMENT_REQUIRED`); `409 GUARDIANSHIP_NOT_ELIGIBLE`, `DEPENDENT_ALREADY_LINKED`, `POSSIBLE_DUPLICATE_PATIENT`. A new dependent has no phone or email. Audited `LinkDependent` |
| `GET /tenant/patients/{guardianPatientId}/dependents` | Tenant staff | Open links with each dependent's card |
| `POST /tenant/patients/{guardianPatientId}/dependents/{dependentPatientId}/end` | `TenantAdmin`, `Reception` | `{ reason }`; the guardian loses access at once; `404 DEPENDENT_LINK_NOT_FOUND`; audited |
| `GET /tenant/patients/{patientId}` | Tenant staff | Card of a patient the tenant has a file for, else `404 PATIENT_NOT_FOUND` |
| `GET /tenant/patients/duplicates` | `TenantAdmin`, `Reception` | `{ matchReason: "NameAndDateOfBirth", patients: [card] }` groups |
| `POST /tenant/patients/{targetPatientId}/merge` | `TenantAdmin`, `Reception` | `{ sourcePatientId, reason }`. The source must be desk-registered by this tenant, without an app account and unknown to other tenants (`409 PATIENT_MERGE_NOT_ALLOWED`); `409 PATIENT_ALREADY_MERGED`. Nothing is deleted; the tenant's own records of the source (bookings, visits, inpatient requests and admissions, charge items and account entries, consultations with an independent consultant or at the tenant, clinical summary entries) move to the target; when both have an open admission the duplicate's (with its chart, charges and deposits) stays on the duplicate and the response lists `warnings: ["SOURCE_OPEN_ADMISSION_KEPT"]` so the desk can finish one of the two admissions (`warnings` is empty otherwise, and absent on the list and undo responses) |
| `GET /tenant/patient-merges`, `POST /tenant/patient-merges/{mergeId}/undo` | list: `TenantAdmin`, `Reception`; undo: `TenantAdmin` | Undo `{ reason }` moves exactly the moved records back; a merge message that reaches a module after the undo moves nothing there; `404 PATIENT_MERGE_NOT_FOUND` |

Acting for a dependent: a guardian uses `dependentPatientId` on `POST /hospital-bookings/schedules/slots/{slotId}/hold` (query), `POST /hospital-bookings/bookings/online` (body), `GET /hospital-bookings/bookings`, `GET /hospital-bookings/patients/me/visits`, `GET /billing/me/running-bills/...` (query) and `POST /consultations` (body). Booking detail, cancel, confirm-attendance, check-in code, feedback, ticket, receipt and visit print accept the guardian like the patient. Every action and read is audited; anyone else gets `403 DEPENDENT_NOT_LINKED` (or `403 FORBIDDEN` on a booking). Every guardian with an open link receives the dependent's booking notifications (confirmation, reminder with its links, reschedule, swap, cancellation including system cancellations, no-show, waitlist offer, feedback request, refund) in the guardian's own inbox and channels, with the child's first name in the in-app text only and `dependentPatientId` in `metadataJson`; a link ended at the desk stops them at once.

### 17.3 Schedule rules and follow-up

| Route | Who | Notes |
|---|---|---|
| `GET`, `PUT /hospital-bookings/doctors/{doctorUserId}/working-hours` | read: tenant staff (`?hospitalCenterId=`); write: `TenantAdmin`, `Reception`, the doctor for themselves | `{ hospitalCenterId, days: [{ dayOfWeek, start: "HH:mm", end }] }` in `HospitalBookings:TimeZone`; replaces the set; empty removes the restriction |
| `GET /hospital-bookings/schedule-blocks` | Tenant staff | Filters `hospitalCenterId`, `doctorUserId`, `from`, `to` |
| `POST /hospital-bookings/schedule-blocks` | `TenantAdmin`, `Reception`, a doctor (own vacation) | `{ kind, startUtc, endUtc, reason, doctorUserId? (vacation), hospitalCenterId? (holiday of one branch) }`; `201 { block, withdrawnSlotIds, affectedBookingIds }`: free slots inside are withdrawn, booked ones are kept and the desk and doctor get `SCHEDULE_BLOCK_CONFLICT` |
| `DELETE /hospital-bookings/schedule-blocks/{blockId}` | Same | `204`; `404 SCHEDULE_BLOCK_NOT_FOUND` |
| `GET`, `PUT /hospital-bookings/doctors/{doctorUserId}/follow-up-policy` | read: tenant staff; write: `TenantAdmin` | `{ freeFollowUpDays: 0..90 }`; audited |
| `GET /hospital-bookings/patients/{patientId}/follow-up-eligibility?doctorUserId=&at=`; `GET /hospital-bookings/patients/me/follow-up-eligibility?hospitalCenterId=&doctorUserId=&at=` | `TenantAdmin`, `Reception`; `Patient` | `{ eligible, windowDays, originalBookingId, windowEndsAtUtc }` |

A free follow-up is requested explicitly (`useFreeFollowUp`), once per completed visit with the same doctor and tenant inside the doctor's window.

### 17.4 Cash drawer

| Route | Who | Notes |
|---|---|---|
| `POST /hospital-bookings/cash-drawer/shifts` | `TenantAdmin`, `Reception` | `{ id?, hospitalCenterId, openingBalance, openedOnDeviceAtUtc? }`; `201 CashDrawerShiftReport`; `409 CASH_DRAWER_SHIFT_ALREADY_OPEN`; works in a batch |
| `GET /hospital-bookings/cash-drawer/shifts/current?hospitalCenterId=` | `TenantAdmin`, `Reception` | The caller's open drawer with running totals |
| `POST /hospital-bookings/cash-drawer/shifts/{shiftId}/close` | The cashier or `TenantAdmin` | `{ countedCash, notes? }`; a variance needs `notes` (`400 VALIDATION_ERROR`); `409 CASH_DRAWER_SHIFT_CLOSED`, `409 CONCURRENCY_CONFLICT`; audited |
| `GET /hospital-bookings/cash-drawer/shifts`, `.../shifts/{shiftId}`, `.../shifts/{shiftId}/report.pdf` | `SuperAdmin` (read), `TenantAdmin`, `Reception` (own) | `CashDrawerShiftReport { shift, cashCollected, cashRefunded, nonCashCollected, expectedCash, collections: [{ paymentMethod, count, amount }], refunds, deposits, depositRefunds, document }` |

### 17.5 Queue, check-in, reminders, waitlist, feedback

| Route | Who | Notes |
|---|---|---|
| `POST /hospital-bookings/bookings/{id}/call-in` | Tenant staff (a doctor: own bookings) | Arrived patients only (`409 INVALID_STATUS_TRANSITION`) |
| `GET /hospital-bookings/queue-display?hospitalCenterId=&departmentId=` | Tenant staff | `{ hospitalCenterId, hospitalName, generatedAtUtc, departments: [{ departmentId, departmentName, roomNumber, nowServing: [{ queueNumber, doctorName, calledAtUtc }], waiting, waitingCount }] }`; queue numbers, department, room and doctor name only, never patient names. Poll it. Waiting-room screens use the device route ([Devices](#141-devices-and-sessions)) instead of a staff account |
| `POST /hospital-bookings/bookings/{id}/check-in-token` | `Patient` (own or a linked dependent's booking) | `{ bookingId, token, expiresAtUtc }`; from 2 hours before the start to the end (`409 CHECK_IN_NOT_AVAILABLE`); no idempotency |
| `POST /hospital-bookings/check-in/qr` | `TenantAdmin`, `Reception` (kiosk) | `{ token }`; `400 ACTION_TOKEN_INVALID`; another tenant `404 BOOKING_NOT_FOUND` |
| `POST /hospital-bookings/booking-links/confirm`, `.../cancel` | Anyone holding the reminder token (no sign-in, rate limited) | `{ token, reason? }` returns `{ bookingNumber, scheduledStartUtc, status, attendanceConfirmed, refundEligible }`; cancel follows the patient refund rule |
| `POST /hospital-bookings/bookings/{id}/confirm-attendance` | `Patient` | In-app confirmation |
| `POST /hospital-bookings/waitlist` | `Patient` | `{ hospitalCenterId, doctorUserId, date: "yyyy-MM-dd" }`; `409 WAITLIST_ALREADY_JOINED` |
| `GET /hospital-bookings/waitlist/me`, `DELETE /hospital-bookings/waitlist/{entryId}` | `Patient` | An `Offered` entry shows `offeredSlotId`, `offeredBookingId`, `offerExpiresAtUtc`: pay with `POST /bookings/online { scheduleSlotId }`; `404 WAITLIST_ENTRY_NOT_FOUND` |
| `GET /hospital-bookings/waitlist?hospitalCenterId=` | Tenant staff (a doctor: own) | Waiting and offered entries with patient names |
| `POST /hospital-bookings/bookings/{id}/feedback` | `Patient` (own completed visit, within 30 days, once) | `{ rating: 1..5, comment? }`; `409 FEEDBACK_NOT_ALLOWED`, `409 FEEDBACK_ALREADY_SUBMITTED` |
| `GET /hospital-bookings/feedback` | `TenantAdmin` | `{ id, hospitalCenterId, departmentId, departmentName, doctorUserId, doctorName, rating, comment, submittedAtUtc }`; never the patient or booking |

Reminders go by email and the patient app only. Reminder links and QR codes are signed, single purpose, short lived and bound to one booking.

---

## 18. Consultations

### 18.1 Herbs catalog and consultants

- `GET /api/consultations/herbs?pageNumber=&pageSize=&search=&isApprovedForPrescription=` and `GET /api/consultations/herbs/{id}` (any authenticated user; `404 HERB_NOT_FOUND`): items `{ id, scientificName, arabicCommonName, englishCommonName, activeIngredients, contraindicationsJson, standardPreparationForms, isApprovedForPrescription }`.
- `POST /api/consultations/herbs` (`SuperAdmin`): same fields, `201`, audited `CreateHerb`; clinicians get `403`. A prescription referencing a herb not approved for prescription is `400 HERB_NOT_APPROVED`.
- `GET /api/consultations/consultants?pageNumber=&pageSize=&specialization=`: verified, active and available consultants, newest verification first; tenant-affiliated ones only while their tenant's `Consultations` module is enabled. Public shape `{ id, fullName, specialization, bio, consultationFee, isAvailableForRequests, verifiedAtUtc }` (no user id, tenant id, license, account or subscription fields).
- `GET /api/consultations/consultants/me`, `POST`/`PUT /api/consultations/consultants/me/profile` (`ClinicalStaff`): `syndicateLicenseNumber`, `licenseDocumentUrl`, `specialization`, `bio`, `consultationFee` (negative `400 INVALID_AMOUNT`). License verification is a `SuperAdmin` action ([Consultants](#53-consultants-superadmin)).
- `POST /api/consultations/consultants/me/slots` (`Consultant`, `Pharmacist`, `Doctor`): one slot or bulk generation (`{ startAtUtc, endAtUtc, slotDurationMinutes }`), `201` with slots `{ id, consultantProfileId, startAtUtc, endAtUtc, status, consultationId, heldUntilUtc }`; `409 SLOT_OVERLAP`.
- `DELETE /api/consultations/consultants/me/slots/{slotId}`: `200 { id, deleted: true }`; `409 INVALID_STATUS_TRANSITION` when held or booked.
- `GET /api/consultations/consultants/{consultantProfileId}/slots?pageNumber=&pageSize=&from=&to=`: future `Available` slots. The page is empty for everyone but the consultant while the consultant cannot be booked (suspended, unverified or unavailable). `404 CONSULTANT_NOT_FOUND`.
- `PUT /api/consultations/consultants/me/availability` `{ isAvailable }` returns `{ consultantProfileId, isAvailableForRequests, verificationStatus }`. `403 CONSULTANT_NOT_VERIFIED`, `403 CONSULTANT_SUSPENDED`.

### 18.2 Requests and lifecycle

Flow: patient `POST /consultations` (`PendingApproval`, slot `Held`) -> consultant `accept` (`AcceptedAwaitingPayment`, or `AwaitingFeeApproval` then patient `approve-fee`) -> patient `POST /core/payments/checkout` (`Confirmed`, slot `Booked`, chat room opened) -> chat and video -> consultant `prescriptions` (`Completed`, chat read-only). Reject or hold expiry returns the slot to `Available`.

**`POST /api/consultations`** (`Patient`)

```json
{ "consultantProfileId": "5555...", "chiefComplaintAndSymptoms": "Persistent migraines and difficulty sleeping.",
  "clinicalSummaryConsentGranted": true, "durationHours": 24, "availabilitySlotId": "a1b2c3d4-..." }
```

With `availabilitySlotId` the slot is atomically held and the consultation carries `scheduledStartUtc` and `scheduledEndUtc` (`409 SLOT_UNAVAILABLE` if taken). The patient always comes from the token (`400 INVALID_PATIENT_IDENTITY` without a patient claim; a body `patientId` is ignored). `durationHours` (default 24, 1 to 72) sets `expiresAtUtc`; a request not accepted, approved and paid by then is expired by a background job (`CONSULTATION_EXPIRED`), and checkout after it is `409 CONSULTATION_EXPIRED`. The consultant's fee at request time is stored as `requestedFeeAmount`; the consultant is notified (`CONSULTATION_REQUESTED`). A consultant who is unverified, unavailable or suspended answers one generic `400 CONSULTANT_UNAVAILABLE`. Response `201 ConsultationResponse`: `{ id, patientId, consultantProfileId, tenantId, agreedFeeAmount, chiefComplaintAndSymptoms, clinicalSummaryConsentGranted, status, rejectionReason, requestedAtUtc, expiresAtUtc, acceptedAtUtc, completedAtUtc, patientName, consultantName, consultantSpecialization, chatRoomId, unreadMessageCount, lastMessageAtUtc, availabilitySlotId, scheduledStartUtc, scheduledEndUtc, refundedAtUtc }`.

For a dependent child a guardian adds `dependentPatientId` and `dependentWeightKg` (0.3 to 250 kg, two decimals; required with a dependent and refused without one, `400 VALIDATION_ERROR`; entered or confirmed from `lastWeightKg` of `GET /core/patients/me/dependents`). Only a guardian with an open family link may send it; anyone else, an unknown id or the caller's own id gets `403 DEPENDENT_NOT_LINKED`. The consultation's `patientId` is the child, `clinicalSummaryConsentGranted` is the guardian's consent to share the child's brief, and the response adds `isForDependent`, `actingGuardianPatientId`, `dependentWeightKg`, `dependentWeightRecordedAtUtc`, `dependentDateOfBirth`, `dependentAgeYears`, `dependentAgeMonths` (shown to the consultant before prescribing; null for `SuperAdmin`; null or false on an own consultation). Only the acting guardian (the sender) is the patient side: lists, reads, approves a fee change, pays (anyone else `403 FORBIDDEN`; refunds go to the guardian), cancels, chats, uploads attachments and joins video with its own token and display name, all only while the link stays open. Other linked guardians receive notifications only, without the free-text cancellation or expiry reason (only the acting guardian's copy carries it, in the message and the metadata). The weight is stored on the consultation and on the child's record, and the prescription is issued on the child.

- `GET /api/consultations?pageNumber=&pageSize=&status=`: the caller's consultations (patient or consultant, a guardian's requested ones) with display metadata. `SuperAdmin` sees all but `patientName`, `chiefComplaintAndSymptoms`, `rejectionReason` and `cancellationReason` are null.
- `POST /api/consultations/{id}/accept` (`ClinicalStaff`) `{ fee? }`: fee defaults to `requestedFeeAmount` and must be greater than zero (`400 INVALID_AMOUNT`). The account must be active (`403 CONSULTANT_SUSPENDED`) and verified (`403 CONSULTANT_NOT_VERIFIED`); a tenant consultant needs the tenant's `Consultations` module (`403 SUBSCRIPTION_INACTIVE` when read-only). Equal fee: `AcceptedAwaitingPayment` and `CONSULTATION_ACCEPTED`; different fee: `AwaitingFeeApproval`, audited `ConsultationFeeOverride`, `CONSULTATION_FEE_CHANGED`, and checkout answers `409 FEE_APPROVAL_REQUIRED` until the patient approves.
- `POST /api/consultations/{id}/approve-fee` (`PatientOnly`): `AwaitingFeeApproval` to `AcceptedAwaitingPayment`; audited; another patient `403`, other status `409 INVALID_STATUS_TRANSITION`. To refuse the fee the patient cancels (nothing was paid).
- `POST /api/consultations/{id}/reject` (`ClinicalStaff`) `{ rejectionReason }` (required): from `Pending` or `PendingApproval`; closes the room, releases the slot; the patient gets `CONSULTATION_REJECTED` without the reason text; audited.
- `POST /api/consultations/{id}/cancel` (the patient owner, the acting guardian, or the assigned consultant; `SuperAdmin` `403`) `{ cancellationReason }` (required). A patient cancellation is refund-eligible (`RefundPending`) only while the consultant has not started (no consultant message and no video session) and, for a scheduled consultation, at least 24 hours before `scheduledStartUtc`; otherwise the payment stays `Paid` (audited `NoRefundCancellation`) and only the consultant can still refund. A consultant cancellation is always refundable. Closes the room, releases a future slot, writes audit.
- `GET /api/consultations/{id}`: `{ consultation, chatRoomId, isChatReadOnly, chatRoom: { id, isReadOnly, openedAtUtc, closedAtUtc }, prescription, videoSession, unreadMessageCount }`. For `SuperAdmin` the clinical fields and `patientName` are null, `prescription` is omitted and video room details are null.

### 18.3 Checkout (`POST /api/core/payments/checkout`, `Patient`)

Request `{ consultationId, amount, currency? }`. The payable amount is the consultation's `agreedFeeAmount`, loaded server-side; every check runs before the gateway is called, so a rejected request never charges:

| Check (in order) | Result |
|---|---|
| `amount <= 0` | `400 INVALID_AMOUNT` |
| Consultation missing / another patient's | `404 CONSULTATION_NOT_FOUND` / `403 FORBIDDEN` |
| A non-failed payment already exists (also a concurrent checkout) | `409 PAYMENT_ALREADY_EXISTS` |
| Status `AwaitingFeeApproval` / not `AcceptedAwaitingPayment` | `409 FEE_APPROVAL_REQUIRED` / `409 INVALID_STATUS_TRANSITION` |
| `expiresAtUtc` passed | `409 CONSULTATION_EXPIRED` |
| Slot no longer held | `409 SLOT_UNAVAILABLE` |
| `amount` differs from the agreed fee / `currency` differs from `Payments:Currency` | `400 AMOUNT_MISMATCH` / `400 CURRENCY_MISMATCH` |
| No commission rate in effect for the consultant | `409 COMMISSION_RATE_NOT_SET` |

The gateway is charged once with key `consultation-payment-{paymentId}` (a retry after a decline is a new attempt) and the payment becomes `Paid` with the consultant's pending earning and commission ledger entries. A decline is `409 PAYMENT_GATEWAY_FAILED` (retry allowed). A gateway error or timeout during capture, or a failure to confirm the consultation after a charge, moves the payment to `RequiresManualReview` (never deleted) and answers `409 PAYMENT_REQUIRES_MANUAL_REVIEW`; a client disconnect never interrupts the charge. A payment left `Pending` by a crashed request moves to manual review after `Payments:PendingChargeTimeoutMinutes` (15). The stored currency is always `Payments:Currency`. Response `200 { paymentId, status: "Paid", gatewayTransactionId }`. `POST /api/core/payments/mock-pay` exists only in Development.

### 18.4 Video

The backend selects the video server through `IVideoProvider` (self-hosted Jitsi or JaaS). Clients never hardcode a server or room: always use `serverUrl`, `roomName` and `token` from `VideoJoinResponse`. Both routes ignore `Idempotency-Key` (the response carries a token) and are not batchable.

- `POST /api/consultations/{id}/start-video` (`ClinicalStaff`, own consultation): from `Confirmed`, `ActiveChat` or `InVideoCall` (`409 INVALID_STATUS_TRANSITION`). Creates a random room per call (starting again ends the previous session and sends `VideoCallEnded` for it), sets `InVideoCall`, broadcasts `VideoCallStarted` and `IncomingVideoCall` (no room, no token) and returns the consultant's own token with the moderator flag. Two concurrent starts never leave two active sessions (the loser gets `409 CONCURRENCY_CONFLICT`). Audited without the token.
- `POST /api/consultations/{id}/join-video`: the consultation's patient (or acting guardian) or consultant gets its own token; any other caller `403`. Only while `InVideoCall` with an active session, else `409 VIDEO_CALL_NOT_ACTIVE`. Call it on `IncomingVideoCall` and again when a token expired or to rejoin. `isModerator` is true only for the consultant.
- `POST /api/consultations/{id}/end-video` (consultant): only from `InVideoCall`; ends the session, status `ActiveChat`, closes the room on self-hosted Jitsi when `Jitsi:EndMeeting:Url` is set (an unreachable server is logged, not an error), broadcasts `VideoCallEnded`. Returns `{ consultationId, videoSessionId, status, endedAtUtc, durationSeconds }`.

`VideoJoinResponse`: `{ videoSessionId, consultationId, provider, serverUrl, roomName, joinUrl, token, tokenExpiresAtUtc, isModerator, status, startedAtUtc }`. With JaaS `serverUrl` is `https://8x8.vc` and `roomName` is `<app id>/<room>`. `joinUrl` never contains the token: pass `token` to the SDK as the JWT (append `?jwt=` only when opening the URL directly). The token is room-scoped, participant-specific and expires after `Video:TokenLifetimeMinutes` (10); call `join-video` again to rejoin. Calls are never recorded, live-streamed or transcribed. Hang up on `VideoCallEnded`; afterwards `join-video` is `409`. Client snippets are in [Client snippets](#20-client-snippets).

### 18.5 Prescriptions

`POST /api/consultations/{id}/prescriptions` (any assigned `Consultant`, `Pharmacist` or `Doctor`): supports `Herb`, `Medication` or mixed items, updates the patient's clinical summary in Core, locks the chat room, ends any active video, broadcasts `PrescriptionIssued` and is audited. Referenced herbs must exist (`404 HERB_NOT_FOUND`) and be approved (`400 HERB_NOT_APPROVED`). `pdfDocumentUrl` (optional) must be the `attachmentUrl` or file id of a PDF the calling consultant uploaded to this consultation and confirmed (a file still scanning is accepted, a rejected one not), else `400 INVALID_ATTACHMENT`.

```json
{ "clinicalDiagnosisSummary": "Lumbar muscle strain with mild sleep disturbance",
  "items": [
    { "itemType": "Medication", "herbId": null, "name": "Ibuprofen 400mg", "dosage": "1 tablet", "frequency": "Twice daily after meals", "duration": "7 days", "instructions": "Take with food" },
    { "itemType": "Herb", "herbId": "5170...", "name": "Matricaria chamomilla", "dosage": "2g dried flower infusion", "frequency": "Once daily at night", "duration": "14 days", "instructions": "Steep in 200ml boiling water for 10 minutes" } ],
  "interactionWarnings": "Monitor GI tolerance with NSAID therapy.", "dietaryAndLifestyleInstructions": "Maintain hydration.",
  "durationDays": 14, "pdfDocumentUrl": null }
```

Response `200`: `{ prescriptionId, prescriptionNumber ("RX-20261205-9B2F10A4"), consultationId, patientId, consultantProfileId, clinicalDiagnosisSummary, interactionWarnings, dietaryAndLifestyleInstructions, durationDays, pdfDocumentUrl, issuedAtUtc, consultationStatus: "Completed", chatRoomClosed: true, items: [{ id, itemType, herbId, name, dosage, frequency, duration, instructions }] }`.

### 18.6 Chat messages

Hub methods and events: [SignalR_Contract.md](SignalR_Contract.md). The REST equivalents:
- `POST /api/consultations/{id}/messages` `{ messageContent, attachmentFileId?, messageType?, id? }`: same rules as hub `SendMessage`; `201 ChatMessageResponse`, also broadcast as `ReceiveMessage`. `409 CHAT_CLOSED`, `400 INVALID_ATTACHMENT`, `409 DUPLICATE_RESOURCE`, `400 VALIDATION_ERROR` without content and attachment. Chat is open only while the paid consultation is in progress; messages and files are part of the medical record and are never edited or deleted.
- `POST /api/consultations/{id}/messages/delivered` and `/read` (optional `upToMessageId`): `{ chatRoomId, markedCount, atUtc }`; the room receives `MessagesDelivered` or `MessagesRead`.
- `GET /api/consultations/{id}/messages/history?limit=50&before={messageId}`: newest first with a cursor `{ items, hasMore, nextBefore }` (limit 1 to 100); new messages never shift loaded pages.
- `GET /api/consultations/{id}/messages?pageNumber=&pageSize=50`: full transcript oldest first. Only the consultation's patient (or acting guardian) and consultant may read it (`403` for anyone else, `SuperAdmin` included). A message is `{ id, chatRoomId, senderUserId, senderRole, messageType, messageContent, attachmentUrl, isRead, sentAtUtc, status (Sent, Delivered, Read), deliveredAtUtc, readAtUtc, attachmentFileId, attachment }`.

### 18.7 Chat attachments

The API never carries file bytes. Every attachment route is for the consultation's patient and consultant only (`403` for anyone else, `SuperAdmin` included). Uploads are accepted only while the paid consultation is in progress (`409 CHAT_CLOSED`); reading stays possible afterwards.

Limits (`Media` settings): `image/jpeg`, `image/png`, `image/webp` up to 10 MB (`image/heic` and `image/heif` are refused with `400 INVALID_FILE_TYPE` while `Media:HeicEnabled` is false, the default; apps convert photos to JPEG before upload); `video/mp4`, `video/quicktime` up to 25 MB and 60 seconds (`400 MEDIA_DURATION_TOO_LONG`); `application/pdf` up to 15 MB; voice notes (`audio/mp4`, `audio/x-m4a`, `audio/aac`, `audio/mpeg`, `audio/ogg`, `audio/webm`) up to 5 MB and 120 seconds. The extension must match the type. Quotas: 200 MB per consultation (`409 ATTACHMENT_QUOTA_EXCEEDED`) and 50 GB per tenant, independent consultant or patient (`409 STORAGE_QUOTA_EXCEEDED`); a tenant's quota and rates come from its plan; upload requests are limited to 60 per minute per partition and 20 per user (`429 UPLOAD_RATE_LIMITED` with `Retry-After`). Rejected, expired or never uploaded files do not count.

1. `POST /api/v1/consultations/{id}/attachments/uploads` `{ fileName, contentType, sizeBytes, durationSeconds?, fileId? }` (`fileId` is a client id, `409 DUPLICATE_RESOURCE`). `201 { attachmentUrl, upload: { fileId, uploadUrl, uploadMethod: "PUT", uploadHeaders, uploadExpiresAtUtc, maxSizeBytes, requiredSizeBytes, file: { id, kind, fileName, contentType, sizeBytes, status: "PendingUpload" } } }`. `requiredSizeBytes` is the declared `sizeBytes`: the body sent to `uploadUrl` must have exactly that length (`maxSizeBytes` carries the same value). Patient document uploads (`POST /api/v1/core/patients/me/documents/uploads`) return the same `upload` object.
2. Send the bytes with `uploadMethod` to `uploadUrl` with exactly `uploadHeaders` and no `Authorization` header (the link is the authorization; valid `Media:UploadLinkMinutes`, 15). Upload exactly `requiredSizeBytes`: with S3 storage it is a signed `Content-Length`, and any other length is refused by the storage. In Development the link points at `/api/v1/files/local/{token}` on the API.
3. `POST /api/v1/consultations/{id}/attachments/{fileId}/confirm` (uploader only, within `Media:ConfirmWindowMinutes`, 60): `409 UPLOAD_NOT_RECEIVED`, `409 UPLOAD_EXPIRED`, `400 FILE_TOO_LARGE` (the file is rejected). The file is then `Queued` in quarantine; calling it again returns the current state.
4. Send a message with the attachment right away, or wait. The media worker checks the real signature, scans for malware, strips image metadata, checks media duration and builds thumbnails and previews; the room receives `AttachmentStatusChanged`.
5. `GET /api/v1/consultations/{id}/attachments/{fileId}` returns `{ attachmentUrl, file, links }`. `file.status` is `PendingUpload`, `Queued`, `Processing`, `Ready`, `Rejected` (with `file.rejectionCode`) or `Failed`. `links` exist only for `Ready`: `{ url, thumbnailUrl, previewUrl, expiresAtUtc }`, signed for `Media:DownloadLinkMinutes` (5); request again when they expire. PDFs download as attachments; images, video and audio play inline with range requests. `GET /api/v1/consultations/{id}/attachments?pageNumber=&pageSize=` lists files newest first. Another consultation's file id is `404 FILE_NOT_FOUND`.

Mobile clients should compress media before step 1 and resume or restart interrupted uploads. Storage outages answer `503 STORAGE_UNAVAILABLE` for file operations only.

- `POST /api/consultations/{id}/attachments/from-document` (`PatientOnly`) `{ documentId, fileId? }`: server-side copy of one of the patient's documents into the consultation (`201 AttachmentResponse`); `404 DOCUMENT_NOT_FOUND`.
- `POST /api/consultations/{id}/attachments/{fileId}/save-to-documents` (`PatientOnly`) `{ title, documentId?, dependentDocumentId? }`: saves a `Ready` chat file to the patient's documents, also after the consultation ended (`201` with `{ id, patientId, title, source: "ConsultationChat", sourceConsultationId, file, createdAtUtc, dependentCopy }`); `409 ATTACHMENT_NOT_READY`, `409 DUPLICATE_RESOURCE` for a used id. For a dependent's consultation the acting guardian's save writes two copies, all or nothing: one in the guardian's own documents (`id`, `documentId`; kept after the family link ends) and one in the child's documents (`dependentCopy`, `dependentDocumentId`; the two ids must differ), each with its own stored file and quota (both libraries' quota and upload rate are checked before anything is copied, so a refusal such as `409 STORAGE_QUOTA_EXCEEDED` for a full child library saves neither copy); audited `SaveDependentConsultationDocument`. Otherwise `dependentCopy` is `null` and `dependentDocumentId` is ignored.

---

## 19. End-to-End Consultation Sequence

```mermaid
sequenceDiagram
    autonumber
    actor Patient as Patient (Flutter app)
    participant API as Backend
    participant Hub as ConsultationHub
    actor Pharm as Consultant (web)

    Patient->>API: GET /api/consultations/consultants
    Patient->>API: POST /api/consultations (PendingApproval)
    API-->>Pharm: Notification CONSULTATION_REQUESTED
    Pharm->>API: GET /api/core/patients/{id}/clinical-summary
    Pharm->>API: POST /api/consultations/{id}/accept
    API-->>Patient: CONSULTATION_ACCEPTED (or CONSULTATION_FEE_CHANGED, then approve-fee)
    Patient->>API: POST /api/core/payments/checkout (Confirmed, chat room opened)
    Patient->>Hub: JoinRoom(chatRoomId)
    Pharm->>Hub: JoinRoom(chatRoomId)
    Patient->>Hub: SendMessage
    Hub-->>Pharm: ReceiveMessage
    Pharm->>API: POST /api/consultations/{id}/start-video (moderator token)
    Hub-->>Patient: IncomingVideoCall (no room, no token)
    Patient->>API: POST /api/consultations/{id}/join-video (own token), then joins Jitsi
    Pharm->>API: POST /api/consultations/{id}/end-video
    Hub-->>Patient: VideoCallEnded
    Pharm->>API: POST /api/consultations/{id}/prescriptions
    Hub-->>Patient: PrescriptionIssued (room read-only, Completed)
```

---

## 20. Client Snippets

### SignalR (`/hubs/consultation`)

Endpoint `https://<api-domain>/hubs/consultation?access_token=<JWT>` (WebSockets with Long Polling fallback). Methods, events, payloads and refusals: [SignalR_Contract.md](SignalR_Contract.md). Both hubs close a connection when its access token expires (reconnect with a refreshed token) and when the user or tenant is deactivated.

React (`@microsoft/signalr`):

```typescript
const connection = new HubConnectionBuilder()
  .withUrl('/hubs/consultation', { accessTokenFactory: () => token, transport: HttpTransportType.WebSockets, skipNegotiation: true })
  .withAutomaticReconnect([0, 2000, 5000, 10000])
  .build();
connection.on('ReceiveMessage', (message) => { /* append to the chat */ });
connection.on('IncomingVideoCall', (call) => { /* POST /api/v1/consultations/{call.consultationId}/join-video */ });
connection.on('VideoCallEnded', () => { /* hang up */ });
connection.on('PrescriptionIssued', () => { /* chat is now read-only */ });
await connection.start();
await connection.invoke('JoinRoom', chatRoomId);
await connection.invoke('SendMessage', chatRoomId, content, 'Text', null);
```

Flutter (`signalr_netcore`):

```dart
final connection = HubConnectionBuilder()
    .withUrl('$baseUrl/hubs/consultation',
        options: HttpConnectionOptions(accessTokenFactory: () async => jwtToken, transport: HttpTransportType.WebSockets, skipNegotiation: true))
    .withAutomaticReconnect(retryDelays: [0, 2000, 5000, 10000])
    .build();
connection.on('ReceiveMessage', (args) { final message = args?.first as Map<String, dynamic>; });
connection.on('IncomingVideoCall', (args) { /* POST /api/v1/consultations/$id/join-video for serverUrl, roomName, token */ });
await connection.start();
await connection.invoke('JoinRoom', args: [chatRoomId]);
await connection.invoke('SendMessage', args: [chatRoomId, content, 'Text', null]);
```

### Jitsi

Take `serverUrl`, `roomName` and `token` from `VideoJoinResponse`; never log or share the token.

React (`@jitsi/react-sdk`):

```tsx
<JitsiMeeting
  domain={serverUrl.replace(/^https?:\/\//, '')}
  roomName={roomName}
  jwt={token}
  configOverwrite={{ disableDeepLinking: true, prejoinPageEnabled: false }}
  userInfo={{ displayName }}
  onReadyToClose={onCallEnded}
  getIFrameRef={(iframe) => { iframe.style.height = '100%'; iframe.style.width = '100%'; }}
/>
```

Flutter (`jitsi_meet_flutter_sdk`):

```dart
final options = JitsiMeetConferenceOptions(
  serverURL: serverUrl, room: roomName, token: token,
  configOverrides: {'startWithAudioMuted': false, 'startWithVideoMuted': false},
  featureFlags: {'welcomepage.enabled': false, 'prejoinpage.enabled': false, 'invite.enabled': false},
  userInfo: JitsiMeetUserInfo(displayName: userName),
);
await JitsiMeet().join(options, JitsiMeetEventListener(conferenceTerminated: (url, error) {}));
```

---

## 21. Client Types

The API is client-agnostic: the same routes, policies, tenant isolation, audit and error contract serve every client.

| Client | Technology | Roles | Typical needs |
|---|---|---|---|
| Reception desk | Flutter desktop or web | `Reception`, `TenantAdmin` | Walk-in and online bookings, check-in, payments, refunds, receipts and tickets on a thermal printer, offline operation |
| Staff tablet | Flutter | `Doctor`, `Nurse`, `Reception` | Today's patients, visits and prescriptions, ward chart, offline operation |
| Patient app | Flutter | `Patient` | Booking, payment, consultations, chat, video, notifications, own history, family accounts |
| Waiting-room screen | Any | `QueueDisplay` device | Polls the queue feed with its device key |
| Dashboards | Web | `Consultant`, `TenantAdmin`, `SuperAdmin` | Reports, management, consultations |

- Generate clients from the OpenAPI document and branch on `code`, never on `message`; treat unknown codes as their status class.
- Send an `Idempotency-Key` on every change and reuse it for retries ([Idempotency](#33-idempotency)).
- Refresh tokens as described in [Tokens and sessions](#13-tokens-and-sessions); browser apps should keep the refresh token in memory or behind their own backend-for-frontend.
- Printing: render the JSON `PrintableDocument` locally (ESC/POS or browser printer, Arabic and right-to-left included) or download the server PDF ([Paging and printable documents](#37-paging-and-printable-documents)).
- The Postman collection in `docs/api-collection/` is the reference sequence for each main flow. Set `baseUrl` (default `http://localhost:5201`), start the API in Development (seeded SuperAdmin and consultant, mock payment gateway, mock video) and run the folders in order; it provisions its own tenant, staff and patient with unique names, so it can be re-run. The step marked "(after media worker)" needs the media worker (`dotnet run --project backend/src/Erp.MediaWorker` with the same `FileStorage:RootPath`); resend it until `file.status` is `Ready`. A backend test replays the collection on every build and checks that every request targets an existing route.

---

## 22. Planned, Not Built

None of the routes below exist yet. Behavior and access rules are designed in [Architecture.md](Architecture.md). Routes will use the canonical `/api/v1` form, honor `Idempotency-Key`, accept client ids on offline-capable creates, page lists with `PagedResult<T>`, and add their error codes to [API_Error_Catalog.md](API_Error_Catalog.md) when built.

### 22.1 Remaining inpatient features

- Bed reservations: `reserve-bed` and `release-bed` on admission requests.
- Ward shift assignments: `GET`, `POST /api/v1/inpatient/wards/{wardId}/shift-assignments`, `DELETE .../{assignmentId}` (codes `SHIFT_NOT_DEFINED`, `SHIFT_ASSIGNMENT_NOT_FOUND`); until they exist, chart access is the interim rule in [Clinical chart](#132-clinical-chart-apiv1inpatient).
- `PUT /api/v1/inpatient/admissions/{admissionId}/discharge-summary` for new summary versions after the order.
- Per-tenant versioned early warning policy (`GET`, `PUT /api/v1/inpatient/early-warning-policy` with clinical sign-off) and an admission-level SpO2 scale setting.
- Ward medication round, ward safety-flag list, the downtime report (`.../downtime-report` and PDF), per-admission clinical change feeds and the extra change feeds of wards, rooms, requests, shift assignments and deposits.
- Reports `inpatient.bed-occupancy`, `inpatient.admissions`, `inpatient.ews-response`, `inpatient.medication-safety`, `inpatient.handover-compliance`.

### 22.2 Pharmacy marketplace (`/api/v1/pharmacy-marketplace`, platform routes under `/api/v1/admin`)

Partner pharmacies (a tenant of type `Pharmacy` created by the platform administrator) sell to patients through the patient app. Patient routes need `PatientOnly`; pharmacy routes need the pharmacy roles `PharmacyOwner`, `PharmacyPharmacist` (syndicate number required; the only role that reviews prescriptions, substitutes, accepts or rejects) and `PharmacyAssistant`; platform routes need `SuperAdmin`.

Partners and catalog:

| Route | Who | Notes |
|---|---|---|
| `POST /admin/pharmacy-partners`, `GET .../{partnerId}` | `SuperAdmin` | Creates the pharmacy tenant, partner, first `PharmacyOwner` and first commission rate (required); filter `status` (verification queue is `UnderReview`) |
| `POST /admin/pharmacy-partners/{partnerId}/verify`, `/reject`, `/suspend`, `/reinstate` | `SuperAdmin` | Reason required except verify; `409 PHARMACY_VERIFICATION_INCOMPLETE` |
| `POST /admin/pharmacy-documents/{documentId}/approve`, `/reject` | `SuperAdmin` | |
| `PUT`, `GET /admin/pharmacy-partners/{partnerId}/commission` | `SuperAdmin` | Rate history |
| `GET`, `PUT /pharmacy-marketplace/partner`, `POST .../partner/submit` | pharmacy staff; `PharmacyOwner` writes | Status, missing verification items, contact data, `acceptsCash` |
| `POST /pharmacy-marketplace/documents/uploads`, `POST .../documents`, `GET .../documents`, `GET .../documents/{id}/link` | `PharmacyOwner` | Licenses with pre-signed upload |
| `GET`, `POST /pharmacy-marketplace/branches`, `PUT .../branches/{branchId}`, `PUT .../branches/{branchId}/hours` | read: staff; write: `PharmacyOwner` | Location, radius, fee, minimum, pickup |
| `GET`, `POST /pharmacy-marketplace/staff`, `POST .../staff/{userId}/deactivate` | `PharmacyOwner` | |
| `GET /pharmacy-marketplace/catalog`, `.../catalog/{itemId}/generics` | signed-in users | Medicines come only from a licensed drug catalog; `POST /admin/drug-catalog/imports` (stage), `.../{versionId}/publish`, `/discard`, listing routes (`SuperAdmin`); `503 CATALOG_SOURCE_NOT_CONFIGURED` outside Development |
| `GET`, `POST /pharmacy-marketplace/branches/{branchId}/offers`, `PUT .../offers/{offerId}`; `GET`, `POST .../products`, `PUT .../products/{productId}`; `POST /admin/pharmacy-products/{productId}/hide` | pharmacy staff; `SuperAdmin` | Price not above the official price; controlled medicines are never orderable online |

Orders and money:

| Route | Who | Notes |
|---|---|---|
| `GET /pharmacy-marketplace/me/prescriptions?dependentPatientId=` | `PatientOnly` | Orderable platform prescriptions (orderable for 30 days, each item filled once) |
| `POST /pharmacy-marketplace/orders`, `.../orders/{orderId}/photo-upload`, `GET .../pharmacies/search`, `POST .../orders/{orderId}/submit` | `PatientOnly` (or the linked guardian: a child's order is always placed by a guardian) | Draft, prescription photo, branch search, submit with `consentToShare`; at most 3 pharmacies per order |
| `POST .../orders/{orderId}/changes/approve`, `/decline`, `/checkout`, `/cancel`, `/reorder`; `GET .../me/orders`, `.../orders/{orderId}`, `.../receipt` | Patient or guardian | Card payment after the pharmacist accepts, within 30 minutes; cancel until preparation starts with full card refund |
| `GET /pharmacy-marketplace/pharmacy/orders/queue`, `.../orders/{orderId}` and status actions (`accept`, `reject`, `preparing`, `out-for-delivery`, `ready-for-pickup`, `delivered`, `picked-up`, `delivery-failed`, `cancel`, line `map`, `remove`, `quantity`, `substitute`, `propose-changes`) | pharmacy staff; `PharmacyPharmacist` for review actions | The pharmacy sees only prescription items, the patient's name and age and delivery details |
| `GET`, `PUT .../pharmacy/payout-account`, `GET .../pharmacy/balance`, `.../statements`, `.../reports/summary` | `PharmacyOwner` (summary also pharmacist) | Weekly payouts; cash commission debt netted against card earnings |
| `PUT /admin/pharmacy-partners/{partnerId}/debt-limit`, `POST .../settlements`, `.../adjustments`, `POST`, `DELETE .../payout-hold`; `GET`, `POST /admin/pharmacy-payouts/{payoutId}/resolve`; platform reports | `SuperAdmin` | Audited; aggregates only |

New notification types: `PHARMACY_VERIFICATION_UPDATED`, `PHARMACY_DOCUMENT_EXPIRING`, `PHARMACY_DOCUMENT_EXPIRED`, `PHARMACY_OFFERS_REPRICED`, `PHARMACY_ORDER_RECEIVED`, `PHARMACY_ORDER_UPDATED`, `PHARMACY_DEBT_WARNING`, `PHARMACY_CASH_PAUSED`. The platform administrator console row for pharmacies (`GET /api/admin/console/subscribers?type=Pharmacy`) is empty until partners exist.

### 22.3 Hospital pharmacy and inventory (`/api/v1/pharmacy`)

Internal hospital stock (not a retail pharmacy). Requires the `Pharmacy` module, tenant-scoped, roles `PharmacyManager`, `HospitalPharmacist`, `StoreKeeper` (plus `TenantAdmin`). Quantities are sent with a unit (the base unit or a pack unit of the item) and returned in base units.

- Stock core: stores (a ward store maps one ward), drug catalog read, items and units and per-store settings, suppliers, purchase orders (create, approve, cancel), goods receipts (batch and expiry per line; short shelf life needs a reason), supplier returns, transfers (dispatch, receive, cancel; between branches only main stores and pharmacies), adjustments and stock counts (approval by someone other than the creator, `TenantAdmin` above a value threshold), balances and stock cards, and stock valuation, expiry, purchases and count variance reports.
- Ward stock and controlled drugs: ward requisitions (offline capable), patient issues and returns, empty-container returns with confirmation and dispute (broken or wasted needs a witness), outstanding empties per ward, controlled drugs balance checks, discrepancy resolution and destruction (witnessed), the append-only controlled register (JSON and PDF, audited), offline change feeds (`sync/items`, `sync/ward-balances`, `sync/ward-empties`) and consumption, batch trace, movers, ABC, reorder and empties reports.
- Inpatient changes: medication order and consumable requests will accept an optional `stockItemId`, and administration responses will show `chargedBy` (`Inpatient` or `Pharmacy`).
- New notification types: `STOCK_SHORTFALL`, `CONTROLLED_DISCREPANCY`, `STOCK_BELOW_REORDER`, `BATCH_NEAR_EXPIRY`, `REQUISITION_DISPATCHED`.
