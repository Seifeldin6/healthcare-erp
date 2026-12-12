# Healthcare ERP - Frontend and Mobile API Integration Guide

This guide details the integration contract for the React Web Application (Pharmacist and Hospital SaaS Portal) and the Flutter Mobile Application (Unified Patient Application).

---

## 1. Connection and Authentication Specifications

### 1.1 Base URLs

| Environment | Base URL | SignalR Hub URL |
|---|---|---|
| Development (Local) | `http://localhost:5000` or `https://localhost:5001` | `ws://localhost:5000/hubs/consultation` |
| Swagger UI (Development) | `http://localhost:5000/swagger` (Root `/` redirects to `/swagger`) | N/A |
| OpenAPI JSON Specification | `http://localhost:5000/swagger/v1/swagger.json` | N/A |
| Staging / Production | Defined per deployment environment | Defined per deployment environment |
| Health check (all environments, anonymous) | `GET /health` returns `200 Healthy` when the database is reachable, `503 Unhealthy` otherwise | N/A |

> [!NOTE]
> Browser clients outside Development must be served from an origin listed in `Cors:AllowedOrigins`; Development accepts any origin.

> [!NOTE]
> Frontend (React) and Mobile (Flutter) teams can import `http://localhost:5000/swagger/v1/swagger.json` into client code generators (such as `openapi-generator`, `orval`, or `swagger_dart_codegen`) to automatically scaffold strongly-typed DTOs, API clients, and enums.

### 1.2 Development Seeded Accounts

The development database seeds the following verified accounts upon initial startup:

| Role | Email | Password | Identifier Details |
|---|---|---|---|
| SuperAdmin | `superadmin@erp.local` (dev fallback or `SUPERADMIN_EMAIL`) | `Password123!` (or `SUPERADMIN_PASSWORD`) | UserId: `99999999-9999-9999-9999-999999999999`<br/>Role: `SuperAdmin` |
| Consultant | `consultant@erp.local` | `Password123!` | UserId: `12121212-1212-1212-1212-121212121212`<br/>Role: `Consultant`<br/>Name: `Dr. Laila Farouk`<br/>ProfileId: `55555555-5555-5555-5555-555555555555`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Specialization: `HerbalAndComplementaryMedicine`<br/>SubscriptionStatus: `Active`<br/>Fee: `150.00 EGP`<br/>Status: `Approved`, `Available` |
| Pharmacist | `pharmacist@erp.local` | `Password123!` | UserId: `22222222-2222-2222-2222-222222222222`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Role: `Pharmacist` (no consultant profile) |
| Patient | `patient@erp.local` | `Password123!` | UserId: `33333333-3333-3333-3333-333333333333`<br/>PatientId: `44444444-4444-4444-4444-444444444444`<br/>NationalId: `29001011234567`<br/>Gender: `Male`, BloodType: `APositive` |
| Hospital Admin | `admin@erp.local` | `Password123!` | UserId: `66666666-6666-6666-6666-666666666666`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Role: `TenantAdmin` |
| Reception | `reception@erp.local` | `Password123!` | UserId: `77777777-7777-7777-7777-777777777777`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Role: `Reception` |
| Hospital Doctor | `doctor@erp.local` | `Password123!` | UserId: `88888888-8888-8888-8888-888888888888`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Role: `Doctor` |

A Development server also publishes the seeded placeholder legal texts (section 3.9), so the seeded patient, consultant, pharmacist and TenantAdmin must accept their pending versions (`pendingLegalDocuments` on login, then `POST /api/v1/legal/acceptances`) before new activity. Set `Legal:PublishPlaceholdersInDevelopment=false` to keep them as drafts.

### 1.3 HTTP Authorization Header Format

All endpoints except registration and login require an authorization header containing the Bearer JWT:

```http
Authorization: Bearer <token>
```

For SignalR WebSockets, the token is supplied via the query string:
`ws://localhost:5000/hubs/consultation?access_token=<token>`

Access tokens live 15 minutes (`Jwt:AccessTokenMinutes`); `accessTokenExpiresAtUtc` in the login, refresh and registration responses tells the client when to refresh. Each token carries the user's security stamp, and every request (and every hub invocation on an open connection) re-checks the account: a deactivated or deleted user, a role, tenant or password change, or a deactivated tenant ends the token at once with `401 SESSION_REVOKED` (or `401 TENANT_DEACTIVATED`). An expired or suspended subscription does not end sessions; it only blocks new activity (`403 SUBSCRIPTION_INACTIVE`). A plain expired or invalid token returns `401 SESSION_EXPIRED`.

### 1.4 API Versioning Policy

- The canonical routes are versioned in the URL: `/api/v1/...`. Every route in this guide is shown in its unversioned form (`/api/core/auth/login`); the same route is available as `/api/v1/core/auth/login` and behaves identically. New clients should use `/api/v1`.
- The unversioned `/api/...` routes are **permanent aliases of v1**, not deprecated. Existing clients keep working and nothing needs to be rewritten. The server strips the `/api/v1` prefix before routing, so policies, tenant isolation, audit, idempotency keys (a key used on one form replays on the other), the sync change feeds and `POST /api/sync/batch` operation paths (either form, `/api/v1/...` or `/api/...`) all behave the same under both.
- Every `/api` response carries the header `Api-Version: v1`. An unknown version prefix (`/api/v2/...` today) answers `404 API_VERSION_UNSUPPORTED`.
- What stays in v1 (non-breaking): new endpoints, new optional request fields, new response fields, new enum values in responses, new error codes on existing endpoints. Clients must ignore unknown response fields and tolerate unknown enum values and unknown `code` values (treat them as the status class).
- What needs a new version (breaking): removing or renaming a field, route or enum value, changing a field's type or meaning, making an optional request field required, changing a status code or error code that clients branch on.
- Policy for the first breaking change (v2 does not exist yet, so nothing here is enforced by code today): it ships as `/api/v2/...` routes mapped next to v1; v1 keeps working for at least 12 months after v2 is announced and will answer with `Deprecation` and `Sunset` headers once a sunset date is set. Only the changed endpoints are duplicated; unchanged routes are served under both prefixes.
- SignalR hubs are not under `/api`: `/hubs/consultation` and `/hubs/notifications` ([SignalR_Contract.md](SignalR_Contract.md)). `GET /health` is unversioned.
- The OpenAPI document (`/swagger/v1/swagger.json`, Development) lists every route under its canonical `/api/v1/...` path.

### 1.5 Contract Documents and Tools

| Need | Where |
|---|---|
| Machine-readable contract | OpenAPI JSON `/swagger/v1/swagger.json` (Development; export it for code generation). Every operation has a summary, its authorization (policy and roles) in the description, the `Idempotency-Key` header on changes, request and response schemas with examples, and an error response per status listing every code the endpoint can return. |
| Every error code with HTTP status and meaning | [API_Error_Catalog.md](API_Error_Catalog.md) |
| Every hub, method, event, payload and authorization rule | [SignalR_Contract.md](SignalR_Contract.md) |
| Runnable walkthrough of every main flow | `docs/api-collection/Healthcare-ERP.postman_collection.json` (Postman, Newman, Bruno and Insomnia import it) |
| Offline sync, idempotency, batch | section 3.8 |
| Receipts, queue tickets, visit reports, prescriptions as JSON and PDF | section 3.7, "Printable documents" |
| Desk and tablet client types | section 8 |

The collection is a Postman v2.1 file. Set `baseUrl` (default `http://localhost:5201`), start the API in Development (it needs the seeded SuperAdmin, the seeded consultant, the mock payment gateway and mock video), and run the folders in order. It provisions its own tenant, staff and patient with unique names on every run, so it can be re-run on the same database. Request names start with the actor in brackets (for example `[reception]`); the collection pre-request script sends that actor's token, adds an `Idempotency-Key` to every change, and computes the slot dates. It covers: register and login, refresh without cookies, hold and online booking with the mock payment, walk-in, check-in, visit completion and prescription, receipts and tickets (JSON and PDF), cancellation and refunds in all three approval modes (admin only, reception allowed, reception with an approval code), consultation request, accept with a changed fee, fee approval, checkout, a chat attachment end to end (signed upload link, direct upload, confirm, message, ready file with signed links after the media worker, download, save to documents), delivery and read receipts, chat history paging, video start and end, prescription, consultation cancellation and refund, notifications, change feeds and the batch upload with its replay. The step marked "(after media worker)" needs the media worker running against the same database and storage (in Development: `dotnet run --project backend/src/Erp.MediaWorker` with the same `FileStorage:RootPath`); re-send it until `file.status` is `Ready`. A backend test replays the whole collection against the API on every build (it runs one media worker pass before that step), and checks that every request targets an existing route, so it cannot drift from the code.

---

## 2. Complete Enum String Values Reference

All enums are serialized as strings in JSON payloads. Integer values are also accepted by the backend during deserialization.

| Enum Type | Allowed String Values | Description |
|---|---|---|
| `Gender` | `"Male"`, `"Female"` | Biological sex of patient |
| `BloodType` | `"APositive"`, `"ANegative"`, `"BPositive"`, `"BNegative"`, `"ABPositive"`, `"ABNegative"`, `"OPositive"`, `"ONegative"`, `"Unknown"` | ABO and Rh blood group |
| `ConsultationSpecialization` | `"GeneralMedicine"`, `"Nutrition"`, `"Orthopedics"`, `"Cardiology"`, `"Pulmonology"`, `"Dermatology"`, `"Pediatrics"`, `"InternalMedicine"`, `"Neurology"`, `"Psychiatry"`, `"Gynecology"`, `"Ophthalmology"`, `"ENT"`, `"Urology"`, `"ClinicalPharmacy"`, `"HerbalAndComplementaryMedicine"`, `"HerbalMedicine"`, `"GeneralPractice"` | Consultant clinical domain |
| `SubscriptionStatus` | `"Pending"`, `"Active"`, `"Suspended"`, `"Expired"` | For tenants the summary status computed from the module rows (and the legacy request field of `POST /api/admin/tenants` and the deprecated subscription adapters); for consultants only the deprecated adapter value mapped onto `ConsultantAccountStatus` |
| `ConsultantAccountStatus` | `"Active"`, `"Suspended"` | Consultant account status (task 12; replaces the consultant subscription) |
| `LedgerEntryType` | `"Earning"`, `"Commission"`, `"RefundReversal"`, `"CommissionReversal"`, `"Payout"`, `"PayoutReturned"`, `"Adjustment"` | Consultant ledger entry type (signed amounts) |
| `LedgerEntryState` | `"Pending"`, `"Available"` | A ledger entry waits for its payout hold (`Pending`) or counts in the payable balance (`Available`) |
| `PayoutStatus` | `"Pending"`, `"Processing"`, `"Paid"`, `"Failed"`, `"RequiresManualReview"` | Consultant payout state |
| `PayoutMethod` | `"BankAccount"`, `"MobileWallet"` | Consultant payout account method |
| `PayoutResolution` | `"Paid"`, `"Failed"` | Outcome given when resolving a payout in manual review |
| `DeviceStatus` | `"Active"`, `"Revoked"` | Registered device state |
| `DeviceKind` | `"Workstation"`, `"QueueDisplay"` | Registered device kind (task 15b): a workstation key is sent at staff sign-in; a queue display key only reads its branch's queue feed |
| `GuardianRelationship` | `"Parent"`, `"LegalGuardian"` | Family link of a dependent to a guardian (task 15b) |
| `BranchSource` | `"RegisteredDevice"`, `"UserSelected"`, `"None"` | How a session got its branch |
| `SessionEndReason` | `"SignOut"`, `"BranchSwitched"`, `"RemoteSignOut"`, `"DeviceRevoked"`, `"UserRevoked"`, `"Expired"` | Why a session ended |
| `PushPlatform` | `"Android"`, `"iOS"`, `"Web"` | Platform of a push token |
| `NotificationChannel` | `"Push"`, `"Sms"`, `"Email"`, `"WhatsApp"` (and `"InApp"`, the inbox, which has no preference) | External notification channel |
| `DeliveryStatus` | `"Queued"`, `"Sending"`, `"Sent"`, `"Failed"`, `"Skipped"` | State of one external delivery |
| `RelativePeriod` | `"Today"`, `"Yesterday"`, `"Last7Days"`, `"Last30Days"`, `"ThisWeek"`, `"LastWeek"`, `"ThisMonth"`, `"LastMonth"`, `"ThisYear"` | Report range resolved at run time in the reporting time zone (weeks start on Monday) |
| `ReportCompareTo` | `"PreviousPeriod"`, `"SamePeriodLastYear"` | Report period comparison |
| `ReportFormat` | `"Csv"`, `"Xlsx"`, `"Pdf"` | Report export and schedule format |
| `ReportExportStatus` | `"Queued"`, `"Running"`, `"Ready"`, `"Failed"`, `"Expired"` | Report export state |
| `ReportFrequency` | `"Daily"`, `"Weekly"`, `"Monthly"` | Report schedule frequency |
| Report scope, privacy class, alignment, value kind, filter type (strings in the catalog) | `"Tenant"`, `"DoctorSelf"`, `"Platform"`; `"Operational"`, `"Financial"`, `"ClinicalAggregate"`, `"Research"`; `"None"`, `"Day"`, `"Month"`; `"Count"`, `"Money"`, `"Percent"`, `"Minutes"`, `"Hours"`, `"Bytes"`; `"Guid"`, `"Text"`, `"Choice"` | Report catalog metadata |
| Notification category (string) | `"Security"`, `"PaymentIssues"`, `"Payments"`, `"Bookings"`, `"Consultations"`, `"Inpatient"`, `"ClinicalAlerts"`, `"Subscription"`, `"Legal"`, `"Account"`, `"General"` | Preference category; `Security`, `PaymentIssues` and `ClinicalAlerts` are mandatory (`ClinicalAlerts`: in-app and push only) |
| `SubscriptionPlan` | `"Basic"`, `"Pro"`, `"Enterprise"` | Legacy request field mapped to the seeded tenant plan codes |
| `BillingPeriod` | `"Monthly"`, `"Yearly"` | Module price and payment line period |
| `SubscriptionModuleState` | `"Pending"`, `"Active"`, `"PastDue"`, `"Expired"`, `"Suspended"`, `"Removed"` | State of one module of a tenant subscription |
| `ModuleAccess` | `"NotEnabled"`, `"ReadOnly"`, `"Enabled"` | What the tenant may do with a module now (`access` in subscription responses) |
| `SubscriptionPaymentMethod` | `"Cash"`, `"BankTransfer"`, `"Cheque"`, `"Other"` | How the platform owner received a subscription payment |
| `SubscriptionPaymentStatus` | `"Recorded"`, `"Voided"` | Subscription payment state |
| `SubscriberType` | `"Tenant"`, `"Consultant"`, `"Pharmacy"` | Platform owner console subscriber type (route segment and `type` filter; case-insensitive) |
| `TenantType` | `"Hospital"`, `"Clinic"`, `"Pharmacy"` | Tenant organization type |
| `SlotStatus` | `"Available"`, `"Held"`, `"Booked"` | Calendar slot reservation status |
| `VerificationStatus` | `"PendingReview"`, `"Approved"`, `"Rejected"`, `"Suspended"` | Consultant license status |
| `ConsultationStatus` | `"Pending"`, `"PendingApproval"`, `"Rejected"`, `"Expired"`, `"AcceptedAwaitingPayment"`, `"AwaitingFeeApproval"`, `"Confirmed"`, `"ActiveChat"`, `"InVideoCall"`, `"Completed"`, `"Cancelled"` | Consultation state machine lifecycle (`AwaitingFeeApproval`: the consultant accepted with a different fee and the patient has not approved it yet) |
| `RefundApprovalMode` | `"AdminOnly"`, `"ReceptionAllowed"`, `"ReceptionWithApprovalCode"` | Per-tenant rule for who may approve hospital booking refunds |
| `ChatSenderRole` | `"Patient"`, `"Pharmacist"`, `"Consultant"`, `"Doctor"`, `"System"` | Identity role of chat message sender |
| `ChatMessageType` | `"Text"`, `"Image"`, `"File"`, `"SystemNotice"` | Chat message category |
| `PrescriptionItemType` | `"Herb"`, `"Medication"` | Unified prescription item category |
| `VideoProviderType` | `"Jitsi"`, `"Agora"`, `"CustomWebRtc"` | WebRTC infrastructure provider |
| `VideoSessionStatus` | `"Ringing"`, `"Active"`, `"Ended"`, `"Missed"` | Video call state |
| `UserRole` | `"SuperAdmin"`, `"TenantAdmin"`, `"Doctor"`, `"Pharmacist"`, `"Consultant"`, `"Nurse"`, `"Reception"`, `"Patient"` | IAM role |
| `PaymentStatus` | `"Pending"`, `"Paid"`, `"Completed"`, `"Failed"`, `"RefundPending"`, `"Refunded"`, `"RequiresManualReview"` | Financial transaction status |
| `HospitalCenterType` | `"Hospital"`, `"MedicalCenter"`, `"Clinic"` | Medical facility type |
| `HospitalSlotStatus` | `"Available"`, `"Held"`, `"Booked"` | Hospital doctor schedule slot status |
| `BookingType` | `"Online"`, `"WalkIn"` | Hospital booking channel |
| `BookingPriority` | `"Normal"`, `"Urgent"`, `"Emergency"` | Hospital queue priority |
| `BookingStatus` | `"PendingPayment"`, `"Confirmed"`, `"CheckedIn"`, `"Completed"`, `"Cancelled"`, `"NoShow"` | Hospital booking lifecycle status |
| `BookingPaymentMethod` | `"OnlineGateway"`, `"Cash"`, `"Card"`, `"POS"`, `"FreeFollowUp"` | Hospital booking payment method (`FreeFollowUp`: a free follow-up visit, nothing charged; set by the server) |
| `BookingPaymentStatus` | `"Paid"`, `"Pending"`, `"RefundPending"`, `"Refunded"`, `"RefundedAtDesk"` | Hospital booking payment state |
| `BookingHistoryAction` | `"Created"`, `"Rescheduled"`, `"Swapped"`, `"CheckedIn"`, `"Completed"`, `"Cancelled"`, `"NoShow"`, `"PaymentConfirmed"`, `"DeskRefunded"`, `"CareTeamAssigned"`, `"CareTeamUnassigned"`, `"CalledIn"`, `"AttendanceConfirmed"`, `"PatientMerged"`, `"PatientMergeUndone"`, `"WaitlistOffered"` | Immutable hospital booking history action |
| `CashDrawerShiftStatus` | `"Open"`, `"Closed"` | Cash drawer shift state |
| `ScheduleBlockKind` | `"Vacation"`, `"Holiday"` | A doctor's vacation, or a holiday of a branch or the whole tenant |
| `WaitlistStatus` | `"Waiting"`, `"Offered"`, `"Booked"`, `"Expired"`, `"Cancelled"` | Waitlist entry state |
| `LegalDocumentType` | `"TermsOfUse"`, `"PrivacyPolicy"`, `"CookiePolicy"`, `"HealthDataConsent"`, `"HistorySharingConsent"`, `"TelemedicineConsent"`, `"CancellationRefundPolicy"`, `"PharmacyOrderingTerms"`, `"TenantSubscriptionAgreement"`, `"ConsultantAgreement"`, `"PharmacyPartnerAgreement"`, `"AcceptableUsePolicy"` | Legal text type |
| `LegalAudience` | `"Patient"`, `"Tenant"`, `"Staff"`, `"Consultant"`, `"Pharmacy"`, `"Website"` | Who the legal text is for (`Website` texts are public and never accepted) |
| `LegalVersionStatus` | `"Draft"`, `"Published"`, `"Retired"` | Legal version state |
| `AcceptanceChannel` | `"PatientApp"`, `"WebPortal"`, `"StaffDesk"` | Where a legal acceptance was given |
| `ConsentType` | `"HealthDataProcessing"`, `"HistorySharing"`, `"Telemedicine"` | Patient consent type |
| `ConsentMethod` | `"PatientApp"`, `"StaffRecordedSigned"`, `"GuardianApp"` | How a consent was given (`GuardianApp`: a guardian accepted it in the app for a child the guardian added, task 16b) |
| `ServiceType` (billing, task 19) | `"OutpatientExamination"`, `"InpatientAdmissionFee"`, `"InpatientStay"`, `"InpatientProcedure"`, `"InpatientMedication"`, `"Consumable"` | Billable service and charge item type |
| `BillingUnit` | `"PerVisit"`, `"PerDay"`, `"PerProcedure"`, `"PerUnit"`, `"PerDose"` | Unit of a billable service |
| `PriceListKind` / `PriceListStatus` | `"SelfPay"`, `"Payer"` / `"Active"`, `"Archived"` | Price list kind and state |
| `PayerType` | `"Insurance"`, `"Corporate"`, `"Government"` | Payer type |
| `PriceSource` | `"PriceList"`, `"SlotFee"`, `"Override"`, `"Free"`, `"Unpriced"` | Where a charge line's price came from (null for items received in contract version 1) |
| `SettlementStatus` | `"PaidAtPointOfService"`, `"OnAccount"` | Whether a charge line was paid when rendered or is billed on the final invoice |
| `ChargeItemStatus` | `"Active"`, `"Voided"` | Charge line state (a refund or correction voids the line, never a negative line) |
| `EncounterType` | `"Outpatient"`, `"Inpatient"` | Encounter a charge line belongs to (booking id or admission id) |

---

## 3. REST API Reference

### 3.0 Request Validation

Every request body (and the research analytics query) is checked by a FluentValidation validator before the handler runs, after authentication and authorization (an anonymous caller still gets `401`, a wrong role `403`). A failed check returns `400` with the shared `ErrorResponse`: `message` is the first failure, `errors` maps each failing field (camelCase JSON path, for example `password` or `items[0].dosage`) to its messages, and `code` is `VALIDATION_ERROR` unless every failure carries the same specific code (for example `INVALID_AMOUNT`, `INVALID_DATA_FORMAT`, `INVALID_DATE_RANGE`). Shared rules: email must be a valid address (max 320 characters); phone numbers have 7 to 15 digits with an optional leading `+`; passwords are 8 to 128 characters with at least one letter and one digit; names are required and at most 256 characters; audit reasons are at most 1000 characters. Emails are unique ignoring letter case and surrounding spaces, and login accepts the email in any case.

### 3.1 Authentication Module (`/api/core/auth`)

> [!NOTE]
> `register-patient`, `login`, and `refresh` are protected by a fixed-window rate limiter (`10` requests per minute per client IP; behind a reverse proxy the client IP comes from `X-Forwarded-For` only when the proxy is listed in `ForwardedHeaders:KnownProxies`/`KnownNetworks`). Exceeding the limit returns `429 Too Many Requests` with error code `TOO_MANY_REQUESTS`. In addition, 5 failed logins for the same email or phone (registered or not) lock that identifier for 15 minutes (`RateLimiting:LoginMaxFailures`, `RateLimiting:LoginLockoutMinutes`): further attempts, even with the right password, return `429 LOGIN_LOCKED` with a `Retry-After` header. A successful login resets the counter. The lockout is kept in memory per API instance.
> Only `Patient` accounts may self-register publicly via `POST /api/core/auth/register-patient`. All `SuperAdmin`, `TenantAdmin`, `Doctor`, `Reception`, `Nurse`, and `Consultant` accounts are provisioned internally via `/api/admin/*` or `/api/tenant/staff`.

#### `POST /api/core/auth/register-patient`
Registers a new patient profile and returns an access token and a refresh token.

- Request Body:
```json
{
  "email": "sarah.patient@example.com",
  "phoneNumber": "+201012345678",
  "password": "Password123!",
  "fullName": "Sarah Ali",
  "nationalId": "29801011234568",
  "dateOfBirth": "1998-05-20",
  "gender": "Female",
  "bloodType": "OPositive",
  "weightKg": 62.5,
  "heightCm": 168.0,
  "emergencyContactName": "Ali Hassan",
  "emergencyContactPhone": "+201087654321",
  "acceptedDocumentVersionIds": ["5e0f3b52-1c39-4b7a-a3c4-7d1f5e9a2b10", "a4d2c6e8-0b1f-4e3a-9c5d-6f7e8a9b0c1d"],
  "historySharingConsent": true,
  "locale": "ar"
}
```

The last three fields are optional (task 09, additive). `acceptedDocumentVersionIds` are the `current` version ids the sign-up screen showed (from `GET /api/v1/legal/documents?audience=Patient`); accepting a consent text (`HealthDataConsent`, `TelemedicineConsent`, `HistorySharingConsent`) also grants that consent. They are checked before the account is created: an unknown, draft or other-audience version is `404 LEGAL_DOCUMENT_NOT_FOUND`, a version that is neither in force nor upcoming is `409 LEGAL_VERSION_OUTDATED`. `historySharingConsent: true` grants the platform-wide history-sharing consent for the text in force (skipped when none is published). Without these fields the account is created with everything pending.

Identity document (task 15b): send either `nationalId`, or `passportNumber` (5 to 20 letters and digits; spaces and dashes are ignored) with `nationality` (ISO 3166-1 alpha-2, not `EG`) for a foreign patient. Both, neither, or `EG` with a passport answer `400 VALIDATION_ERROR`. The number is stored encrypted and checked through a keyed hash: an existing national id answers `409 NATIONAL_ID_ALREADY_EXISTS`, an existing passport of the same nationality `409 PASSPORT_ALREADY_EXISTS` (the same passport number of another nationality is another passport).

- Response `200 OK`:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "userId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "patientId": "c56a4180-65aa-42ec-a945-5fd21dec0538",
  "role": "Patient",
  "refreshToken": "dGhpcy1pcy1hLXNlY3VyZS1yYW5kb20tcmVmcmVzaC10b2tlbg",
  "accessTokenExpiresAtUtc": "2026-12-11T10:15:00Z",
  "pendingLegalDocuments": { "documentVersionIds": [], "documents": [] }
}
```

`pendingLegalDocuments` (also on login and refresh) lists what the user must still accept before new activity; the shape is described in section 3.9.

- Error `409 Conflict`:
```json
{
  "success": false,
  "statusCode": 409,
  "code": "EMAIL_ALREADY_EXISTS",
  "message": "This email address is already registered."
}
```

---

#### `POST /api/core/auth/register-staff` (`TenantAdmin` / `SuperAdmin`)
Provisions hospital or tenant staff (`TenantAdmin`, `Reception`, `Doctor`, or `Nurse`) under policy `HospitalAdmin`. A `TenantAdmin` always provisions into its own tenant (`403 FORBIDDEN` for another `tenantId`) and cannot create another `TenantAdmin`. A `SuperAdmin` must send the `tenantId` of an existing, non-deleted tenant: missing returns `400 TENANT_REQUIRED`, unknown or deleted returns `404 TENANT_NOT_FOUND`.

- Headers: `Authorization: Bearer <Admin_JWT>`
- Request Body:
```json
{
  "email": "nurse.mona@erp.local",
  "phoneNumber": "+201055559999",
  "password": "Password123!",
  "fullName": "Mona Adel, RN",
  "role": "Nurse",
  "tenantId": "11111111-1111-1111-1111-111111111111"
}
```
- Response `200 OK`:
```json
{
  "userId": "993f5860-26cd-4d80-8777-a8a439366d48",
  "email": "nurse.mona@erp.local",
  "fullName": "Mona Adel, RN",
  "role": "Nurse",
  "tenantId": "11111111-1111-1111-1111-111111111111"
}
```

---

#### `POST /api/core/auth/login`
Authenticates a user via email or phone number.

- Request Body:
```json
{
  "emailOrPhone": "patient@erp.local",
  "password": "Password123!",
  "deviceKey": null,
  "branchId": null
}
```

`deviceKey` and `branchId` are optional (staff clients only; section 3.13). A registered device's key sets the session branch and wins over `branchId`; on an unregistered device tenant staff may send `branchId`. Without either the login still succeeds.

- Response `200 OK`:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "userId": "33333333-3333-3333-3333-333333333333",
  "role": "Patient",
  "tenantId": null,
  "patientId": "44444444-4444-4444-4444-444444444444",
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refreshToken": "dGhpcy1pcy1hLXNlY3VyZS1yYW5kb20tcmVmcmVzaC10b2tlbg",
  "accessTokenExpiresAtUtc": "2026-12-11T10:15:00Z",
  "branchId": null,
  "branchName": null,
  "branchSelectionRequired": false,
  "sessionId": "9a4f2c1e-7b3d-4e58-a1c6-0d2b8f5e3a77",
  "pendingLegalDocuments": {
    "documentVersionIds": ["5e0f3b52-1c39-4b7a-a3c4-7d1f5e9a2b10"],
    "documents": [
      {
        "documentId": "0c9a7d3e-2b1f-4c5d-8e6f-7a8b9c0d1e2f",
        "documentType": "TermsOfUse",
        "audience": "Patient",
        "documentVersionId": "5e0f3b52-1c39-4b7a-a3c4-7d1f5e9a2b10",
        "versionNumber": 2,
        "titleAr": "شروط الاستخدام",
        "titleEn": "Terms of Use",
        "effectiveAtUtc": "2026-12-01T00:00:00Z",
        "kind": "Acceptance",
        "consentType": null,
        "requiredFor": "NewActivity"
      }
    ]
  }
}
```

- Errors: `401 INVALID_CREDENTIALS`, `403 ACCOUNT_DEACTIVATED` (user deactivated), `403 TENANT_DEACTIVATED` (the user's tenant is deactivated), `401 DEVICE_KEY_INVALID`, `403 DEVICE_REVOKED`, `403 DEVICE_TENANT_MISMATCH`, `404 BRANCH_NOT_FOUND`, `429 LOGIN_LOCKED`, `429 TOO_MANY_REQUESTS`. An expired or suspended subscription does not block login. The device key is checked after the password, and a wrong device key does not count as a failed login.

> [!NOTE]
> `token` and `accessToken` contain the same JWT string for backward compatibility. New mobile and web clients should read `accessToken` and `refreshToken`. Each login starts a new refresh token family and a new session (`sessionId`, the `sid` claim). `branchSelectionRequired` is `true` for tenant staff of a tenant that has an active branch when no branch was chosen: call `POST /api/core/auth/select-branch` (section 3.13).

---

#### `POST /api/core/auth/refresh`
Validates and rotates an active refresh token, revoking the old token and returning a fresh `accessToken` + `refreshToken` pair. Refresh tokens live 30 days and are single use:

- Rotation is an atomic conditional claim: of several concurrent refreshes with the same token exactly one succeeds; the others get `401 INVALID_REFRESH_TOKEN`.
- Presenting a token that was already rotated (more than `Auth:RefreshReuseGraceSeconds`, default 5 seconds, after its rotation) is treated as theft: every token of that login's family is revoked, the event is audited (`RefreshTokenReuseDetected`), and the response is `401 INVALID_REFRESH_TOKEN`. Within the grace window a duplicate request is refused without revoking the family. Clients must always store and use the newest `refreshToken`.
- `403 ACCOUNT_DEACTIVATED` / `403 TENANT_DEACTIVATED` as for login. Deactivating a user or a tenant also revokes their refresh tokens.

- Request Body:
```json
{
  "refreshToken": "dGhpcy1pcy1hLXNlY3VyZS1yYW5kb20tcmVmcmVzaC10b2tlbg"
}
```

- Response `200 OK`:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refreshToken": "bmV3LXJvdGF0ZWQtcmVmcmVzaC10b2tlbi12YWx1ZQ",
  "userId": "33333333-3333-3333-3333-333333333333",
  "role": "Patient",
  "tenantId": null,
  "patientId": "44444444-4444-4444-4444-444444444444",
  "accessTokenExpiresAtUtc": "2026-12-11T10:15:00Z",
  "branchId": null,
  "branchName": null,
  "branchSelectionRequired": false,
  "sessionId": "9a4f2c1e-7b3d-4e58-a1c6-0d2b8f5e3a77",
  "pendingLegalDocuments": { "documentVersionIds": [], "documents": [] }
}
```

Refresh keeps the session of the token's family (same `sessionId`, branch and device). A session that only expired from idleness resumes with a new session on the same branch and device; a session ended by logout, remote sign-out, a revoked device or a deactivated user is refused with `401 INVALID_REFRESH_TOKEN`.

- Error `401 Unauthorized` (missing, expired, or already revoked/reused token):
```json
{
  "success": false,
  "statusCode": 401,
  "code": "INVALID_REFRESH_TOKEN",
  "message": "Refresh token is invalid or has expired.",
  "errors": null,
  "traceId": "0HN1234567890"
}
```

---

#### `POST /api/core/auth/logout`
Revokes the active refresh token (or all active refresh tokens for the authenticated user if `refreshToken` is omitted) and ends the matching session (all the user's open sessions when `refreshToken` is omitted), so the access token stops working on the next request. `pushToken` removes this device's push token (section 3.14).

- Headers: `Authorization: Bearer <accessToken>`
- Request Body (optional):
```json
{
  "refreshToken": "bmV3LXJvdGF0ZWQtcmVmcmVzaC10b2tlbi12YWx1ZQ",
  "pushToken": null
}
```

- Response `200 OK`:
```json
{
  "success": true,
  "message": "Logged out successfully."
}
```

---

### 3.2 SuperAdmin & TenantAdmin Management (`/api/admin/*` & `/api/tenant/*`)

All `SuperAdmin` and `TenantAdmin` mutations write an immutable entry to `core.audit_logs` containing `userId` (ActorUserId), `entityId` (TargetEntityId), `actionType`, `reason`, `oldValuesJson`/`newValuesJson`, and `occurredAtUtc`.

#### Multi-SuperAdmin Management (`/api/admin/superadmins`, Policy: `SuperAdmin`)
- `POST /api/admin/superadmins` — Creates another `SuperAdmin` account (`email`, `phoneNumber`, `password`, `fullName`, optional `reason`). Returns `201 Created`.
- `GET /api/admin/superadmins?pageNumber=1&pageSize=20` — Returns a paginated list of `SuperAdmin` accounts.
- `PATCH /api/admin/superadmins/{userId}/status` — Activates or deactivates a `SuperAdmin` (`isActive`, optional `reason`). Rejects self-deactivation (`409 CANNOT_DEACTIVATE_SELF`) and deactivating the last active `SuperAdmin` (`409 LAST_SUPERADMIN_PROTECTED`).

#### Tenants (`/api/admin/tenants`, Policy: `SuperAdmin`); billing in section 3.10
- `POST /api/admin/tenants` — Atomically creates a `Tenant`, its subscription and its initial `TenantAdmin` user inside a transaction, then publishes `TenantProvisionedIntegrationEvent` after commit for `Hospital` / `Clinic` tenants. Compatibility fields: `subscriptionPlan` picks the seeded plan of that code, `enabledModulesJson` (optional JSON array of `HospitalBookings` / `Consultations`; default `HospitalBookings`) the module rows, and `subscriptionStatus` with `subscriptionExpiresAtUtc` their state and end date (`Active` without a date stays open-ended, as before, and is flagged `isLegacyOpenEnded`). `404 PLAN_NOT_FOUND` when no plan of that code or default plan exists.
  ```json
  {
    "name": "Al-Nile Specialist Hospital",
    "tenantType": "Hospital",
    "subscriptionPlan": "Pro",
    "adminEmail": "admin@alnile.local",
    "adminPhoneNumber": "+201022223333",
    "adminPassword": "Password123!",
    "adminFullName": "Dr. Hany Adel",
    "subscriptionStatus": "Active",
    "subscriptionExpiresAtUtc": "2027-12-31T23:59:59Z",
    "reason": "Annual contract signed"
  }
  ```
- `GET /api/admin/tenants?pageNumber=1&pageSize=20&subscriptionStatus=Active&tenantType=Hospital` — Paginated list of tenants with optional `subscriptionStatus` and `tenantType` filters. `subscriptionPlan` (plan code), `subscriptionStatus` (`Suspended`; else `Active` when a module is usable; else `Expired` when one was ever active; else `Pending`) and `subscriptionExpiresAtUtc` (earliest end of an active module) are computed from the subscription.
- `POST /api/admin/tenants/{tenantId}/provision` — Body `{ "reason": "Center was never created" }` (`reason` required). Re-sends tenant provisioning for a hospital or clinic tenant whose center is missing; safe to call repeatedly (a center is created only when the tenant has none). Response `200 { "tenantId", "eventId" }`. `404 TENANT_NOT_FOUND`, `409 TENANT_NOT_PROVISIONABLE` for pharmacy tenants. Audited (`ReprovisionTenant`).
- `PATCH /api/admin/tenants/{tenantId}/status` — Body `{ "isActive": false, "reason": "Contract terminated" }` (`reason` required, `400 VALIDATION_ERROR`; unknown tenant `404 TENANT_NOT_FOUND`). Deactivating a tenant ends every session of its users on their next request (`401 TENANT_DEACTIVATED`), blocks their login and refresh (`403 TENANT_DEACTIVATED`) and revokes their refresh tokens; reactivating restores login. Audited (`UpdateTenantStatus`). This is different from a subscription change, which never ends sessions.
- `PATCH /api/admin/tenants/{tenantId}/subscription` — Deprecated adapter (use section 3.10). Body `subscriptionStatus`, optional `subscriptionPlan`, optional `subscriptionExpiresAtUtc`, required `reason`. A plan becomes a plan change; `Active` resumes and sets the date as a manual end for every module (no date: open-ended); `Pending` makes the modules pending (read-only); `Suspended` suspends; `Expired` ends the paid period and the grace period at once. Audited `UpdateTenantSubscription`; the tenant's admins get `SUBSCRIPTION_UPDATED`. Returns the tenant with the computed subscription fields. `404 TENANT_NOT_FOUND`, `PLAN_NOT_FOUND`.

#### Global User Provisioning (`/api/admin/users`, Policy: `SuperAdmin`)
- `POST /api/admin/users` — Provisions a staff account (`TenantAdmin`, `Doctor`, `Reception`, or `Nurse`) assigned to a specific `tenantId`.
- `PATCH /api/admin/users/{userId}/status` — Activates or deactivates any user account (enforcing `CANNOT_DEACTIVATE_SELF` and `LAST_SUPERADMIN_PROTECTED` when targeting a `SuperAdmin`).

#### Consultant Provisioning & Account Status (`/api/admin/consultants`, Policy: `SuperAdmin`)
Consultants pay no subscription. Commission, payouts and the rest of the consultant money routes are in section 3.12.
- `POST /api/admin/consultants` — Provisions a `Consultant` user in `Core` via `IUserProvisioningService` and creates their `ConsultantProfile` (with automatic user compensation on failure). `commissionPercent` (0 to 100, two decimals) is **required** (`400 VALIDATION_ERROR` without it; there is no default commission) and becomes the first commission rate, audited. `accountStatus` (`Active` default, or `Suspended`) is optional; the deprecated `subscriptionStatus` is still accepted and mapped (`Active`, `Pending` -> `Active`; `Suspended`, `Expired` -> `Suspended`) and `subscriptionExpiresAtUtc` is ignored.
  ```json
  {
    "email": "dr.cardio@erp.local",
    "phoneNumber": "+201044445555",
    "password": "Password123!",
    "fullName": "Dr. Kareem Nabil",
    "syndicateLicenseNumber": "DOC-CARDIO-2026-01",
    "specialization": "Cardiology",
    "consultationFee": 350.00,
    "commissionPercent": 15,
    "bio": "Consultant Cardiologist",
    "autoApprove": true,
    "reason": "Verified cardiology onboarding"
  }
  ```
- Profile responses (`ConsultantResponse`) carry `accountStatus`, `statusReason` and `statusChangedAtUtc`. `subscriptionStatus` (deprecated) mirrors `accountStatus`, and `subscriptionExpiresAtUtc` is always `null`.
- `GET /api/admin/consultants?pageNumber=1&pageSize=20&specialization=Cardiology&accountStatus=Active` — Paginated consultant listing filtered by `specialization` and `accountStatus`. The deprecated `subscriptionStatus` filter is mapped the same way (`Pending` matches nothing).
- `PATCH /api/admin/consultants/{consultantId}/status` — `{ "status": "Suspended", "reason": "Complaint under review" }`. `reason` is required. Returns the profile. Audited `UpdateConsultantStatus`; the consultant receives `CONSULTANT_STATUS_UPDATED`. A suspended consultant answers `403 CONSULTANT_SUSPENDED` on its own routes (acceptance, slot publishing and availability); a patient's new request answers the generic `400 CONSULTANT_UNAVAILABLE` and the consultant's slot calendar looks empty to patients (task 15b); paid work continues and payouts of earned money continue. `404 CONSULTANT_NOT_FOUND`.
- `PATCH /api/admin/consultants/{consultantId}/subscription` — **Deprecated** adapter onto the status route: `subscriptionStatus` `Active`/`Pending` -> `Active`, `Suspended`/`Expired` -> `Suspended`; the expiry is ignored; `reason` required.
- `POST /api/admin/consultants/{consultantId}/verify` — Approves or rejects consultant license verification (`{ "approve": true, "reason": "License checked against syndicate registry" }`). `reason` is required (`400 VALIDATION_ERROR`). Approving also sets `isAvailableForRequests = true`; rejecting sets it to `false`. Writes a `VerifyConsultant` `AuditLog` row. Returns `200` with the consultant profile, `403 FORBIDDEN` for any non-`SuperAdmin`, `404 CONSULTANT_NOT_FOUND`. The former `POST /api/consultations/consultants/{id}/verify` route is removed.

#### TenantAdmin Staff & Hospital Settings (`/api/tenant/staff` & `/api/tenant/settings`, Policy: `TenantAdmin`)
- `POST /api/tenant/staff` — Creates hospital staff (`Doctor`, `Reception`, or `Nurse` only) bound strictly to the caller's `TenantId`. Attempting to assign `SuperAdmin`, `TenantAdmin`, `Consultant`, or `Patient` returns `403 FORBIDDEN`.
- `GET /api/tenant/staff?pageNumber=1&pageSize=20&role=Doctor&isActive=true` — Paginated staff list scoped strictly to the caller's `TenantId`.
- `PATCH /api/tenant/staff/{userId}/status` — Activates or deactivates staff (`Doctor`, `Reception`, `Nurse`) within the caller's `TenantId`. Cross-tenant targets return `403 FORBIDDEN`.
- `PATCH /api/tenant/settings` — Updates the hospital's `allowReceptionRescheduleOrSwap` setting (`{ "allowReceptionRescheduleOrSwap": true, "hospitalCenterId": null, "reason": "Enable front desk rescheduling" }`) with strict tenant IDOR protection.

#### SuperAdmin Platform Overview & Read-Only Payments (`/api/admin/dashboard`, `/api/admin/payments`, Policy: `SuperAdmin`)
- `GET /api/admin/dashboard` — Returns platform overview metrics (`tenants` grouped by `SubscriptionStatus` + `expiringWithin30Days`, `consultants` grouped by `SubscriptionStatus` + `expiringWithin30Days`, and `activeUsers` grouped by `UserRole`).
- `GET /api/admin/payments?status=RefundPending|RequiresManualReview&pageNumber=1&pageSize=20` — Strictly **Read-Only** paginated list of platform payments for oversight and audit (defaults to `RefundPending` and `RequiresManualReview` when `status` is omitted). Refund execution is delegated to `TenantAdmin` (hospital bookings) and `Consultant` (consultations). For the platform owner `patientName` and `refundReason` are always `null`.

> [!IMPORTANT]
> **SuperAdmin never receives patient personal or clinical data.** Every response reachable by `SuperAdmin` omits patient names, emails, phones, national IDs, free-text notes and reasons, and clinical fields: booking lists and details (`patientName`, `cancellationReason`, `referralNotes`, history `notes` are `null`), visit reports (`patientName` and `diagnosis` `null`), consultations (`patientName`, chief complaint, reasons, prescriptions and video room details `null`), payments (`patientName`, `refundReason` `null`), and `PATCH /api/admin/users/{id}/status` on a patient account (`email`, `phoneNumber`, `fullName` `null`). Only aggregates and non-personal identifiers (ids) remain.

#### Cross-Module Event Delivery (`/api/admin/outbox`, Policy: `SuperAdmin`)
Side effects in other modules (payment records, refund states, notifications, clinical summaries, tenant centers) are delivered through a transactional outbox. They normally complete before the response is sent; if a downstream step fails, the request still succeeds and the step is retried in the background with exponential backoff, so clients should re-read state rather than assume a failure.
- `GET /api/admin/outbox?status=DeadLettered&take=50` — Per-module counts of `Pending`, `Processing` and `DeadLettered` messages, plus the latest messages with the given status (`moduleName`, `id`, `eventType`, `status`, `attempts`, `occurredAtUtc`, `nextAttemptAtUtc`, `processedAtUtc`, `deadLetteredAtUtc`, `lastError`). Payloads are never returned. `take` is capped at 200.
- `POST /api/admin/outbox/{module}/{messageId}/requeue` — Body `{ "reason": "Downstream fixed" }` (`reason` required). Moves a dead-lettered message back to `Pending` with a fresh attempt count and delivers it immediately; `404 OUTBOX_MESSAGE_NOT_FOUND` otherwise. Audited (`RequeueOutboxMessage`).

#### Operational Refund Approval (`/api/tenant/payments` & `/api/consultations/payments`)
- **Refund approval mode (`TenantAdmin`):**
  - `GET /api/tenant/refund-settings` — Returns `{ "refundApprovalMode": "AdminOnly", "authorizedCodeIssuers": [{ "userId", "fullName", "role", "canIssueRefundApprovalCodes" }] }` for the caller's tenant.
  - `PUT /api/tenant/refund-settings` — Body `{ "mode": "AdminOnly" | "ReceptionAllowed" | "ReceptionWithApprovalCode", "reason": "..." }`. Default `AdminOnly`. Audited (`UpdateRefundApprovalMode`).
  - `PUT /api/tenant/staff/{userId}/refund-code-permission` — Body `{ "canIssueRefundApprovalCodes": true, "reason": "Clinic owner" }`. Grants or revokes the right to issue approval codes to a `Doctor` or `Nurse` of the caller's tenant (`400 ROLE_NOT_ELIGIBLE` for any other role, including `Reception`; `404 USER_NOT_FOUND` for another tenant's user). Revoking also revokes that user's unused codes. Audited (`UpdateRefundCodePermission`).
- **Approval codes (`TenantAdmin`, or an authorized `Doctor`/`Nurse`; policy `RefundCodeIssuer`):**
  - `POST /api/tenant/payments/{paymentId}/approval-codes` — Issues a 6-digit code for one hospital payment of the caller's tenant in `RefundPending` or `RequiresManualReview`. Response `201`: `{ "codeId", "paymentId", "code": "482913", "expiresAtUtc" }`. The code is returned once to the issuer; only its PBKDF2 hash is stored. It is valid for 5 minutes, single use, bound to that payment, and locked after 5 wrong attempts. Issuing a new code for the same payment revokes the previous one. Errors: `403 FORBIDDEN` (caller not authorized), `409 APPROVAL_CODE_NOT_ENABLED` (tenant mode is not `ReceptionWithApprovalCode`), `404 PAYMENT_NOT_FOUND` (another tenant's or a consultation payment), `409 INVALID_PAYMENT_STATE`. Audited (`IssueRefundApprovalCode`, the code itself is never logged).
- **Hospital Payments (`TenantAdmin` / `Reception`, policy `TenantRefundApprove`):**
  - `GET /api/tenant/payments?status=RefundPending|RequiresManualReview&pageNumber=1&pageSize=20` — Lists hospital booking payments scoped strictly to the caller's `TenantId`.
  - `POST /api/tenant/payments/{paymentId}/approve-refund` — Body `{ "reason": "...", "approvalCode": "482913" }` (`approvalCode` only for `Reception` in `ReceptionWithApprovalCode`). `Reception` gets `403 REFUND_APPROVAL_NOT_PERMITTED` in `AdminOnly`; in `ReceptionWithApprovalCode` a missing code returns `400 APPROVAL_CODE_REQUIRED`, a wrong, expired, used, revoked or other-payment code (or one whose issuer has since lost authorization) returns `403 INVALID_APPROVAL_CODE`, and a code locked by too many wrong attempts returns `403 APPROVAL_CODE_LOCKED`. Every use and every failed attempt is audited (`UseRefundApprovalCode`, `FailedRefundApprovalCode`). The code is consumed before the gateway call, so a failed gateway refund needs a new code. `SuperAdmin` gets `403 FORBIDDEN`. The approval then atomically claims the payment into `PaymentStatus.Refunding` (`ExecuteUpdateAsync` from `RefundPending` or `RequiresManualReview`), calls `IPaymentGateway.RefundAsync(...)` with the payment id as idempotency key, reverts to the prior status if the gateway fails (`409 REFUND_GATEWAY_FAILED` with a generic message; raw gateway text is never returned), or transitions to `Refunded` with `refundReferenceId`, `refundedAtUtc`, `refundApprovedByUserId`, `AuditLog`, and `PaymentRefundedIntegrationEvent`. Enforces tenant IDOR (`403 FORBIDDEN` if `payment.TenantId != currentUser.TenantId`). Concurrent or duplicate calls return `409 Conflict` (`PAYMENT_ALREADY_REFUNDED` or `INVALID_PAYMENT_STATE`).
  - `POST /api/tenant/payments/{paymentId}/gateway-transaction` (task 26, `TenantAdmin` only) — Body `{ "gatewayTransactionId": "...", "reason": "..." }`. Records the transaction id reconciled with the tenant's gateway account on a hospital booking payment in `RequiresManualReview` that has none (for example one recorded by the stale-charge sweep). Audited `PaymentTransactionReconciled`. Another tenant's payment or a consultation payment returns `404 PAYMENT_NOT_FOUND`; `Reception` gets `403`; a payment that already has an id returns `409 PAYMENT_TRANSACTION_ID_ALREADY_SET`; a payment not in review returns `409 INVALID_PAYMENT_STATE`; an id already recorded on another payment returns `409 DUPLICATE_RESOURCE`.
- **Refund prerequisites (task 26):** every `approve-refund` route refuses a payment without a gateway transaction id with `409 PAYMENT_TRANSACTION_ID_MISSING` before any gateway call. Charge and refund routes answer `503 PAYMENTS_UNAVAILABLE` when no payment gateway is registered (today only the Development mock exists; a paid `POST /bookings/online` answers the same, a free follow-up still works).
- **Platform payment reconciliation (`SuperAdmin`):** `POST /api/admin/payments/{paymentId}/gateway-transaction` — same body, rules and audit as the tenant route, for consultation payments only (they settle in the platform's gateway account); a hospital booking payment returns `404 PAYMENT_NOT_FOUND`. This is the only write on `/api/admin/payments`; it records a reference and moves no money.
- **Consultation Payments (`Consultant`, Policy: `ClinicalStaff`):**
  - `GET /api/consultations/payments?status=RefundPending|RequiresManualReview&pageNumber=1&pageSize=20` — Lists consultation payments owned by the logged-in `Consultant` (`ProviderUserId == currentUser.UserId`).
  - `POST /api/consultations/payments/{paymentId}/approve-refund` — Atomically claims into `Refunding` and refunds via `IPaymentGateway.RefundAsync(...)` with strict ownership enforcement (`403 FORBIDDEN` if `payment.ProviderUserId != currentUser.UserId`). Besides `RefundPending`/`RequiresManualReview`, the consultant may also refund a `Paid` payment of a **cancelled** consultation (a patient cancellation after the consultant started is not refunded automatically); a `Paid` payment of a consultation that is not cancelled returns `409 INVALID_PAYMENT_STATE`.

#### Unified Notifications (`/api/core/notifications` & SignalR `/hubs/notifications`)
- **SignalR Hub `/hubs/notifications`:** Authenticated clients automatically join `user:{userId}` and receive real-time `ReceiveNotification` events persisted in `core.notifications` (wrapping SignalR and push dispatch safely after database persistence). Both hubs close a connection when its access token expires (reconnect with a refreshed token), and close it immediately when the user or the user's tenant is deactivated (within `Auth:HubRevalidationSeconds`, default 30 seconds, when the change was made on another API instance).
- **Notification types** include `BOOKING_CONFIRMED`, `BOOKING_CANCELLED`, `BOOKING_RESCHEDULED`, `BOOKINGS_SWAPPED`, `BOOKING_NO_SHOW`, `REFUND_PENDING` (online refund, or a desk refund waiting for `TenantAdmin` approval), `REFUND_APPROVED`, `REFUND_STUCK`, `PAYMENT_REQUIRES_MANUAL_REVIEW`, `CONSULTATION_REQUESTED` (to the consultant), `CONSULTATION_ACCEPTED`, `CONSULTATION_FEE_CHANGED` (patient must approve the fee), `CONSULTATION_REJECTED`, `CONSULTATION_CONFIRMED`, `CONSULTATION_CANCELLED`, `CONSULTATION_EXPIRED`, `SUBSCRIPTION_UPDATED` (tenant admins), and for consultants `CONSULTANT_STATUS_UPDATED`, `PAYOUT_PAID`, `PAYOUT_FAILED` and `PAYOUT_ACCOUNT_CHANGED` (section 3.12), and `REPORT_READY` for the recipient of a scheduled report (section 3.15).
- `GET /api/core/notifications?unreadOnly=false&pageNumber=1&pageSize=20` — Paginated inbox for the authenticated user.
- `GET /api/core/notifications/unread-count` — Returns `{ "unreadCount": 3 }`.
- `PATCH /api/core/notifications/{id}/read` — Marks a single notification read (`readAtUtc`).
- `PATCH /api/core/notifications/read-all` — Marks all unread notifications read for the current user.
- `DELETE /api/core/notifications/{id}` — Soft-deletes a notification owned by the current user (`404 NOTIFICATION_NOT_FOUND` for missing or cross-user targets).

#### Cancellations & Hospital Slot Holds
- `POST /api/consultations/{id}/cancel` (`Patient` owner, or the assigned `Consultant`/`Pharmacist`/`Doctor`; `SuperAdmin` gets `403 FORBIDDEN`):
  - Body: `{ "cancellationReason": "..." }` (required).
  - Patient cancellation is refund-eligible (`RefundPending`) only while the consultant has not started (no chat message from the consultant and no video session) and, for a scheduled consultation, at least 24 hours before `scheduledStartUtc`. Otherwise the payment stays `Paid` with a `NoRefundCancellation` audit entry, and only the consultant can still issue a refund. A consultant cancellation is always refund-eligible.
  - Closes the chat room, releases a future `AvailabilitySlot` back to `Available`, writes `AuditLog`, and publishes `ConsultationCancelledIntegrationEvent` after commit.
- `POST /api/hospital-bookings/schedules/slots/{slotId}/hold` (`PatientOnly`):
  - Places a `PractitionerScheduleSlot` in `Held` state for `HospitalBookings:SlotHoldMinutes` (default `15` minutes) and creates a `PendingPayment` booking. A patient may have at most one slot per doctor per day (local day) and 3 slots in total at a time; otherwise `409 HOLD_LIMIT_REACHED`. Since task 26 the same check (under the per-patient lock) runs for the hold, for `POST /bookings/online` (an own hold on the booked slot does not count against itself) and for waitlist offers, and it counts every upcoming booking that is `PendingPayment` (an unexpired hold or a charge in progress), `Confirmed` or `CheckedIn`; expired holds and past bookings do not count.
  - The hold writes a `Created` history row. On expiry, `ExpiredHospitalSlotCleanupService` releases the slot, cancels the pending booking and writes a `BookingHistory` row with actor `System` (`performedByUserId` = empty GUID) in one transaction, then notifies the patient (`BOOKING_CANCELLED`). The consultation cleanup (`ExpiredSlotCleanupService`) expires the consultation (`PendingApproval`, `AwaitingFeeApproval` or `AcceptedAwaitingPayment`), closes any chat room and notifies the patient and consultant (`CONSULTATION_EXPIRED`). It also expires every request (`Pending`, `PendingApproval`, `AwaitingFeeApproval`, `AcceptedAwaitingPayment`) whose `expiresAtUtc` has passed, with or without a calendar slot.
- `POST /api/hospital-bookings/bookings/{id}/cancel` (policy `HospitalBookingCancel`: `Patient` owner of online booking, or same-tenant `Reception`/`TenantAdmin`; another tenant's booking returns `404 BOOKING_NOT_FOUND`; `SuperAdmin` and other roles get `403 FORBIDDEN`):
  - Body: `{ "cancellationReason": "..." }` (required; `reason` also accepted).
  - Applies 24-hour cutoff for patient cancellations; when eligible sets `BookingPaymentStatus` to `RefundPending` (online), or for a desk-paid booking `RefundedAtDesk` when cancelled by `TenantAdmin` or by `Reception` in the `ReceptionAllowed` refund mode, otherwise `RefundPending` until the `TenantAdmin` records the desk refund (tenant admins are notified with `REFUND_PENDING`). Releases a future `PractitionerScheduleSlot`, appends `BookingHistory`, writes `AuditLog`, and publishes `HospitalBookingCancelledIntegrationEvent` after commit (triggering unified `Core` notifications).
- `POST /api/hospital-bookings/bookings/{id}/desk-refund` (policy `HospitalFrontDeskWrite`): records the cash refund of a cancelled desk-paid booking whose `paymentStatus` is `RefundPending`. `TenantAdmin` always; `Reception` only in the `ReceptionAllowed` mode (`403 REFUND_APPROVAL_NOT_PERMITTED` otherwise). Another tenant's booking returns `404 BOOKING_NOT_FOUND`; any other state returns `409 INVALID_STATUS_TRANSITION`. Sets `RefundedAtDesk`, adds a `DeskRefunded` history row, and is audited (`ApproveDeskRefund`). Find pending desk refunds with `GET /api/hospital-bookings/bookings?paymentStatus=RefundPending`.

> [!IMPORTANT]
> **Subscription Guard (`403 SUBSCRIPTION_INACTIVE`, `403 MODULE_NOT_ENABLED`)**: a tenant's modules are gated by its subscription (section 3.10): a module never subscribed answers `403 MODULE_NOT_ENABLED`; a read-only module (pending, expired after the grace period, suspended or removed) blocks new activity (bookings, holds, slots, centers, departments, accepting consultation requests) with `403 SUBSCRIPTION_INACTIVE`. Consultants have no subscription: a suspended consultant account cannot publish slots, become available, or accept requests (`403 CONSULTANT_SUSPENDED` on its own routes) and takes no new patient requests (the patient gets `400 CONSULTANT_UNAVAILABLE`). Login, reads, history, dashboards and finishing already-paid or confirmed work remain permitted.

---

### 3.3 Patient & Clinical Summary Module (`/api/core/patients`)

#### `GET /api/core/patients/me/clinical-summary`
Retrieves the logged-in patient profile and clinical summary (Allergies, Chronic Conditions, Medications).

- Headers: `Authorization: Bearer <Patient_JWT>`
- Response `200 OK`:
```json
{
  "patient": {
    "id": "44444444-4444-4444-4444-444444444444",
    "userId": "33333333-3333-3333-3333-333333333333",
    "fullName": "Ahmed Mahmoud",
    "email": "patient@erp.local",
    "nationalId": "29001011234567",
    "dateOfBirth": "1990-01-01",
    "gender": "Male",
    "bloodType": "APositive",
    "weightKg": 75.5,
    "heightCm": 178.0,
    "emergencyContactName": "Mona Mahmoud",
    "emergencyContactPhone": "+201000000003",
    "nationality": null,
    "passportNumber": null
  },
  "clinicalSummary": {
    "id": "771b9e22-8356-4221-872e-c15bc5eb2412",
    "patientId": "44444444-4444-4444-4444-444444444444",
    "allergiesJson": "[\"Penicillin\", \"Sulfa Drugs\"]",
    "chronicConditionsJson": "[\"Mild Hypertension\"]",
    "activeMedicationsJson": "[\"Amlodipine 5mg daily\"]",
    "activeHerbalPrescriptionsJson": "[]",
    "majorSurgeriesJson": "[\"Appendectomy (2018)\"]",
    "lastUpdatedAtUtc": "2026-10-20T10:00:00Z"
  }
}
```

Only this, the patient's own view, shows `nationalId` and `passportNumber` in full (decrypted; task 15b). A foreign patient has `nationality` and `passportNumber` and a null `nationalId`. The treating clinician's view (`GET /api/core/patients/{patientId}/clinical-summary`) shows them masked (`**********4567`, `****4567`).

#### `GET /api/core/patients/me/dependents` (`PatientOnly`, task 15b)
The guardian's dependents (family members linked at a front desk, section 3.16, and children the guardian added in the app): `[{ patientId, fullName, dateOfBirth, gender, relationship, linkedAtUtc, verifiedByDesk, createdByGuardian, lastWeightKg, lastWeightRecordedAtUtc }]`. Use `patientId` as `dependentPatientId` when booking, requesting a consultation or reading for that dependent. `lastWeightKg` (task 26b, additive; `null` when unknown) is the last recorded weight, to offer for confirmation on a consultation request; `lastWeightRecordedAtUtc` is set when a guardian recorded it on an earlier request.

#### `POST /api/core/patients/me/dependents` (`PatientOnly`, task 16b)
The signed-in guardian adds a NEW child and can book for the child at once (`dependentPatientId`). Body: `{ fullName, dateOfBirth, gender, relationship: "Parent" | "LegalGuardian", healthDataConsentVersionId, historySharingConsentVersionId?, nationalId?, passportNumber?, nationality?, id?, linkId?, locale?, clientInfo? }`. `healthDataConsentVersionId` is the current `HealthDataConsent` text (`GET /legal/documents?audience=Patient`) the guardian accepts for the child; it is recorded as given by the guardian. `id` and `linkId` are optional client ids (`409 DUPLICATE_RESOURCE` when taken); send an `Idempotency-Key` for retries. `201 { patientId, fullName, dateOfBirth, gender, relationship, linkedAtUtc, verifiedByDesk: false, createdByGuardian: true }`.
- `409 GUARDIANSHIP_NOT_ELIGIBLE`: the caller is under 18, or the child is 18 or older (an adult dependent is linked at a front desk).
- `400 NATIONAL_ID_INVALID`: the optional national id does not match the date of birth. A foreign child sends `passportNumber` with `nationality` instead.
- `409 DEPENDENT_REQUIRES_DESK_VISIT`: the child may already be registered (the same national id or passport, the same name and birth date among the caller's dependents, or a record without an app account with the same name and birth date). Ask the guardian to visit a front desk with the birth certificate; the other record is never named.
- `404 LEGAL_DOCUMENT_NOT_FOUND`, `409 LEGAL_VERSION_OUTDATED`: reload the consent text.
- Staff and `SuperAdmin` get `403`. The child has no history and cannot sign in. Linking an existing patient record stays desk-only.

---

#### `PUT /api/core/patients/me/clinical-summary`
Updates the patient clinical summary. Guard check enforces valid JSON arrays on all fields.

- Headers: `Authorization: Bearer <Patient_JWT>`
- Request Body:
```json
{
  "allergiesJson": "[\"Penicillin\", \"Peanuts\"]",
  "chronicConditionsJson": "[\"Mild Hypertension\"]",
  "activeMedicationsJson": "[\"Amlodipine 5mg daily\"]",
  "majorSurgeriesJson": "[\"Appendectomy (2018)\"]",
  "activeHerbalPrescriptionsJson": null,
  "expectedRowVersion": 48213
}
```

- `expectedRowVersion` (optional, task 26c): the `rowVersion` of the summary as the app last read it. The edit replaces whole lists, so send it: when a visit or prescription added an entry since that read, the answer is `409 CONCURRENCY_CONFLICT` instead of a silent overwrite; reload and merge. Without it the edit still waits for any running visit or prescription update and then replaces the lists.
- Response `200 OK`:
```json
{
  "id": "771b9e22-8356-4221-872e-c15bc5eb2412",
  "patientId": "44444444-4444-4444-4444-444444444444",
  "allergiesJson": "[\"Penicillin\", \"Peanuts\"]",
  "chronicConditionsJson": "[\"Mild Hypertension\"]",
  "activeMedicationsJson": "[\"Amlodipine 5mg daily\"]",
  "activeHerbalPrescriptionsJson": "[]",
  "majorSurgeriesJson": "[\"Appendectomy (2018)\"]",
  "lastUpdatedAtUtc": "2026-10-20T10:05:00Z",
  "rowVersion": 48214
}
```
Every summary response (this one, `GET .../me/clinical-summary` and the clinician's read) carries `rowVersion` (additive, task 26c).

---

#### `GET /api/core/patients/{patientId}/clinical-summary` (`Doctor` / `Nurse` / `Consultant` / `Pharmacist`)
Returns the patient profile and the consultant brief (allergies, chronic conditions, current medications and herbal prescriptions, major surgeries). Access requires a relationship, checked before any lookup:
- `Doctor`: the doctor of a hospital booking for the patient in the doctor's tenant (status `Confirmed`, `CheckedIn` or `Completed`; from confirmation until 30 days after the visit).
- `Nurse`: assigned (and not removed) to the care team of such a booking (`POST /bookings/{id}/care-team`), inside the same window.
- `Consultant` / `Pharmacist` (and a `Doctor` with a consultant profile): a consultation with the patient with `clinicalSummaryConsentGranted = true`, from the request until 30 days after the consultation was completed, cancelled, rejected or expired.

Otherwise `403 FORBIDDEN`; `SuperAdmin`, `TenantAdmin`, `Reception` and `Patient` get `403 FORBIDDEN` from the policy. Every successful read logs `AuditActionType.AccessClinicalSummary` with the patient id, endpoint, actor role, view (`Full` or `ConsultantBrief`), `HistorySharing` and `CrossTenant`.

What each view contains:
- Treating `Doctor` / `Nurse`: allergies, chronic conditions, major surgeries and the medication entries the patient typed are always returned. Medication entries copied from a hospital visit carry `SourceTenantId`; entries of the caller's own tenant are returned, entries of another tenant (or without a source, written before task 09) and consultation entries only while the patient's platform-wide history-sharing consent is active. `clinicalSummary.otherProviderRecordsHidden = true` means entries were left out.
- Consultant brief: medication and herbal entries copied from visits or consultations keep only `Medications` / `Herbs` and `IssuedAtUtc` (no hospital, doctor, diagnosis or prescription number); `otherProviderRecordsHidden` is `null`.

The treating `Doctor` and `Nurse` receive the full `patient` profile, with `nationalId` and `passportNumber` masked (task 15b). Consultant access (`Consultant`, `Pharmacist`, or a `Doctor` reading through consultation consent) receives the consultant brief: in `patient` only `id`, `userId`, `fullName`, `gender` and `ageYears` are filled; `email`, `nationalId`, `dateOfBirth`, `bloodType`, `weightKg`, `heightCm` and the emergency contact are `null`. `ageYears` is always present.

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Response `200 OK`: Matches `PatientClinicalSummaryDetailResponse`.

#### Patient documents (`/api/core/patients/me/documents`, `PatientOnly`)
The patient's own documents (uploaded by the patient, or saved from a consultation chat). Only the owner reads them; no staff or admin route exists yet. Files follow the chat attachment flow (section 3.6, chat attachments) with the same types and limits, a 500 MB document-space quota (`Media:PatientDocumentsQuotaBytes`) and the patient's own storage partition.
- `POST /uploads` with `{ "fileName", "contentType", "sizeBytes", "title": null, "durationSeconds": null, "documentId": null }` returns `201 { documentId, upload }` (`upload` is the same signed-link ticket as for attachments).
- `POST /{documentId}/confirm` after the upload; errors as for attachments, plus `404 DOCUMENT_NOT_FOUND`.
- `GET /?pageNumber=1&pageSize=20` lists the documents newest first (`id`, `title`, `source` `Upload` or `ConsultationChat`, `sourceConsultationId`, `file`, `createdAtUtc`); expired uploads are hidden.
- `GET /{documentId}` returns the document with signed `links` once its file is `Ready`.
- `DELETE /{documentId}` hides the document: `204 No Content`; afterwards list, get and attach-from-document no longer find it (`404 DOCUMENT_NOT_FOUND`, also for another patient's document or a second call), and it stops counting against the document-space quota. The stored file is kept for `Media:HiddenDocumentRetentionDays` and then purged by a background job; the period is set after legal review, and while it is unset nothing is purged. Chat files in the medical record are never hidden or purged this way (a saved copy is a separate file). Staff and SuperAdmin get `403 FORBIDDEN`. Audited `HidePatientDocument`.

---

### 3.3 Payments Module (`/api/core/payments`)

#### `POST /api/core/payments/checkout` (`Patient`; `/api/core/payments/mock-pay` is mapped only in Development)
Pays an accepted consultation (after the patient approved any fee change). The payable amount is loaded server-side from the consultation (`agreedFeeAmount`); the client `amount` must match it exactly. Every check runs before the payment gateway is called, so a rejected request never charges the patient:

| Check (in order) | Result |
|---|---|
| `amount <= 0` | `400 INVALID_AMOUNT` |
| Consultation does not exist | `404 CONSULTATION_NOT_FOUND` |
| Consultation belongs to another patient | `403 FORBIDDEN` |
| A non-failed payment already exists for the consultation (including a concurrent checkout, enforced by a unique index) | `409 PAYMENT_ALREADY_EXISTS` |
| Status is `AwaitingFeeApproval` | `409 FEE_APPROVAL_REQUIRED` |
| Status is not `AcceptedAwaitingPayment` | `409 INVALID_STATUS_TRANSITION` |
| The request window (`expiresAtUtc`) has passed | `409 CONSULTATION_EXPIRED` |
| Calendar slot is no longer held for the consultation | `409 SLOT_UNAVAILABLE` |
| `amount` differs from the agreed fee | `400 AMOUNT_MISMATCH` |
| `currency` sent and different from `Payments:Currency` | `400 CURRENCY_MISMATCH` |
| The consultant has no commission rate in effect (there is no default rate; the platform owner sets one, section 3.12) | `409 COMMISSION_RATE_NOT_SET` |

Then a `Pending` payment row claims the consultation, the gateway is charged once with idempotency key `consultation-payment-{paymentId}` (the payment row id, so a retry after a decline is a new attempt with a new key; the partial unique index still allows one live charge per consultation), and the payment moves to `Paid` together with the consultant's pending `Earning` and `Commission` ledger entries (the rate read at checkout is frozen on them). If the gateway declines (or the payment intent cannot be created), the payment becomes `Failed` (a retry is allowed) and the response is `409 PAYMENT_GATEWAY_FAILED`. If the gateway errors or times out while capturing, the outcome is unknown: the payment moves to `RequiresManualReview` with the gateway transaction id (audited) and the response is `409 PAYMENT_REQUIRES_MANUAL_REVIEW`; a client disconnect never interrupts the charge or its bookkeeping. A payment left `Pending` by a crashed request moves to `RequiresManualReview` after `Payments:PendingChargeTimeoutMinutes` (default 15). If the consultation cannot be confirmed after the charge, the payment is never deleted: it moves to `RequiresManualReview` (audited) and the response is `409 PAYMENT_REQUIRES_MANUAL_REVIEW`, so the consultant can refund it. The stored currency is always `Payments:Currency`; `GatewayProvider` is taken from the gateway implementation.

- Headers: `Authorization: Bearer <Patient_JWT>`
- Request Body (`currency` optional):
```json
{
  "consultationId": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
  "amount": 150.00
}
```

- Response `200 OK`:
```json
{
  "paymentId": "50e4ca24-a714-4114-8f0a-7b3b4d4715f3",
  "status": "Paid",
  "gatewayTransactionId": "mock_txn_50e4ca24a71441148f0a7b3b4d4715f3"
}
```

---

### 3.4 Herbs Catalog Module (`/api/consultations/herbs`)

#### `GET /api/consultations/herbs` and `GET /api/consultations/herbs/{id}` (any authenticated user)
Returns a paginated list of medicinal herbs (filter with `isApprovedForPrescription`), or one herb (`404 HERB_NOT_FOUND`).

- Query Parameters: `pageNumber=1`, `pageSize=20`, `search=ginger`, `isApprovedForPrescription=true`
- Response `200 OK`:
```json
{
  "items": [
    {
      "id": "18f50442-9ee6-4e5a-8b1b-ef4aa6e1d752",
      "scientificName": "Zingiber officinale",
      "arabicCommonName": "زنجبيل",
      "englishCommonName": "Ginger",
      "activeIngredients": "[\"6-Gingerol\", \"6-Shogaol\"]",
      "contraindicationsJson": "[\"Gallstones\", \"Concurrent anticoagulant medication use\"]",
      "standardPreparationForms": "Infusion, Decoction, Capsule, Powder",
      "isApprovedForPrescription": true
    }
  ],
  "pageNumber": 1,
  "pageSize": 20,
  "totalCount": 1,
  "totalPages": 1,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

#### `POST /api/consultations/herbs` (`SuperAdmin`)
Adds an entry to the platform-wide herbs catalog. Body: `{ "scientificName", "arabicCommonName", "englishCommonName", "activeIngredients", "contraindicationsJson", "standardPreparationForms", "isApprovedForPrescription": true }`. Clinicians get `403 FORBIDDEN`. Audited (`CreateHerb`). Response `201 Created` with the herb. A consultation prescription that references a herb with `isApprovedForPrescription = false` returns `400 HERB_NOT_APPROVED`.

---

### 3.5 Consultants & Calendar Module (`/api/consultations/consultants`)

#### `GET /api/consultations/consultants`
Returns a paginated list of verified, active (not suspended) and available consultants for patient booking, newest verification first. Tenant-affiliated consultants are listed only while their tenant's `Consultations` module is enabled. The items use the public shape `PublicConsultantResponse` (task 12, V-19): no user id, tenant id, license number or document, account or subscription fields.

- Query Parameters: `pageNumber=1`, `pageSize=10`, `specialization=Orthopedics`
- Response `200 OK`:
```json
{
  "items": [
    {
      "id": "55555555-5555-5555-5555-555555555555",
      "fullName": "Dr. Laila Farouk",
      "specialization": "HerbalAndComplementaryMedicine",
      "bio": "Licensed clinical pharmacist specializing in herbal pharmacology, natural remedies, and drug-herb interactions.",
      "consultationFee": 150.00,
      "isAvailableForRequests": true,
      "verifiedAtUtc": "2026-10-17T09:00:00Z"
    }
  ],
  "pageNumber": 1,
  "pageSize": 10,
  "totalCount": 1,
  "totalPages": 1,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

---

#### `POST /api/consultations/consultants/me/slots`
Creates a single calendar availability slot or bulk-generates slots over a UTC date range when `slotDurationMinutes` is supplied. Returns `409 SLOT_OVERLAP` if any requested slot overlaps an existing slot.

- Headers: `Authorization: Bearer <Consultant_JWT>` (`Consultant`, `Pharmacist`, or `Doctor`)
- Request Body (Bulk generation example):
```json
{
  "startAtUtc": "2026-12-10T09:00:00Z",
  "endAtUtc": "2026-12-10T11:00:00Z",
  "slotDurationMinutes": 30
}
```
- Response `201 Created`:
```json
[
  {
    "id": "a1b2c3d4-0001-4000-8000-000000000001",
    "consultantProfileId": "55555555-5555-5555-5555-555555555555",
    "startAtUtc": "2026-12-10T09:00:00Z",
    "endAtUtc": "2026-12-10T09:30:00Z",
    "status": "Available",
    "consultationId": null,
    "heldUntilUtc": null
  }
]
```

---

#### `DELETE /api/consultations/consultants/me/slots/{slotId}`
Removes an unbooked/unheld availability slot. Returns `409 INVALID_STATUS_TRANSITION` if the slot is currently `Held` or `Booked`.

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Response `200 OK`: `{ "id": "...", "deleted": true }`

---

#### `GET /api/consultations/consultants/{consultantProfileId}/slots`
Returns future `Available` calendar slots for a consultant within optional `from` and `to` UTC bounds.

- Headers: `Authorization: Bearer <JWT>`
- Query Parameters: `pageNumber=1`, `pageSize=50`, `from=2026-12-10T00:00:00Z`, `to=2026-12-17T00:00:00Z`
- Response `200 OK`: `PagedResult<AvailabilitySlotResponse>`
- Since task 15b the page is empty for everyone except the consultant while the consultant cannot be booked (suspended, unverified or set unavailable), so a suspension looks like a calendar without free slots. An unknown id is `404 CONSULTANT_NOT_FOUND`.

---

#### `PUT /api/consultations/consultants/me/availability`
Toggles consultant online availability for incoming requests.

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Request Body:
```json
{
  "isAvailable": true
}
```

- Response `200 OK`:
```json
{
  "consultantProfileId": "55555555-5555-5555-5555-555555555555",
  "isAvailableForRequests": true,
  "verificationStatus": "Approved"
}
```

---

#### `GET /api/consultations/consultants/me` & `POST`/`PUT /api/consultations/consultants/me/profile` (`ClinicalStaff`)
Retrieves or creates/updates the authenticated consultant's profile (`syndicateLicenseNumber`, `licenseDocumentUrl`, `specialization`, `bio`, `consultationFee`; a negative fee returns `400 INVALID_AMOUNT`). License verification is a `SuperAdmin` action at `POST /api/admin/consultants/{consultantId}/verify` (section 3.2).

---

### 3.6 Consultations Module (`/api/consultations`)

#### `POST /api/consultations`
Patient submits a consultation request to a specific consultant. When `availabilitySlotId` is provided, the slot is atomically marked `Held` and the consultation starts in `PendingApproval` with `scheduledStartUtc` and `scheduledEndUtc` (or returns `409 SLOT_UNAVAILABLE` if already taken). The patient is always taken from the token's `patient_id` claim (`400 INVALID_PATIENT_IDENTITY` without it; a `patientId` in the body is ignored). `durationHours` is optional (default 24) and must be between 1 and 72 (`400 VALIDATION_ERROR`). The consultant's listed fee at request time is stored as `requestedFeeAmount`. The consultant is notified (`CONSULTATION_REQUESTED`). A request that is not accepted, approved and paid before `expiresAtUtc` is expired by the background job (`CONSULTATION_EXPIRED`), and checkout after that time returns `409 CONSULTATION_EXPIRED`. A consultant who cannot take the request (unverified, set unavailable, or suspended by the platform owner) answers `400 CONSULTANT_UNAVAILABLE` with the same message in every case; a patient never receives `CONSULTANT_SUSPENDED` (owner decision, task 15b).

- Headers: `Authorization: Bearer <Patient_JWT>`
- Request Body:
```json
{
  "consultantProfileId": "55555555-5555-5555-5555-555555555555",
  "chiefComplaintAndSymptoms": "Persistent migraines and difficulty sleeping.",
  "clinicalSummaryConsentGranted": true,
  "durationHours": 24,
  "availabilitySlotId": "a1b2c3d4-0001-4000-8000-000000000001"
}
```

- Response `201 Created`:
```json
{
  "id": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
  "patientId": "44444444-4444-4444-4444-444444444444",
  "consultantProfileId": "55555555-5555-5555-5555-555555555555",
  "tenantId": "11111111-1111-1111-1111-111111111111",
  "agreedFeeAmount": 150.00,
  "chiefComplaintAndSymptoms": "Persistent migraines and difficulty sleeping.",
  "clinicalSummaryConsentGranted": true,
  "status": "PendingApproval",
  "rejectionReason": null,
  "requestedAtUtc": "2026-10-20T10:10:00Z",
  "expiresAtUtc": "2026-10-21T10:10:00Z",
  "acceptedAtUtc": null,
  "completedAtUtc": null,
  "patientName": "Ahmed Mahmoud",
  "consultantName": "Dr. Laila Farouk",
  "consultantSpecialization": "HerbalAndComplementaryMedicine",
  "chatRoomId": null,
  "unreadMessageCount": 0,
  "lastMessageAtUtc": null,
  "availabilitySlotId": "a1b2c3d4-0001-4000-8000-000000000001",
  "scheduledStartUtc": "2026-12-10T09:00:00Z",
  "scheduledEndUtc": "2026-12-10T09:30:00Z"
}
```

**For a dependent child (task 26b, additive).** A guardian sends `dependentPatientId` and `dependentWeightKg` (the child's current weight in kg, 0.3 to 250, entered or confirmed from `lastWeightKg` of `GET /core/patients/me/dependents`). The weight is required with `dependentPatientId` and refused without it (`400 VALIDATION_ERROR`). Only a guardian with an open family link (desk-verified or app-created) may send it; anyone else, an unknown id or the caller's own id gets `403 DEPENDENT_NOT_LINKED`. The consultation's `patientId` is the child, and the response adds `isForDependent: true`, `actingGuardianPatientId`, `dependentWeightKg`, `dependentWeightRecordedAtUtc`, `dependentDateOfBirth`, `dependentAgeYears` and `dependentAgeMonths` (also shown to the consultant on the request and the detail, before prescribing; `null` for SuperAdmin; all `null` or `false` on an own consultation). The guardian's own legal acceptance applies and `clinicalSummaryConsentGranted` is the guardian's consent to share the child's brief. Only the acting guardian (the sender) is the patient side: lists it in `GET /consultations`, reads it, approves a fee change, pays it at checkout (others `403 FORBIDDEN`; refunds go back to the guardian), cancels it, chats, uploads attachments and joins the video call with an own token and display name, all only while the link stays open. Other linked guardians receive the notifications only. The weight is also stored on the child's record (shown with the age in the consultant brief, `weightKg` and `weightRecordedAtUtc`), and the prescription is issued on the child.

```json
{
  "consultantProfileId": "55555555-5555-5555-5555-555555555555",
  "chiefComplaintAndSymptoms": "Fever and cough for two days.",
  "clinicalSummaryConsentGranted": true,
  "dependentPatientId": "7c1d2e3f-0000-4000-8000-000000000123",
  "dependentWeightKg": 16.4
}
```

> [!NOTE]
> Calendar Booking Flow: `Create` (`PendingApproval`, slot `Held`) -> Consultant `accept` (`AcceptedAwaitingPayment`, or `AwaitingFeeApproval` then patient `approve-fee`; slot stays `Held`) -> Patient `POST /api/core/payments/checkout` (`Confirmed`, slot `Booked`, `ChatRoom` opened). If the consultant calls `reject` or the hold expires via `ExpiredSlotCleanupService`, the slot immediately returns to `Available`.

---

#### `GET /api/consultations`
Returns a paginated list of consultations for the authenticated patient or consultant, enriched with display metadata (`patientName`, `consultantName`, `consultantSpecialization`, `chatRoomId`, `unreadMessageCount`, `lastMessageAtUtc`, `refundedAtUtc`). `SuperAdmin` sees all consultations but `patientName`, `chiefComplaintAndSymptoms`, `rejectionReason` and `cancellationReason` are always `null` for it.

- Headers: `Authorization: Bearer <JWT>`
- Query Parameters: `pageNumber=1`, `pageSize=20`, `status=Confirmed` (optional)
- Response `200 OK`: `PagedResult<ConsultationResponse>` (`items`, `pageNumber`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`).

---

#### `POST /api/consultations/{id}/accept`
Consultant accepts a pending request and sets the agreed fee (`fee` optional; defaults to `requestedFeeAmount`; must be greater than zero, `400 INVALID_AMOUNT`). The consultant's account must be active (`403 CONSULTANT_SUSPENDED`) and verified (`403 CONSULTANT_NOT_VERIFIED`); a tenant consultant also needs the tenant's `Consultations` module (`403 SUBSCRIPTION_INACTIVE` when read-only).

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Request Body:
```json
{
  "fee": 150.00
}
```

- Response `200 OK`: Returns `ConsultationResponse`. If the fee equals `requestedFeeAmount`, `status` is `"AcceptedAwaitingPayment"`. If it differs, `status` is `"AwaitingFeeApproval"`, the change is audited (`ConsultationFeeOverride`), and checkout returns `409 FEE_APPROVAL_REQUIRED` until the patient approves. The patient is notified with `CONSULTATION_ACCEPTED`, or `CONSULTATION_FEE_CHANGED` when the fee changed.

---

#### `POST /api/consultations/{id}/approve-fee` (`PatientOnly`)
The owning patient explicitly approves the fee the consultant set on accept. Moves `AwaitingFeeApproval` to `AcceptedAwaitingPayment` and sets `feeApprovedAtUtc`; audited (`ApproveConsultationFee`). Another patient gets `403 FORBIDDEN`; any other status returns `409 INVALID_STATUS_TRANSITION`. To refuse the new fee, the patient cancels the consultation (nothing has been paid).

---

#### `POST /api/consultations/{id}/reject` (`ClinicalStaff`)
Consultant rejects a `Pending` or `PendingApproval` consultation with a required `rejectionReason` (body `{ "rejectionReason": "Outside my specialty" }`), setting `status: "Rejected"`, closing any chat room and releasing any held calendar `AvailabilitySlot` back to `Available`. The patient is notified (`CONSULTATION_REJECTED`, without the reason text) and the rejection is audited (`RejectConsultation`).

---

#### `GET /api/consultations/{id}`
Returns complete consultation details including associated `ChatRoom`, `VideoSession`, and issued `Prescription`. For `SuperAdmin` the clinical fields and `patientName` are `null`, `prescription` is omitted, and `videoSession.roomName`, `joinUrl` and `externalRoomName` are `null`. `refundedAtUtc` is set once a refund for the consultation's payment completes.

- Headers: `Authorization: Bearer <JWT>`
- Response `200 OK`:
```json
{
  "consultation": {
    "id": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
    "patientId": "44444444-4444-4444-4444-444444444444",
    "consultantProfileId": "55555555-5555-5555-5555-555555555555",
    "tenantId": "11111111-1111-1111-1111-111111111111",
    "agreedFeeAmount": 150.00,
    "chiefComplaintAndSymptoms": "Persistent migraines and difficulty sleeping.",
    "clinicalSummaryConsentGranted": true,
    "status": "ActiveChat",
    "rejectionReason": null,
    "requestedAtUtc": "2026-10-20T10:10:00Z",
    "expiresAtUtc": "2026-10-21T10:10:00Z",
    "acceptedAtUtc": "2026-10-20T10:12:00Z",
    "completedAtUtc": null,
    "patientName": "Ahmed Mahmoud",
    "consultantName": "Dr. Laila Farouk",
    "consultantSpecialization": "HerbalAndComplementaryMedicine",
    "chatRoomId": "e22a7f05-72ff-4b8c-902e-c7cb0a672322",
    "unreadMessageCount": 0,
    "lastMessageAtUtc": "2026-10-20T10:16:00Z"
  },
  "chatRoomId": "e22a7f05-72ff-4b8c-902e-c7cb0a672322",
  "isChatReadOnly": false,
  "chatRoom": {
    "id": "e22a7f05-72ff-4b8c-902e-c7cb0a672322",
    "isReadOnly": false,
    "openedAtUtc": "2026-10-20T10:15:00Z",
    "closedAtUtc": null
  },
  "prescription": null,
  "videoSession": null,
  "unreadMessageCount": 0
}
```

---

#### `POST /api/consultations/{id}/start-video`
Consultant (`ClinicalStaff`, own consultation only) triggers a video conference from `Confirmed`, `ActiveChat` or `InVideoCall` (`409 INVALID_STATUS_TRANSITION` otherwise). Generates a random, unguessable room name per call (stored on the video session; starting again ends the previous session, closes its room and sends `VideoCallEnded` for it), transitions status to `InVideoCall`, broadcasts `VideoCallStarted` and `IncomingVideoCall` (no room, no token) to the chat room, and returns the consultant's own Jitsi JWT with the moderator flag. Two concurrent starts never leave two active sessions: the loser gets `409 CONCURRENCY_CONFLICT`. Audited (`StartVideoCall`, without the token). Ignores `Idempotency-Key` (the response carries a token).

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Response `200 OK` (`VideoJoinResponse`):
```json
{
  "videoSessionId": "3b29c9fe-a9c5-4089-a548-8df0c3d9a9f2",
  "consultationId": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
  "provider": "Jitsi",
  "serverUrl": "https://video.example.com",
  "roomName": "consultation-4f0c9e2a7d1b4c8e9a3f6b2d1e0c7a95",
  "joinUrl": "https://video.example.com/consultation-4f0c9e2a7d1b4c8e9a3f6b2d1e0c7a95",
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "tokenExpiresAtUtc": "2026-10-20T10:30:00Z",
  "isModerator": true,
  "status": "Active",
  "startedAtUtc": "2026-10-20T10:20:00Z"
}
```

Token claims: `iss`, `aud`, `sub` (self-hosted: `Jitsi:AppId`, `Jitsi:Audience`, `Jitsi:Subject`; JaaS: `chat`, `jitsi`, the JaaS app id), `room` (the room name without any prefix), `iat`, `nbf`, `exp` (`Video:TokenLifetimeMinutes`, default 10), `jti`, and `context.user` (`id`, `name`, `moderator`) plus `context.features` (recording, live streaming, transcription, dial-out all `false`). With JaaS, `serverUrl` is `https://8x8.vc` and `roomName` is `<app id>/<room>`, ready for the Jitsi SDKs. `joinUrl` never contains the token; clients pass `token` to the SDK (`jwt`), or append `?jwt=<token>` only when opening the URL directly.

---

#### `POST /api/consultations/{id}/join-video`
The patient or the consultant of the consultation gets its own Jitsi JWT for the active call. Roles: `Patient`, `Consultant`, `Pharmacist`, `Doctor`; the caller must be this consultation's patient (`patientId` claim) or consultant, otherwise `403 FORBIDDEN` (SuperAdmin included). Issued only while the consultation is `InVideoCall` with an active session; otherwise `409 VIDEO_CALL_NOT_ACTIVE` (before the start, after `end-video`, after cancellation or completion). `isModerator` is `true` for the consultant and `false` for the patient. Call it on `IncomingVideoCall`, and again when a token expired (for example to rejoin after a network drop). Audited (`JoinVideoCall`, without the token). Ignores `Idempotency-Key`; not available in sync batches.

- Headers: `Authorization: Bearer <Patient_JWT or Consultant_JWT>`
- Response `200 OK`: `VideoJoinResponse`, same shape as `start-video`.
- Errors: `401 SESSION_EXPIRED`, `403 FORBIDDEN`, `404 CONSULTATION_NOT_FOUND`, `409 VIDEO_CALL_NOT_ACTIVE`.

---

#### `POST /api/consultations/{id}/end-video`
Consultant terminates the active video session. Allowed only from `InVideoCall` (`409 INVALID_STATUS_TRANSITION` otherwise). Ends the session, transitions status back to `ActiveChat`, then (after commit) closes the room on a self-hosted Jitsi server when `Jitsi:EndMeeting:Url` is configured and broadcasts `VideoCallEnded`. From then on `join-video` returns `409 VIDEO_CALL_NOT_ACTIVE`. A video server that cannot be reached is logged and does not fail the request. Audited (`EndVideoCall`).

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Response `200 OK`:
```json
{
  "consultationId": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
  "videoSessionId": "3b29c9fe-a9c5-4089-a548-8df0c3d9a9f2",
  "status": "ActiveChat",
  "endedAtUtc": "2026-10-20T10:35:00Z",
  "durationSeconds": 900
}
```

---

#### `POST /api/consultations/{id}/prescriptions`
Unified prescription endpoint callable by any assigned consultant (`Pharmacist` or `Doctor`). Supports `Herb`, `Medication`, or mixed items, updates `PatientClinicalSummary` in `Core`, locks the chat room, ends any active video session, broadcasts `PrescriptionIssued`, and is audited (`IssueConsultationPrescription`, with the items). Referenced herbs must exist (`404 HERB_NOT_FOUND`) and be approved for prescription (`400 HERB_NOT_APPROVED`). `pdfDocumentUrl` is optional and must be the `attachmentUrl` (or file id) of a PDF the calling consultant uploaded to this consultation and confirmed (a file still being scanned is accepted, a rejected one is not); anything else returns `400 INVALID_ATTACHMENT`. The stored value is the canonical `/api/v1/consultations/{id}/attachments/{fileId}`.

- Headers: `Authorization: Bearer <Consultant_JWT>` (`Consultant`, `Pharmacist`, or `Doctor`)
- Request Body:
```json
{
  "clinicalDiagnosisSummary": "Lumbar muscle strain with mild sleep disturbance",
  "items": [
    {
      "itemType": "Medication",
      "herbId": null,
      "name": "Ibuprofen 400mg",
      "dosage": "1 tablet",
      "frequency": "Twice daily after meals",
      "duration": "7 days",
      "instructions": "Take with food"
    },
    {
      "itemType": "Herb",
      "herbId": "51703e83-3e19-48c6-bf10-863a34a17721",
      "name": "Matricaria chamomilla",
      "dosage": "2g dried flower infusion",
      "frequency": "Once daily at night",
      "duration": "14 days",
      "instructions": "Steep in 200ml boiling water for 10 minutes"
    }
  ],
  "interactionWarnings": "Monitor GI tolerance with NSAID therapy.",
  "dietaryAndLifestyleInstructions": "Maintain hydration and avoid heavy lifting.",
  "durationDays": 14,
  "pdfDocumentUrl": null
}
```

- Response `200 OK`:
```json
{
  "prescriptionId": "fa94de65-dbd1-4475-b605-89d6b2cbbab7",
  "prescriptionNumber": "RX-20261205-9B2F10A4",
  "consultationId": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
  "patientId": "44444444-4444-4444-4444-444444444444",
  "consultantProfileId": "55555555-5555-5555-5555-555555555555",
  "clinicalDiagnosisSummary": "Lumbar muscle strain with mild sleep disturbance",
  "interactionWarnings": "Monitor GI tolerance with NSAID therapy.",
  "dietaryAndLifestyleInstructions": "Maintain hydration and avoid heavy lifting.",
  "durationDays": 14,
  "pdfDocumentUrl": null,
  "issuedAtUtc": "2026-12-05T10:40:00Z",
  "consultationStatus": "Completed",
  "chatRoomClosed": true,
  "items": [
    {
      "id": "9f111111-1111-4111-8111-111111111111",
      "itemType": "Medication",
      "herbId": null,
      "name": "Ibuprofen 400mg",
      "dosage": "1 tablet",
      "frequency": "Twice daily after meals",
      "duration": "7 days",
      "instructions": "Take with food"
    },
    {
      "id": "9f222222-2222-4222-8222-222222222222",
      "itemType": "Herb",
      "herbId": "51703e83-3e19-48c6-bf10-863a34a17721",
      "name": "Matricaria chamomilla",
      "dosage": "2g dried flower infusion",
      "frequency": "Once daily at night",
      "duration": "14 days",
      "instructions": "Steep in 200ml boiling water for 10 minutes"
    }
  ]
}
```

---

#### Chat attachments: direct upload to storage, then the media worker
The API never carries file bytes. Every attachment route is for the consultation's patient and consultant only (`403 FORBIDDEN` for anyone else, `SuperAdmin` included). Uploads are accepted only while the paid consultation is in progress (`409 CHAT_CLOSED` otherwise); reading stays possible after it ends.

Allowed types and default limits (`Media` settings): `image/jpeg`, `image/png`, `image/webp` up to 10 MB (`image/heic`/`image/heif` are refused with `400 INVALID_FILE_TYPE` while `Media:HeicEnabled` is `false`, the default by owner decision; the apps convert photos to JPEG before upload; an operator who turns it on gets HEIC converted to JPEG); `video/mp4`, `video/quicktime` up to 25 MB and 60 seconds; `application/pdf` up to 15 MB; voice notes `audio/mp4`, `audio/x-m4a`, `audio/aac`, `audio/mpeg`, `audio/ogg`, `audio/webm` up to 5 MB and 120 seconds. The file name's extension must match the type. Quotas: 200 MB per consultation (`409 ATTACHMENT_QUOTA_EXCEEDED`) and 50 GB per tenant, independent consultant or patient (`409 STORAGE_QUOTA_EXCEEDED`); upload requests: 60 per minute per tenant and 20 per user (`429 UPLOAD_RATE_LIMITED` with `Retry-After`). A tenant's quota and upload rates come from its plan (section 3.10); these are the defaults. Files that are rejected, expired or never uploaded do not count.

1. `POST /api/v1/consultations/{id}/attachments/uploads` with `{ "fileName": "knee-xray.jpg", "contentType": "image/jpeg", "sizeBytes": 245120, "durationSeconds": null, "fileId": null }` (`fileId` is an optional client-generated id; a reused id is `409 DUPLICATE_RESOURCE`). Response `201`:
```json
{
  "attachmentUrl": "/api/v1/consultations/8f81ef69-b5c5-497d-a193-4e4cf0424567/attachments/0b0f0d55-6f5d-4f6e-9f0e-2e8f7e3c1a11",
  "upload": {
    "fileId": "0b0f0d55-6f5d-4f6e-9f0e-2e8f7e3c1a11",
    "uploadUrl": "https://files.example.com/healthcare-erp/quarantine/tenants/...?X-Amz-Signature=...",
    "uploadMethod": "PUT",
    "uploadHeaders": { "Content-Type": "image/jpeg" },
    "uploadExpiresAtUtc": "2026-12-11T10:15:00Z",
    "maxSizeBytes": 245120,
    "file": { "id": "0b0f0d55-...", "kind": "Image", "fileName": "knee-xray.jpg", "contentType": "image/jpeg", "sizeBytes": 245120, "status": "PendingUpload" }
  }
}
```
2. Send the bytes with `uploadMethod` to `uploadUrl` with exactly `uploadHeaders` and no `Authorization` header (the link is the authorization; valid `Media:UploadLinkMinutes`, default 15). Upload exactly the declared number of bytes: with S3 storage the declared size is a signed `Content-Length`, so the storage refuses any other length (task 26), and the media worker rejects an object whose length differs from the size measured at confirm. With S3 storage the link points at the storage server; in Development it points at `/api/v1/files/local/{token}` on the API.
3. `POST /api/v1/consultations/{id}/attachments/{fileId}/confirm` (uploader only, within `Media:ConfirmWindowMinutes`, default 60). `409 UPLOAD_NOT_RECEIVED` if storage has no object yet, `409 UPLOAD_EXPIRED` after the window, `400 FILE_TOO_LARGE` (and the file is rejected) when the stored object is larger than declared. On success the file is `Queued` in quarantine; calling it again returns the current state.
4. Send a message with the attachment right away (`POST .../messages` or hub `SendMessage`), or wait. The media worker checks the real signature, scans with ClamAV, re-encodes images without EXIF and GPS data (HEIC to JPEG only when HEIC is switched on), remuxes video and voice notes without metadata and checks their duration, and builds a thumbnail (images, video poster frame, PDF) and a first-page preview (PDF). The room receives `AttachmentStatusChanged`.
5. `GET /api/v1/consultations/{id}/attachments/{fileId}` returns `{ attachmentUrl, file, links }`. `file.status` is `PendingUpload`, `Queued`, `Processing`, `Ready`, `Rejected` (with `file.rejectionCode`, see `API_Error_Catalog.md`) or `Failed`. `links` is present only for `Ready`: `{ url, thumbnailUrl, previewUrl, expiresAtUtc }`, signed for `Media:DownloadLinkMinutes` (default 5); request them again when they expire. PDFs download as attachments; images, video and audio play inline and support HTTP range requests. `GET /api/v1/consultations/{id}/attachments?pageNumber=1&pageSize=20` lists the consultation's uploaded files (newest first) with links for ready ones. A file id of another consultation answers `404 FILE_NOT_FOUND`.

Mobile clients should compress images and videos before step 1 and resume or restart interrupted uploads (a new link can be requested at any time). When storage is unreachable, file operations answer `503 STORAGE_UNAVAILABLE`; text chat and every other endpoint keep working.

#### `POST /api/consultations/{id}/attachments/from-document` (`PatientOnly`)
Attaches one of the caller's own documents (`{ "documentId": "...", "fileId": null }`): a ready server-side copy is created in the consultation (`201 AttachmentResponse`), counted against the consultation quota. `404 DOCUMENT_NOT_FOUND` for a document of another patient; chat must be open.

#### `POST /api/consultations/{id}/attachments/{fileId}/save-to-documents` (`PatientOnly`)
Saves a `Ready` chat file to the caller's documents (`{ "title": "Lab report", "documentId": null }`), also after the consultation ended. Response `201` with the document (`id`, `title`, `source: "ConsultationChat"`, `sourceConsultationId`, `file`). `409 ATTACHMENT_NOT_READY` while the file is being checked.

---

#### `POST /api/consultations/{id}/messages`
Sends a chat message over REST with the same rules as the hub method `SendMessage` (see `SignalR_Contract.md`): `{ "messageContent": "See the report", "attachmentFileId": "...", "messageType": null, "id": "<optional client-generated id>" }`. Response `201 ChatMessageResponse`, also broadcast as `ReceiveMessage`. `409 CHAT_CLOSED`, `400 INVALID_ATTACHMENT`, `409 DUPLICATE_RESOURCE` for a reused id, `400 VALIDATION_ERROR` without content and attachment.

#### `POST /api/consultations/{id}/messages/delivered` and `/read`
Record receipts for the other participant's messages, optionally only up to `upToMessageId`. Response `{ chatRoomId, markedCount, atUtc }`; the room receives `MessagesDelivered` or `MessagesRead`.

#### `GET /api/consultations/{id}/messages/history?limit=50&before={messageId}`
Newest-first history with a cursor: `{ items, hasMore, nextBefore }`. Pass `nextBefore` as `before` for the next older page (`limit` 1 to 100, default 50). New messages never shift the pages a client already loaded.

#### `GET /api/consultations/{id}/messages`
Retrieves the full transcript oldest first (paged; used for export with the consultation summary). Only the consultation's patient and consultant may read it (`403 FORBIDDEN` for anyone else, including `SuperAdmin`). Each message carries `status` (`Sent`, `Delivered`, `Read`), `deliveredAtUtc`, `readAtUtc`, `attachmentFileId` and `attachment` (file state, no links).

- Query Parameters: `pageNumber=1`, `pageSize=50`
- Response `200 OK`:
```json
{
  "items": [
    {
      "id": "1c744f4a-fa05-4f40-b3e1-bc3de107b34b",
      "chatRoomId": "e22a7f05-72ff-4b8c-902e-c7cb0a672322",
      "senderUserId": "33333333-3333-3333-3333-333333333333",
      "senderRole": "Patient",
      "messageType": "Text",
      "messageContent": "Hello doctor, thank you for accepting my request.",
      "attachmentUrl": null,
      "isRead": true,
      "sentAtUtc": "2026-10-20T10:16:00Z"
    }
  ],
  "pageNumber": 1,
  "pageSize": 50,
  "totalCount": 1,
  "totalPages": 1,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

---

### 3.7 Hospital Bookings Module (`/api/hospital-bookings`)

#### `GET /api/hospital-bookings/hospitals`
Returns paginated hospital/medical centers with their departments and `allowReceptionRescheduleOrSwap` setting.

#### `POST /api/hospital-bookings/hospitals` (`TenantAdmin` / `SuperAdmin`)
Creates a new hospital or medical center. Every center belongs to a tenant: a `TenantAdmin` always creates for its own tenant (`403 FORBIDDEN` if another `tenantId` is passed); a `SuperAdmin` must pass `tenantId` (`400 VALIDATION_ERROR` when missing). An unknown tenant returns `404 TENANT_NOT_FOUND`; a tenant without an active subscription returns `403 SUBSCRIPTION_INACTIVE`.

#### `PUT /api/hospital-bookings/hospitals/{id}/settings` (`TenantAdmin`)
Configures reception permissions (`{ "allowReceptionRescheduleOrSwap": true }`) for a center of the caller's tenant (`403 FORBIDDEN` otherwise, and for `SuperAdmin`).

> [!IMPORTANT]
> Tenant isolation: staff (`TenantAdmin`, `Reception`, `Doctor`, `Nurse`) only see and change data of hospital centers owned by their own tenant (all branches of that tenant). A booking, visit, or slot of another tenant addressed by id returns `404` (`BOOKING_NOT_FOUND`, `VISIT_NOT_FOUND`, `SLOT_NOT_FOUND`); creating data under another tenant's center returns `403 FORBIDDEN`. A staff account without a tenant gets `403 FORBIDDEN`. `SuperAdmin` may read bookings, reports, and analytics but every operational write below returns `403 FORBIDDEN` for it.

#### `POST /api/hospital-bookings/hospitals/{id}/departments` (`TenantAdmin`)
Adds a department/clinic room (`{ "name": "Cardiology", "specialty": "Cardiology", "roomNumber": "C-101" }`) to a center of the caller's tenant (`403 FORBIDDEN` otherwise). A tenant whose subscription is not active gets `403 SUBSCRIPTION_INACTIVE` (the same applies to `POST /hospitals`). Audited (`CreateDepartment`).

#### `POST /api/hospital-bookings/schedules/slots` (`TenantAdmin` / `Reception` / `Doctor`)
Creates single or bulk schedule slots (`slotDurationMinutes`). `consultationFee` is optional since task 19: without it every slot takes the examination price of the doctor and department at the branch from the tenant's price list (`409 PRICE_NOT_SET` when none applies; section 3.17), and the slot keeps that fee for good (a later price change never alters it). Rejects overlaps with existing slots or unscheduled walk-ins of the doctor with `409 SLOT_OVERLAP` (checked under a per-doctor lock on every UTC day the range covers, so concurrent requests for the same window create it once). The center must belong to the caller's tenant (`403 FORBIDDEN`). `doctorUserId` must be an active `Doctor` of that tenant (`404 DOCTOR_NOT_FOUND`), and a `Doctor` may only create slots for self (`403 FORBIDDEN`). The slot's `doctorName` is always taken from the doctor's account (the request value is ignored). Audited (`CreateScheduleSlots`).

#### `GET /api/hospital-bookings/schedules/slots`
Returns paginated `Available` future schedule slots filterable by `hospitalCenterId`, `departmentId`, `doctorUserId`, `specialty`, `from`, `to`.

#### `DELETE /api/hospital-bookings/schedules/slots/{slotId}` (`TenantAdmin` / `Reception`)
Soft-deletes an available schedule slot of the caller's tenant (`409 INVALID_STATUS_TRANSITION` if `Held` or `Booked`; `404 SLOT_NOT_FOUND` for another tenant's slot). Audited (`DeleteScheduleSlot`).

#### `POST /api/hospital-bookings/bookings/online` (`Patient`)
Books a slot with immediate online payment (`OnlineGateway`, `Paid`), protecting it from displacement (`409 ONLINE_PAID_SLOT_PROTECTED` against walk-ins). The slot is claimed before the charge: it must be `Available`, or `Held` by the caller with an unexpired hold (`409 SLOT_UNAVAILABLE` otherwise, with no charge). The booking is then charged once (idempotency key `hospital-booking-{bookingId}`) for the slot fee in `Payments:Currency`. A declined charge cancels the pending booking, releases the slot and returns `409 PAYMENT_GATEWAY_FAILED`. A gateway error or timeout during capture is an unknown outcome: the booking is cancelled, the slot released, Core records the payment as `RequiresManualReview` (tenant admins notified), and the response is `409 PAYMENT_REQUIRES_MANUAL_REVIEW`; the same happens when the booking cannot be confirmed after a capture. A client disconnect never interrupts the charge. A booking left `PendingPayment` on a claimed slot by a crashed request is handled the same way by the background job after `Payments:PendingChargeTimeoutMinutes`. While the charge runs (booking `PendingPayment`, slot `Booked`) the booking cannot be cancelled by anyone: `409 PAYMENT_IN_PROGRESS` (task 26); a plain hold (slot still `Held`) stays cancellable. If the booking was nevertheless ended during the charge (the stale-charge sweep), a captured charge is still recorded in Core as `RequiresManualReview` with its transaction id. Without a registered payment gateway the route answers `503 PAYMENTS_UNAVAILABLE` (a free follow-up still works). History rows: `Created` when the pending booking is created (or by the hold), `PaymentConfirmed` on confirmation. Priority is always `Normal` (set by staff only) and any client `priority` or `currency` is ignored. `patientNotes` (optional, max 1000 characters, `400 VALIDATION_ERROR`) lets the patient describe their condition; it is returned only to the patient and the booking's doctor. `dependentPatientId` (optional, task 15b) books for a dependent linked to the caller at a front desk or added by the caller in the app (section 3.16, task 16b): the booking belongs to the dependent, the hold must be the dependent's (hold with `POST /schedules/slots/{slotId}/hold?dependentPatientId=`), the booking limits apply to the dependent, the action is audited `ActForDependent`, and a caller who is not the dependent's guardian gets `403 DEPENDENT_NOT_LINKED`. The guardian then reads, cancels, confirms, prints, gets the check-in code and gives feedback for that booking like the patient.
```json
{
  "scheduleSlotId": "...",
  "patientNotes": "Chest tightness when climbing stairs",
  "referralSourceType": null,
  "referralReferenceId": null,
  "referralNotes": null
}
```

#### `POST /api/hospital-bookings/bookings/walk-in` (`TenantAdmin` / `Reception`)
Registers a manual walk-in patient arrival with immediate payment recording (`"Cash"`, `"Card"`, or `"POS"`). Can target an available `scheduleSlotId` or an open ad-hoc time window (`scheduledStartUtc` / `scheduledEndUtc`). Never displaces confirmed/paid online slots (`409 ONLINE_PAID_SLOT_PROTECTED`). The slot's or requested center must belong to the caller's tenant (`403 FORBIDDEN`). Without a slot, `doctorUserId` must be an active `Doctor` of the hospital's tenant (`404 DOCTOR_NOT_FOUND`), and the window must not overlap any active booking or any schedule slot of that doctor (available, held or booked; book the slot instead), otherwise `409 SLOT_UNAVAILABLE` (checked under a per-doctor, per-day lock, so concurrent walk-ins for one window create exactly one booking); an omitted `doctorName` defaults to the doctor's account name. The booking currency is always `Payments:Currency`. `fee` must not be negative (`400 INVALID_AMOUNT`). Without `fee` a slot walk-in pays the slot fee and an unscheduled walk-in pays the doctor's examination price from the tenant's price list (task 19); with no price at all the unscheduled visit is recorded at 0 and its charge item is `Unpriced` for the desk to resolve. A `fee` different from the slot fee or the list price (or any `fee` on an unscheduled walk-in when no list price exists) is audited as `WalkInFeeOverride` with the listed and charged values, and its charge item has price source `Override`. Optional `id` is a client-generated booking id for offline creation (section 3.8); an id that already exists returns `409 DUPLICATE_RESOURCE`, and `00000000-0000-0000-0000-000000000000` returns `400 VALIDATION_ERROR`.

#### `GET /api/hospital-bookings/bookings` & `GET /api/hospital-bookings/bookings/{id}` (`Patient` / `SuperAdmin` / `TenantAdmin` / `Reception` / `Doctor` / `Nurse`)
Each booking carries `queueNumber` (a ticket unique per center, department and UTC day, issued atomically; it keeps gaps after cancellations) and `queuePosition` (position among the active bookings of that queue, without gaps; `null` for cancelled and no-show bookings). Lists paginated hospital bookings ordered by `scheduledStartUtc`, descending `priority`, and `bookedAtUtc` (`from`, `to`, `hospitalCenterId`, `doctorUserId`, `bookingType`, `status`, `paymentStatus`). `Patient` sees own bookings only (or, with `dependentPatientId`, a dependent's bookings when the caller has an open family link to the dependent: `403 DEPENDENT_NOT_LINKED` otherwise; task 15b); staff see only their tenant's centers; `Doctor` always sees only own bookings (`doctorUserId` is ignored); `SuperAdmin` sees all, without patient names, cancellation reasons, referral notes or history notes. `GET .../bookings/{id}` returns `booking` details alongside its immutable `BookingHistory` audit trail (`403 FORBIDDEN` for another patient's booking, `404 BOOKING_NOT_FOUND` for another tenant's booking). Other roles (`Consultant`, `Pharmacist`) get `403 FORBIDDEN`. Every booking response carries `careTeam` (task 09, additive): the open nurse assignments, each `{ assignmentId, nurseUserId, nurseName, assignedAtUtc }`.

#### `POST /api/hospital-bookings/bookings/{id}/care-team` & `DELETE /api/hospital-bookings/bookings/{id}/care-team/{assignmentId}` (`TenantAdmin` / `Reception` / the booking's `Doctor`)
Policy `HospitalCareTeamWrite`. Assigns a nurse to the booking's care team, which lets the nurse read the patient's history (section 3.7 visits, clinical summary) inside the 30-day window, or removes the nurse.
- Request (`POST`): `{ "nurseUserId": "...", "id": "client-generated-guid (optional)" }`. The nurse must be an active `Nurse` of the booking's tenant (`400 NURSE_NOT_ELIGIBLE`); the booking must be `Confirmed`, `CheckedIn` or `Completed` (`409 INVALID_STATUS_TRANSITION`). Assigning the same nurse again returns the open assignment; an id that already exists is `409 DUPLICATE_RESOURCE`.
- Another tenant's booking is `404 BOOKING_NOT_FOUND`; a `Doctor` who is not the booking's doctor gets `403 FORBIDDEN`; `Nurse`, `Patient` and `SuperAdmin` get `403 FORBIDDEN` from the policy. `DELETE` of an unknown or already removed assignment is `404 CARE_ASSIGNMENT_NOT_FOUND`.
- Response `200 OK`: the booking (`BookingResponse`) with its updated `careTeam`. Both write a `BookingHistory` row (`CareTeamAssigned` / `CareTeamUnassigned`) and an audit entry, and the booking reappears in the bookings change feed with the new `careTeam`.

#### `POST /api/hospital-bookings/bookings/{id}/reschedule` & `POST /api/hospital-bookings/bookings/swap` (`TenantAdmin` / `Reception`)
Reschedules a booking to `newScheduleSlotId` or swaps two bookings atomically inside a transaction, logs `BookingHistory`, and publishes integration events (delivered via unified `/api/core/notifications` and SignalR `/hubs/notifications`). Both are allowed only between slots of the same doctor (`409 DOCTOR_MISMATCH`). A vacated slot is released only if it starts in the future; a past slot is never reopened. Returns `403 RECEPTION_PERMISSION_DENIED` if called by `Reception` when `allowReceptionRescheduleOrSwap` is `false`, and `404 BOOKING_NOT_FOUND` for another tenant's booking. Audited (`RescheduleHospitalBooking`, `SwapHospitalBookings`).

#### `POST /api/hospital-bookings/bookings/{id}/check-in`, `/no-show` (`TenantAdmin` / `Reception`), `/cancel` (`Patient` / `TenantAdmin` / `Reception`)
Another tenant's booking returns `404 BOOKING_NOT_FOUND`.
- `check-in`: only a `Confirmed` booking (an unpaid `PendingPayment` hold returns `409 INVALID_STATUS_TRANSITION`); writes `BookingHistory` and an `AuditLog` entry (`CheckInHospitalBooking`).
- `no-show`: only a `Confirmed` booking, and only 10 minutes or more after `scheduledStartUtc` (`409 NO_SHOW_TOO_EARLY` before that). No refund (the payment stays as it is) and the past slot is not released. Writes `BookingHistory` and an `AuditLog` entry (`MarkNoShow`) and notifies the patient (`BOOKING_NO_SHOW`).
- `cancel`: see "Cancellations & Hospital Slot Holds" above.

#### `GET /api/core/notifications` (`Authenticated`)
Replaced the legacy module-specific `/api/hospital-bookings/notifications/me` endpoint with unified platform inbox endpoints (`/api/core/notifications`, `/unread-count`, `/{id}/read`, `/read-all`, `/{id}`) and real-time SignalR delivery at `/hubs/notifications`.

#### `POST /api/hospital-bookings/bookings/{bookingId}/visit` (`Doctor`)
Completes the clinical visit with `diagnosis` (free text, required), optional `diagnosisCode` (ICD-10, for example `J20.9`; stored upper case, an invalid code returns `400 VALIDATION_ERROR`), `clinicalNotes`, `vitalsJson` (valid JSON or `400 INVALID_DATA_FORMAT`), and structured `prescriptionItems`, updating `PatientClinicalSummary` in `Core`. The booking must be `CheckedIn`, or a `Confirmed` walk-in already paid at the desk; anything else (including an unpaid `PendingPayment` hold or a confirmed online booking that was not checked in) returns `409 INVALID_STATUS_TRANSITION`. Only the treating doctor of the booking may call it (`403 FORBIDDEN` for any other doctor or role, including `TenantAdmin` and `SuperAdmin`; `404 BOOKING_NOT_FOUND` for another tenant's booking). Writes a `CompleteClinicalVisit` audit entry. Optional client-generated ids: `visitId` for the visit and `id` on each prescription item (unique within the request); an id that already exists returns `409 DUPLICATE_RESOURCE`.

#### `POST/PUT/DELETE /api/hospital-bookings/visits/{visitId}/prescription/items` (`Doctor`)
Adds, updates, or soft-deletes prescription items. Treating doctor only (`403 FORBIDDEN` otherwise; `404 VISIT_NOT_FOUND` for another tenant's visit). Every change writes an `AuditLog` entry with old and new item values, and sends the updated item list to `Core`, which replaces the visit's medications in the patient's clinical summary (and therefore in the consultant brief). `POST` accepts an optional client-generated item `id` (`409 DUPLICATE_RESOURCE` if it exists); `PUT` ignores `id`. Every item change also moves the prescription forward in the `visit-prescriptions` change feed.

#### `GET /api/hospital-bookings/visits/{visitId}/print` (`Patient` / `Doctor`)
Returns structured print-ready payload (`hospitalName`, `hospitalAddress`, `departmentName`, `roomNumber`, `doctorName`, `specialty`, `patientName`, `visitDateUtc`, `diagnosis`, `clinicalNotes`, `prescriptionNumber`, `generalInstructions`, `prescriptionItems`). Allowed only for the owning patient and the treating doctor of the visit (audited `PrintClinicalVisit`). Any other doctor gets `404 VISIT_NOT_FOUND`; `Nurse`, `Reception`, `TenantAdmin` and `SuperAdmin` get `403 FORBIDDEN`.

#### Printable documents (JSON for client-side rendering and server-rendered PDF)

Every printable document is available twice with identical access rules: as structured JSON (so a Flutter or web client renders it in its own layout, language and printer format) and as a server-rendered PDF. The JSON shape is `PrintableDocument`: `documentType`, `documentNumber`, `title`, `issuedAtUtc`, organization name, address and phone, `sections` (each with an optional `heading` and `fields` of `label` and `value`), `footerText`, a ready thermal layout: `thermalColumns` and `thermalLines` (`text`, `align` `left`/`center`/`right`, `bold`), where every line is at most `thermalColumns` characters, and (task 15) `letterhead` when the tenant set one (`legalName`, `email`, `taxRegistrationNumber`, `commercialRegistrationNumber`, `logoFileId`, `logoUrl`, `logoUrlExpiresAtUtc`). A receipt's `documentNumber` is the branch's sequential receipt number (`R-00000001`) for payments since task 15, with a `Provisional ref` field when the payment was recorded offline. Pass `?columns=48` for 80 mm paper (the default) or `?columns=32` for 58 mm paper (clamped to 24 to 64). The PDFs are A4, returned as `application/pdf` with a download file name (`Content-Disposition`, readable from web clients because CORS exposes it).

| Document | JSON | PDF | Who |
|---|---|---|---|
| Queue ticket | `GET /api/hospital-bookings/bookings/{id}/queue-ticket` | `.../queue-ticket.pdf` | The booking's patient; `TenantAdmin`, `Reception`, `Doctor`, `Nurse` of the booking's tenant |
| Payment receipt | `GET /api/hospital-bookings/bookings/{id}/receipt` | `.../receipt.pdf` | The booking's patient; `TenantAdmin`, `Reception` of the booking's tenant. `409 RECEIPT_NOT_AVAILABLE` while the booking has no completed payment (an unpaid hold). |
| Visit report | `GET /api/hospital-bookings/visits/{visitId}/print` (typed `VisitPrintResponse`) | `.../print.pdf` | The visit's patient and treating doctor only; audited `PrintClinicalVisit` |
| Prescription | `GET /api/hospital-bookings/visits/{visitId}/prescription/print` | `.../prescription/print.pdf` | The visit's patient and treating doctor only; audited `PrintVisitPrescription`; `404 RESOURCE_NOT_FOUND` when the visit has no prescription |

Tenant isolation: a booking of another tenant answers `404 BOOKING_NOT_FOUND`, another patient's booking `403 FORBIDDEN`; `SuperAdmin` never receives any of these documents (they carry the patient's name). The visit report and the prescription are clinical: `Reception`, `TenantAdmin`, `Nurse` and every other doctor are refused, exactly as for the JSON visit print.

The PDF is text-only Latin-1 rendered with the built-in PDF fonts (no font files, no paid library). Characters outside Latin-1, such as Arabic, print as `?` in the PDF; documents in Arabic are rendered by the client from the JSON. An invoice document will be added with the `Accounting` module; until then the receipt is the only financial document.

#### `GET /api/hospital-bookings/patients/me/visits` (`Patient`) & `GET /api/hospital-bookings/patients/{patientId}/visits` (`Doctor` / `Nurse`)
Returns paged completed visit summaries with visit date/time, hospital/center, doctor & specialty, diagnosis, and prescription. `/patients/me/visits?dependentPatientId=` returns a linked dependent's visits to the guardian (audited `ReadDependentRecord`; `403 DEPENDENT_NOT_LINKED` otherwise, task 15b). For `/patients/{patientId}/visits` the caller must have an active care relationship: a `Doctor` must be the doctor of a booking for this patient in its tenant (`Confirmed`, `CheckedIn` or `Completed`, from confirmation until 30 days after the visit); a `Nurse` must be assigned to the care team of such a booking. Otherwise `403 FORBIDDEN`. The visits recorded by the caller's own tenant are always returned; visits recorded by other tenants only while the patient's platform-wide history-sharing consent is active (a withdrawal applies to the next call). `Reception`, `TenantAdmin` and `SuperAdmin` always get `403 FORBIDDEN`. Every successful call writes a `ReadClinicalHistory` audit entry (actor, actor tenant, patient id, endpoint, `HistorySharing`, and `CrossTenant` = another tenant's visit was returned).

#### `GET /api/hospital-bookings/reports/visits` (`SuperAdmin` / `TenantAdmin` / `Reception` / `Doctor` / `Nurse`)
Filtered dashboard visit report (`from`, `to`, `hospitalCenterId`, `doctorUserId`, `specialty`, `bookingType`, `status`, `pageNumber`, `pageSize`). Staff see only their tenant's centers; `Doctor` sees only own bookings. `diagnosis` is populated only for `Doctor` callers and is `null` for every other role; a report that returns diagnoses writes a `ReadVisitReportDiagnoses` audit entry. `patientName` is `null` for `SuperAdmin`.

#### `GET /api/hospital-bookings/analytics/research` (`SuperAdmin` / `TenantAdmin` / `Doctor`)
Aggregated, de-identified analytics for management and research. Query: `from` and `to` only (both required, `from < to`, span at most 366 days, otherwise `400 INVALID_DATE_RANGE`). The former `hospitalCenterId`, `specialty` and `bookingType` filters were removed in task 15b (owner decision): sending any of them answers `400 VALIDATION_ERROR`, because differently filtered requests could be compared to reveal hidden cells. Use the specialty and booking type splits of the response, or the `hospital.research` report (section 3.15).
- Scope: non-`SuperAdmin` callers see only their own tenant's centers; `SuperAdmin` sees every tenant (governance read). Other roles get `403 FORBIDDEN`.
- Aggregation runs in the database. Every count that covers fewer than `minimumGroupSize` (5) distinct patients is `null`, and a whole group (specialty, status, day, diagnosis code) below it is left out; complementary suppression hides a second group wherever a published total would reveal a hidden one (also for diagnoses against the completed-visit total, task 15b), and percentages cover the shown groups only; `suppressedGroupsCount` says how many groups were left out.
- No revenue and no free-text diagnosis is ever returned. `byDiagnosis` groups completed visits by ICD-10 `diagnosisCode` (visits recorded without a code are not included), and is filled only for `Doctor` callers.
```json
{
  "fromUtc": "2026-12-01T00:00:00+00:00",
  "toUtc": "2026-12-31T00:00:00+00:00",
  "minimumGroupSize": 5,
  "totalBookings": 12,
  "onlineBookingsCount": 7,
  "walkInBookingsCount": 5,
  "completedVisitsCount": 9,
  "cancelledCount": null,
  "noShowCount": null,
  "bySpecialty": [{ "specialty": "Cardiology", "bookingsCount": 12, "completedVisitsCount": 9, "onlineCount": 7, "walkInCount": 5 }],
  "byDiagnosis": [{ "diagnosisCode": "I10", "count": 6, "percentage": 100.00 }],
  "byStatus": [{ "status": "Completed", "count": 9 }],
  "dailyTrends": [],
  "suppressedGroupsCount": 4
}
```

### 3.8 Offline Sync and Idempotency

Offline staff apps (reception desk, doctor outpatient screen) keep a local copy of their scope, queue changes while offline, and sync when the connection returns. The backend provides change feeds, idempotency keys, a batch endpoint, client-generated ids, and server timestamps.

#### Idempotency keys (every `POST`, `PUT`, `PATCH`, `DELETE`)
- Send `Idempotency-Key: <key>` (8 to 128 characters: letters, digits, `.`, `_`, `:`, `-`; a UUID is fine). Optional on direct calls today; required for every batch operation.
- Keys are scoped per signed-in user. The first final response (2xx, and 4xx other than 401, 408, 429) is stored with the request fingerprint (method, path, query, body) for `Idempotency:RetentionHours` (default 24). A retry with the same key and the same request gets the stored status, body and `Location` again, plus the header `Idempotent-Replayed: true`, and nothing runs twice. A response body larger than `Idempotency:MaxStoredResponseBytes` (1 MB) is replayed with its status only.
- Same key with a different request: `422 IDEMPOTENCY_KEY_REUSED`. Same key while the first request is still running: `409 IDEMPOTENCY_KEY_IN_PROGRESS` (retry later; a claim whose request crashed is taken over after `Idempotency:InProgressTimeoutSeconds`, default 120). Malformed key: `400 IDEMPOTENCY_KEY_INVALID`.
- 5xx responses, 401, 408, 429 and requests that end in an unhandled error (including `409 CONCURRENCY_CONFLICT` and `409 DUPLICATE_RESOURCE`) are not stored, so a retry with the same key runs again.
- The header is ignored on anonymous calls and on endpoints whose response carries a secret: everything under `/api/core/auth`, `POST /api/tenant/payments/{paymentId}/approval-codes` (plain approval code) and `POST /api/consultations/{id}/start-video` and `POST /api/consultations/{id}/join-video` (video token).

#### Client-generated ids
Offline-critical creates accept an optional client-generated GUID so a device can reference the new record before it syncs: `POST /api/hospital-bookings/bookings/walk-in` (`id`), `POST /api/hospital-bookings/bookings/{bookingId}/visit` (`visitId`, and `id` per prescription item), `POST /api/hospital-bookings/visits/{visitId}/prescription/items` (`id`), `POST /api/consultations/{id}/messages` (`id`), `POST /api/consultations/{id}/attachments/uploads` and `/from-document` (`fileId`), `POST /api/core/patients/me/documents/uploads` and `.../save-to-documents` (`documentId`), `POST /api/hospital-bookings/bookings/{id}/care-team` (`id`), `POST /api/tenant/patients/{patientId}/consents` (`id`, staff-recorded signed consent), `POST /api/tenant/patients` (`id`, and `id` per signed consent), `POST /api/hospital-bookings/cash-drawer/shifts` (`id`). An id that already exists returns `409 DUPLICATE_RESOURCE`. A walk-in recorded offline may carry `provisionalReceiptReference` (the reference the device printed); the server assigns the final receipt number when the operation is applied. Cash drawer shifts have their own feed, `GET /api/hospital-bookings/sync/cash-drawer-shifts` (section 3.16). Billable services, payers and price lists accept `id` as well (`POST /api/billing/services`, `/payers`, `/price-lists`), and an offline desk keeps the tenant's prices through `GET /api/billing/sync/billable-services`, `/sync/price-lists` and `/sync/price-list-items` (section 3.17).

#### Change feeds (`GET /api/hospital-bookings/sync/...`)
Query: `cursor` (opaque, omit to start from the beginning), `limit` (1 to 500, default 100; otherwise `400 VALIDATION_ERROR`). Response:
```json
{
  "collection": "bookings",
  "changes": [
    { "id": "8c1f...", "operation": "Upsert", "createdAt": "2026-12-11T08:00:00+00:00", "updatedAt": "2026-12-11T08:05:12+00:00", "deletedAt": null, "data": { "bookingNumber": "HB-20261211-1A2B3C4", "status": "CheckedIn" } },
    { "id": "51aa...", "operation": "Delete", "createdAt": "2026-12-10T09:00:00+00:00", "updatedAt": "2026-12-11T07:59:00+00:00", "deletedAt": "2026-12-11T07:59:00+00:00", "data": null }
  ],
  "nextCursor": "djF8Ym9va2luZ3N8...",
  "hasMore": false,
  "serverTimeUtc": "2026-12-11T08:06:00+00:00"
}
```
- Changes come oldest first. Each record appears once per page with its latest state; `operation` is `Upsert` (insert or update; apply by `id`) or `Delete` (a soft-deleted record: a tombstone with `data: null`). `createdAt` and `updatedAt` are server timestamps; `updatedAt` is set by the database on every change.
- Keep calling with `nextCursor` while `hasMore` is `true`; store the last `nextCursor` and poll with it later. An empty page returns the same cursor.
- A change becomes visible once every older write transaction in the database has finished, so a feed can lag a moment behind a write, but never skips a change that committed late.
- The cursor is bound to the caller, the collection and the scope (`hospitalCenterId` or the patient). Using it with another user, collection or scope, or a malformed cursor, returns `400 SYNC_CURSOR_INVALID`: start again without a cursor.
- Records that leave a scope are not announced: devices drop bookings and slots older than the operational window, and drop a patient's clinical records when the care relationship ends.

| Feed | Roles | Scope | Notes |
|---|---|---|---|
| `GET /sync/hospital-centers` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | the caller's tenant | Center (branch) settings. |
| `GET /sync/departments?hospitalCenterId=` | same | tenant, or one center | Unknown or another tenant's center: `404 HOSPITAL_NOT_FOUND`. |
| `GET /sync/schedule-slots?hospitalCenterId=` | same | tenant or center, slots starting from `Sync:OperationalWindowDays` (default 30) days ago | `heldByPatientId` is not exposed. |
| `GET /sync/bookings?hospitalCenterId=` | same | tenant or center, bookings scheduled inside the operational window | A `Doctor` gets only own bookings and is the only role that receives `patientNotes`. `queuePosition` is not synced (devices compute it). `patientName` is the current name from Core. `careTeam` lists the open nurse assignments; assigning or removing a nurse makes the booking reappear in the feed. |
| `GET /sync/patients/{patientId}/clinical-visits` | `Doctor`, `Nurse` | one patient: visits recorded in the caller's tenant, plus other tenants' visits while the patient's history-sharing consent is active | Requires the same active care relationship as `GET /patients/{patientId}/visits` (otherwise `403 FORBIDDEN`). A page that returns records writes a `SyncClinicalHistory` audit entry. The cursor records whether history sharing was active: after the patient grants or withdraws it, the old cursor gets `400 SYNC_CURSOR_INVALID`; drop the cached records of that patient and start again. |
| `GET /sync/patients/{patientId}/visit-prescriptions` | `Doctor`, `Nurse` | same | Each prescription carries its current (not deleted) `items`; an item change updates the prescription. Audited like visits. |

`SuperAdmin` and `Patient` get `403 FORBIDDEN` on every feed. Consultations are not offline features (chat and video need a connection) and have no feed.

#### `POST /api/sync/batch` (any authenticated user)
Applies queued offline operations in order. Each operation is the HTTP call the client would have made online:
```json
{
  "operations": [
    { "operationId": "0b7d...", "idempotencyKey": "op-0b7d...", "method": "POST", "path": "/api/hospital-bookings/bookings/walk-in", "body": { "patientId": "...", "paymentMethod": "Cash", "scheduleSlotId": "...", "id": "e3f1..." } },
    { "operationId": "4c2a...", "idempotencyKey": "op-4c2a...", "method": "POST", "path": "/api/hospital-bookings/bookings/e3f1.../check-in", "body": null }
  ]
}
```
- 1 to 100 operations; `operationId` (client GUID) and `idempotencyKey` must be unique within the batch; `method` is `POST`, `PUT`, `PATCH` or `DELETE`; `path` is a relative path under `/api/` (not `/api/core/auth/...` or `/api/sync/...`). Otherwise `400 VALIDATION_ERROR` (or `400 IDEMPOTENCY_KEY_INVALID`) and nothing runs.
- Every operation runs as its own request with the caller's token: the endpoint's policy, validation, tenant guard, audit and idempotency apply exactly as online, so the batch grants nothing extra. Operations are independent: a failure does not stop the next one.
- Response: `{ "results": [ { "operationId", "status", "statusCode", "code", "message", "response" } ] }` in request order. `status`:
  - `Applied`: the change was made now (`response` is the endpoint's JSON body).
  - `Duplicate`: the same operation already ran; its stored result is returned (`response` as above). Retrying a whole batch after a lost connection is safe.
  - `Conflict` (409): the server state changed meanwhile and the server rule won (for example `INVALID_STATUS_TRANSITION`, `SLOT_UNAVAILABLE`, `ONLINE_PAID_SLOT_PROTECTED`, `CONCURRENCY_CONFLICT`, `DUPLICATE_RESOURCE`, `IDEMPOTENCY_KEY_IN_PROGRESS`); show the user what happened.
  - `Rejected` (other 4xx): the operation is not allowed or not valid (`FORBIDDEN`, `BOOKING_NOT_FOUND`, `VALIDATION_ERROR`, `IDEMPOTENCY_KEY_REUSED`, `BATCH_OPERATION_NOT_SUPPORTED`, ...); do not retry unchanged.
  - `Failed` (5xx, 408, 429): temporary; retry later with the same key.
- Endpoints that ignore idempotency keys (see above) return `Rejected` with `400 BATCH_OPERATION_NOT_SUPPORTED`. File bytes never go through the batch (or the API): queue the upload request and confirm, and upload the bytes to the signed link when online.

### 3.9 Legal Documents and Patient Consent (`/api/legal`, `/api/admin/legal`, consents)

Legal texts are versioned per document type and audience, in Arabic and English (Markdown bodies). Until a user accepts the required versions, only new activity is blocked (owner decision, task 08): clinical and front-desk work never is. Development servers publish seeded placeholder texts titled "DRAFT - to be replaced by a lawyer"; other environments keep them as drafts until the platform owner publishes real texts, so nothing is required there yet.

| Route | Who | Notes |
|---|---|---|
| `GET /api/v1/legal/documents?audience=Patient` | Anonymous | Documents with `current` (version in force) and `upcoming` (published, effective date ahead) versions, each with Arabic and English title and body, `contentSha256`, `isPlaceholder`. `audience` is optional. |
| `GET /api/v1/legal/documents/{documentId}/versions/{versionNumber}` | Anonymous | One published or retired version; a draft or unknown version is `404 LEGAL_DOCUMENT_NOT_FOUND`. |
| `GET /api/v1/legal/me/pending` | Signed in | `{ documentVersionIds, documents }`; the same object as `pendingLegalDocuments` on register, login and refresh. |
| `POST /api/v1/legal/acceptances` | Signed in | `{ documentVersionIds: [...] (0 to 20), channel: PatientApp/WebPortal/StaffDesk, locale: ar/en, clientInfo? }`. Returns `{ acceptances, pending }`. Accepting again returns the existing rows. A patient accepting a consent text also grants that consent. Errors: `404 LEGAL_DOCUMENT_NOT_FOUND` (unknown, draft, `Website`, or another audience's version), `409 LEGAL_VERSION_OUTDATED` (neither in force nor upcoming). |
| `GET /api/v1/legal/me/acceptances?pageNumber=&pageSize=` | Signed in | Own acceptance history, newest first. |
| `GET /api/v1/admin/legal/documents?audience=&documentType=` | `SuperAdmin` | Every document with all versions (drafts included), without the texts. |
| `POST /api/v1/admin/legal/documents/{documentId}/versions` | `SuperAdmin` | `{ titleAr, titleEn, bodyAr, bodyEn }`; creates the next draft (`201`). Audited. |
| `PUT /api/v1/admin/legal/versions/{versionId}` | `SuperAdmin` | Edits a draft only (`409 LEGAL_VERSION_NOT_DRAFT`); an edited draft is no longer a placeholder. Audited. |
| `POST /api/v1/admin/legal/versions/{versionId}/publish` | `SuperAdmin` | `{ reason, requiresReacceptance = true, effectiveAtUtc? }`. Retires the previous published version. A future `effectiveAtUtc` (at most a year ahead) is a notice period; `requiresReacceptance: false` (editorial fix) keeps earlier acceptances valid. Audited with the reason. |
| `GET /api/v1/tenant/staff/legal-status?pageNumber=&pageSize=` | `TenantAdmin` | The tenant's staff with their pending document types and versions and the last acceptance time; never the texts. |
| `GET /api/v1/core/patients/me/consents?pageNumber=&pageSize=` | `Patient` | Own consent grants and withdrawals, newest first. |
| `GET /api/v1/core/patients/me/consents/status` | `Patient` | `{ patientId, healthDataProcessing, historySharing, telemedicine }`, each `{ active, grantedAtUtc, method }`. |
| `POST /api/v1/core/patients/me/consents` | `Patient` | `{ consentType, documentVersionId, locale?, clientInfo? }`; the version must be the consent text of that type (in force or upcoming). Also records the acceptance of the text. A grant for a newer version replaces the active one. |
| `POST /api/v1/core/patients/me/consents/{consentType}/withdraw` | `Patient` | `404 CONSENT_NOT_FOUND` when none is active; `400 BAD_REQUEST` for an unknown type. Withdrawing `HealthDataProcessing` blocks new activity; withdrawing `HistorySharing` applies to the next history read. Records are never deleted. |
| `GET /api/v1/core/patients/me/history-access?dependentPatientId=` | `Patient` | Task 26 (M-02). Tenants approved, and formerly approved, to see the patient's records from other tenants: `[{ id, tenantId, tenantName, source (App, SelfBooked or Grandfathered), grantedAtUtc, revokedAtUtc, isActive }]`. Since task 26c a tenant where the patient (or guardian) booked online in the app is listed as `SelfBooked` and can be revoked like any other row. `403 DEPENDENT_NOT_LINKED` for a dependent without an open family link. |
| `POST /api/v1/core/patients/me/history-access` | `Patient` | `{ tenantId? , hospitalCenterId?, dependentPatientId? }` (exactly one of `tenantId` and `hospitalCenterId`, `400 VALIDATION_ERROR` otherwise; `hospitalCenterId` is the center shown on a booking). Approves that tenant; idempotent (`200` with the active approval). Audited `GrantTenantHistoryAccess`. `404 TENANT_NOT_FOUND`, `403 DEPENDENT_NOT_LINKED`. Staff roles get `403`: only the patient's own session approves. |
| `POST /api/v1/core/patients/me/history-access/{tenantId}/revoke?dependentPatientId=` | `Patient` | Revokes the approval; the tenant's clinicians see only its own records from the next read (the clinical sync feeds then refuse the old cursor with `400 SYNC_CURSOR_INVALID`). Audited `RevokeTenantHistoryAccess`. `404 HISTORY_ACCESS_NOT_FOUND`. |

Cross-tenant history (task 26, owner decision M-02): the doctor and assigned nurses of a booking see visits, diagnoses, prescriptions and medications recorded by other tenants only when the patient's `HistorySharing` consent is active and the tenant is approved: an approval above, a confirmed online booking the patient (or guardian) made at that tenant in the app (recorded as a `SelfBooked` approval; after a revoke, only a new confirmed online booking there approves it again), or a file the patient already had there before task 26 (grandfathered, source `Grandfathered`). A walk-in, desk registration or link never approves by itself. Otherwise the tenant's own records and the patient-entered safety data are shown and the clinical summary carries `otherProviderRecordsHidden: true`. History audit rows record `HistorySharing` and `TenantApproved`.
| `POST /api/v1/tenant/patients/{patientId}/consents` | `TenantAdmin`, `Reception` | Consent the patient signed on paper: `{ id?, consentType (HealthDataProcessing or HistorySharing), documentVersionId, signedFormFileId?, paperReference? }`, one of the last two required. Client id; works in a sync batch. Returns `201`. |
| `GET /api/v1/tenant/patients/{patientId}/consent-status` | `TenantAdmin`, `Reception` | Booleans, dates and method only. |

Requirements per role (only when a version is in force): `Patient` accepts `TermsOfUse` and `PrivacyPolicy` and grants `HealthDataProcessing` (consent text `HealthDataConsent`) before new activity, and `Telemedicine` (`TelemedicineConsent`) before a consultation request; `TenantAdmin` accepts `TenantSubscriptionAgreement` and `AcceptableUsePolicy` (`Tenant`); `Doctor`, `Nurse`, `Reception` accept `AcceptableUsePolicy` (`Staff`) but are never blocked; `Consultant` and `Pharmacist` accept `ConsultantAgreement` and `AcceptableUsePolicy` (`Consultant`); `SuperAdmin` nothing.

Blocked routes answer `403 LEGAL_ACCEPTANCE_REQUIRED` (a document to accept) or `403 CONSENT_REQUIRED` (a consent to grant), with `errors.documentVersionIds` listing what to accept:
- patient: `POST /schedules/slots/{slotId}/hold`, `POST /bookings/online`, `POST /api/consultations` (also needs telemedicine consent), `POST /api/core/payments/checkout`, `POST /api/core/patients/me/documents/uploads`;
- consultant and pharmacist: `POST /api/consultations/{id}/accept`, `POST /api/consultations/consultants/me/slots`;
- TenantAdmin: staff creation and status, refund settings and code permissions, `register-staff`, hospital creation and settings, tenant settings, departments, schedule slot creation and deletion.

Pending item fields: `documentId`, `documentType`, `audience`, `documentVersionId`, `versionNumber`, `titleAr`, `titleEn`, `effectiveAtUtc`, `kind` (`Acceptance` or `Consent`), `consentType` (for consent texts), `requiredFor` (`NewActivity` or `ConsultationRequest`). The pending state is cached up to 5 minutes and refreshed at once when the user accepts, grants or withdraws, or when a new version is published.

Front desk consent routes reach a patient only through a `Confirmed`, `CheckedIn` or `Completed` booking at the caller's tenant inside the 30-day window (record the walk-in first, then the consent); any other patient is `404 PATIENT_NOT_FOUND`. A `signedFormFileId` must be a `Ready` file in the tenant's storage partition (`404 FILE_NOT_FOUND`).

### 3.10 Platform Billing and Module Gating (`/api/admin/billing`, `/api/admin/tenants/{tenantId}/...`, `/api/tenant/subscription`)

Tenants pay per module (`HospitalBookings`, `Consultations`; `Inpatient` and `Surgery` need `HospitalBookings` and are sold to hospitals only; `Pharmacy`, `Accounting`, `HR`, `Laboratory` can be priced and paid ahead of being built). Payments are received outside the system and recorded by the platform owner. Amounts are in the platform currency (`Payments:Currency`). Every SuperAdmin mutation is audited with its reason. Responses carry tenant business data only, never patient data. Behavior: `docs/Architecture.md` section 4.1.

| Route | Who | Notes |
|---|---|---|
| `GET /api/v1/admin/billing/module-prices` | `SuperAdmin` | `{ currency, modules: [{ name, requires, allowedTenantTypes, isBuilt, currentMonthly, currentYearly }] }` |
| `GET /api/v1/admin/billing/module-prices/history?module=&billingPeriod=&pageNumber=&pageSize=` | `SuperAdmin` | Price history, newest first; `effectiveToUtc` null on the current price |
| `POST /api/v1/admin/billing/module-prices` | `SuperAdmin` | `{ module, billingPeriod, amount, reason }` (`201`). Closes the current price of that module and period. `400 INVALID_AMOUNT` when a yearly price is not below 12 monthly prices; `Core` is never priced (`400 VALIDATION_ERROR`) |
| `GET /api/v1/admin/billing/plans?pageNumber=&pageSize=` | `SuperAdmin` | Plans with `storageQuotaBytes`, `uploadsPerMinutePerTenant`, `uploadsPerMinutePerUser` (null: platform default), the `effective*` values in force, `maxBranches`, `maxActiveStaff`, `maxBeds` (reserved, not enforced), `isDefault` |
| `POST /api/v1/admin/billing/plans` | `SuperAdmin` | `{ code, name, storageQuotaBytes?, uploadsPerMinutePerTenant?, uploadsPerMinutePerUser?, maxBranches?, maxActiveStaff?, maxBeds?, isDefault, reason? }` (`201`); `409 DUPLICATE_RESOURCE` for a code in use (any case) |
| `PUT /api/v1/admin/billing/plans/{planId}` | `SuperAdmin` | Same fields without `code`; `404 PLAN_NOT_FOUND`. Applies to every tenant on the plan |
| `PUT /api/v1/admin/tenants/{tenantId}/plan` | `SuperAdmin` | `{ planId, reason }`; returns the subscription. `404 TENANT_NOT_FOUND`, `PLAN_NOT_FOUND` |
| `GET /api/v1/admin/tenants/{tenantId}/subscription` | `SuperAdmin` | `{ tenantId, tenantName, tenantType, plan, status, isSuspended, earliestPaidThroughUtc, graceDays, currency, modules: [{ module, state, access, billingPeriod, listPrice, agreedPrice, paidThroughUtc, graceEndsAtUtc, isLegacyOpenEnded, activatedAtUtc, removedAtUtc }] }` |
| `GET /api/v1/admin/tenants/{tenantId}/subscription/payments?pageNumber=&pageSize=` | `SuperAdmin` | Payments newest first with their lines and the owner's `notes` |
| `POST /api/v1/admin/tenants/{tenantId}/subscription/payments` | `SuperAdmin` | Below. `201 { payment, subscription }`. Client id |
| `POST /api/v1/admin/tenants/{tenantId}/subscription/payments/{paymentId}/void` | `SuperAdmin` | `{ reason }`. Each module's end becomes the later of its manual end and the other recorded payments; a module left without a paid period is `Expired`. `404 SUBSCRIPTION_PAYMENT_NOT_FOUND`, `409 PAYMENT_ALREADY_VOIDED` |
| `POST /api/v1/admin/tenants/{tenantId}/subscription/suspend`, `/resume` | `SuperAdmin` | `{ reason }`; every module read-only while suspended |
| `POST /api/v1/admin/tenants/{tenantId}/subscription/modules/{module}/remove` | `SuperAdmin` | `{ reason }`; data stays, read-only; a later payment brings the module back. `404 MODULE_NOT_SUBSCRIBED` |
| `GET /api/v1/admin/billing/reports/revenue?from=&to=&groupBy=month\|tenant\|module&pageNumber=&pageSize=` | `SuperAdmin` | Cash basis by the month of `receivedAtUtc` (UTC), voided payments excluded. `{ fromUtc, toUtc, groupBy, currency, total, rows: { items: [{ key, label, amount, count }] } }`. `400 INVALID_DATE_RANGE` (both dates required, at most 366 days) |
| `GET /api/v1/admin/billing/reports/expected-income?pageNumber=&pageSize=` | `SuperAdmin` | `{ currency, monthlyTotal, byModule: [{ module, tenants, monthlyAmount }], withoutAgreedPrice }`: usable modules, yearly prices divided by 12; migrated modules without a price are listed (paged) instead of counted |
| `GET /api/v1/admin/billing/reports/renewals?withinDays=30&pageNumber=&pageSize=` | `SuperAdmin` | Active modules ending within the days (1 to 366, `400 INVALID_DATE_RANGE`), earliest first: `{ tenantId, tenantName, module, state, paidThroughUtc, daysLeft, agreedPrice, billingPeriod }` |
| `GET /api/v1/admin/billing/reports/overdue?pageNumber=&pageSize=` | `SuperAdmin` | Modules whose paid period ended (`PastDue`, `Expired`, or `Active` not yet moved by the hourly job); `daysLeft` is negative |
| `GET /api/v1/tenant/subscription` | `TenantAdmin` | Own subscription (same shape as the SuperAdmin view) |
| `GET /api/v1/tenant/subscription/payments?pageNumber=&pageSize=` | `TenantAdmin` | Own payments; `notes` is always null |

Recording a payment:
```json
{
  "id": "6f0b6a39-2c1f-4b1a-9a63-8a2a3f8b9d10",
  "amountReceived": 900,
  "method": "BankTransfer",
  "receivedAtUtc": "2026-12-10T09:00:00Z",
  "reference": "TRX-55821",
  "notes": "Paid by the hospital's finance office",
  "reason": "Two months of consultations",
  "lines": [ { "module": "Consultations", "billingPeriod": "Monthly", "periodsCount": 2, "discountAmount": 100 } ]
}
```
- `id` is optional (client-generated; `409 DUPLICATE_RESOURCE` when it exists). `receivedAtUtc` cannot be in the future. 1 to 10 lines, each module once, `periodsCount` 1 to 36.
- The list amount is the current price times `periodsCount` (`409 MODULE_PRICE_NOT_SET` without a price). Send `discountAmount` or `agreedAmount` (or neither: the list amount); when both are sent they must agree. The agreed amounts must add up to `amountReceived` (`400 INVALID_AMOUNT`).
- `409 MODULE_NOT_AVAILABLE` when the module is not sold to the tenant's type; `409 MODULE_DEPENDENCY_MISSING` when a required module is neither in the same payment nor active through the line's end.
- Coverage continues from the module's current end while it is paid or in its grace period, otherwise from now. The tenant's admins receive `SUBSCRIPTION_UPDATED`.

Module gating (every client):
- Each module's routes are gated by the caller's tenant: a module never subscribed answers `403 MODULE_NOT_ENABLED` to every request; a read-only module (pending, expired after the `Billing:GraceDays` grace period, suspended or removed) answers writes with `403 SUBSCRIPTION_INACTIVE` and keeps reads, login and refresh. Writes that finish work already started stay allowed while read-only: check-in, no-show, cancellation, desk refund, reschedule and swap, visit completion and prescription items, care team, slot deletion, refunds and approval codes; in Consultations every consultation write except accepting a request, plus availability and slot deletion. The check runs before request validation, so a gated request never reaches it.
- Gated: every `/api/hospital-bookings/*` route and `PATCH /api/tenant/settings`, `/api/tenant/payments*` (as `HospitalBookings`), `/api/consultations/consultants/*`, `/api/consultations/{id}*`, `GET /api/consultations` and `/api/consultations/payments*` (as `Consultations`). Not gated: Core routes, legal routes, the herbs catalog, SuperAdmin, patients and independent consultants (no tenant).
- Patient actions are gated by the target's tenant: slot hold and online booking need the center's tenant to have `HospitalBookings`, and a consultation request to a consultant who belongs to a tenant needs that tenant's `Consultations` (`403 MODULE_NOT_ENABLED` or `SUBSCRIPTION_INACTIVE`). `GET /api/hospital-bookings/hospitals` lists only centers that can take bookings (staff also see their own; SuperAdmin all), and `GET /api/consultations/consultants` hides consultants of tenants whose `Consultations` cannot take requests.
- Notifications: `SUBSCRIPTION_UPDATED` (owner changes, start of the grace period), `SUBSCRIPTION_RENEWAL_DUE` (30, 7 and 1 days before a module ends) and `SUBSCRIPTION_EXPIRED` (grace period over), to the tenant's admins; the last two also to every SuperAdmin.

### 3.11 Platform Owner Console (`/api/admin/console`, SuperAdmin only)

Every route answers `403 FORBIDDEN` to any other role. No console response or export contains patient personal or clinical data: only tenant and consultant business data and aggregates (owner decision V-09). Behavior: `docs/Architecture.md` section 4.3.

| Route | Notes |
|---|---|
| `GET /api/v1/admin/console/summary` | `{ generatedAtUtc, tenants: { total, active, pending, suspended, expired, atRisk, withOverdueModules, renewalDue, inactive }, consultants: { total, active, pending, suspended, expired, expiringWithin30Days }, pharmacies: { total }, revenue: { currency, thisMonth, previousMonth, expectedMonthlyIncome }, previousMonthChurn, consultantPayouts: { currency, withoutCommissionRate, commissionThisMonth, pendingBalances, availableBalances, failedPayoutsLast30Days, payoutsInManualReview } }` (a churn row, below). `consultants` counts account statuses; `pending`, `expired` and `expiringWithin30Days` are always 0 (kept for existing clients) |
| `GET /api/v1/admin/console/subscribers?type=&status=&module=&plan=&expiringWithinDays=&overdue=&inactiveDays=&atRisk=&search=&sort=&pageNumber=&pageSize=` | Paged `SubscriberRow`s (below). `type`: `Tenant` (default), `Consultant`, `Pharmacy` (empty until pharmacies exist). `status`: tenants `Active`, `Pending`, `Suspended`, `Expired` (summary status); consultants `Active` or `Suspended` (account status). `module`, `plan`, `expiringWithinDays`, `overdue`, `atRisk` filter tenants only. `expiringWithinDays` 1 to 366; `inactiveDays` 1 to 3650 (no sign-in for that long); `search` (max 100) matches the tenant name or a contact's name, email or phone, or the consultant's name, email or phone, case-insensitive. `sort`: tenants `name` (default), `createdAt`, `expiry`, `lastActivity`, `lastPayment`; consultants `createdAt` (default `-createdAt`); prefix `-` for descending. `pageSize` 1 to 100 (default 20). Invalid values: `400 VALIDATION_ERROR` |
| `GET /api/v1/admin/console/subscribers/export?format=csv\|xlsx&...` | Same filters (paging ignored); `format` defaults to `csv`. File download (`text/csv; charset=utf-8` with BOM, or `.xlsx`). `400 EXPORT_TOO_LARGE` above `Console:MaxExportRows` (10 000). Audited `ExportConsoleData` |
| `GET /api/v1/admin/console/tenants/{tenantId}` | `{ profile, contacts, branches, staffCounts, subscription, payments, usage, health, notes, notesTotal }` (below). `404 TENANT_NOT_FOUND` |
| `POST /api/v1/admin/console/tenants/{tenantId}/contacts` | `{ name, title?, phone?, email?, isPrimary, reason? }` (`201`). A new primary replaces the previous one. Audited. `404 TENANT_NOT_FOUND` |
| `PUT /api/v1/admin/console/tenants/{tenantId}/contacts/{contactId}` | Same body; audited. `404 CONTACT_NOT_FOUND` (also for another tenant's contact) |
| `DELETE /api/v1/admin/console/tenants/{tenantId}/contacts/{contactId}?reason=` | Soft delete, `204`; audited. `404 CONTACT_NOT_FOUND` |
| `GET /api/v1/admin/console/subscribers/{type}/{subscriberId}/notes?pageNumber=&pageSize=` | Notes newest first: `{ id, subscriberType, subscriberId, authorUserId, authorName, body, createdAtUtc }`. `subscriberId` is the tenant id or the consultant's user id. `404 SUBSCRIBER_NOT_FOUND` |
| `POST /api/v1/admin/console/subscribers/{type}/{subscriberId}/notes` | `{ body }` (1 to 4000 characters; `201`). Append-only: there is no edit or delete; a correction is a new note. Notes must never contain patient data. Audited. `404 SUBSCRIBER_NOT_FOUND` |
| `GET /api/v1/admin/console/reports/churn?from=&to=` | `{ fromUtc, toUtc, churnAfterDays, currency, totalChurned, totalChurnedMonthlyIncome, months: [{ month, monthStartUtc, subscribedAtStart, churned, logoChurnRatePercent, monthlyIncomeAtStart, churnedMonthlyIncome, revenueChurnRatePercent, isFinal }] }`, one row per UTC calendar month touched by the range. `400 INVALID_DATE_RANGE` (both required, at most 366 days) |
| `GET /api/v1/admin/console/reports/churn/export?format=csv\|xlsx&from=&to=` | The churn months as a file; audited |

`SubscriberRow` (one shape for every type; fields of the other type are null): `type`, `id`, `name`, `status`, `isActive` (tenant or account active), `createdAtUtc`, `expiresAtUtc` (tenant: earliest end of an active module; consultants: always null), `lastActivityAtUtc` (latest sign-in or session refresh), `daysSinceLastActivity`, `contactName`, `contactEmail`, `contactPhone` (tenant's primary contact, or the consultant's own account); tenants: `tenantType`, `plan`, `modules: [{ module, state, paidThroughUtc }]`, `lastPaymentAtUtc`, `lastPaymentAmount`, `currency`, `health: { atRisk, flags, overdueModules, renewalDue, daysSinceLastActivity, usageTrendPercent, usageLast30Days, usagePrevious30Days }`; consultants: `specialization`, `verificationStatus`, `isAvailableForRequests`, `affiliatedTenantId`, `affiliatedTenantName`, `consultationsCompletedLast30Days`, `commissionPercent` (in effect now; null when no rate is set, so the consultant cannot be paid through the app), `statusReason`. Health flags: `Overdue`, `RenewalDue` (an active module ends within 30 days), `Inactive` (no sign-in for 14 days), `UsageDropping` (usage of the last 30 days 30 % or more below the 30 days before); `atRisk` is overdue, inactive or dropping. Usage counts sign-ins, bookings, visits and consultations from the daily snapshot (UTC days, the current day excluded).

Tenant detail: `profile { id, name, tenantType, isActive, createdAtUtc, status, plan, expiresAtUtc, lastPaymentAtUtc, lastPaymentAmount, currency, lastActivityAtUtc }`; `contacts`; `branches: [{ id, tenantId, name, centerType, isActive }]`; `staffCounts: [{ role, active, inactive }]`; `subscription` (as `GET /api/v1/admin/tenants/{tenantId}/subscription`); `payments` (first 20, as the payments route); `usage: [{ month, peakActiveStaffUsers, signIns, bookingsCreated, visitsCompleted, consultationsCompleted, storageBytes, daysRecorded }]` for the last 12 calendar months; `health`; the 50 newest `notes` and `notesTotal`.

### 3.12 Consultant Commission, Ledger and Payouts (`/api/admin/consultants/{id}/...`, `/api/admin/payouts`, `/api/admin/reports/*`, `/api/consultants/me/*`)

Consultants pay no subscription; the platform keeps a commission on consultations paid through the app and pays the rest weekly. Admin routes are `SuperAdmin` only (`403 FORBIDDEN` for every other role) and identify a consultant by the consultant profile id, like the other `/api/admin/consultants` routes; they never return patient data. Consultant routes (`ClinicalStaff`: `Consultant`, `Pharmacist`, `Doctor`) read and change only the caller's own data; `SuperAdmin` and patients get `403 FORBIDDEN`. Behavior: `docs/Architecture.md` section 4.4. Amounts are in `Payments:Currency`.

| Route | Who | Notes |
|---|---|---|
| `PUT /api/v1/admin/consultants/{consultantId}/commission` | SuperAdmin | `{ percent, effectiveFromUtc?, reason }`: percent 0 to 100 (two decimals), from now (default) or a future moment; a past moment is `400 VALIDATION_ERROR` (never retroactive). Returns the history (below). Audited `ChangeCommissionRate`. `404 CONSULTANT_NOT_FOUND`; the same instant twice is `409 DUPLICATE_RESOURCE` |
| `GET /api/v1/admin/consultants/{consultantId}/commission` | SuperAdmin | `{ consultantProfileId, consultantUserId, currentPercent, rates: [{ id, percent, effectiveFromUtc, setByUserId, reason, createdAtUtc }] }`, newest first. `currentPercent` is null until a rate is set |
| `POST /api/v1/admin/consultants/{consultantId}/payout-hold` | SuperAdmin | `{ reason }` (required). Stops payouts until released; placing it again changes nothing. `{ consultantProfileId, consultantUserId, onHold, reason, placedAtUtc, placedByUserId }`. Audited `PlacePayoutHold` |
| `DELETE /api/v1/admin/consultants/{consultantId}/payout-hold?reason=` | SuperAdmin | `reason` query parameter required (`400 VALIDATION_ERROR`). Returns `onHold: false`. Audited `ReleasePayoutHold` |
| `POST /api/v1/admin/consultants/{consultantId}/ledger-adjustments` | SuperAdmin | `{ amount, reason }`: signed, non-zero, two decimals, at most 1 000 000 either way (`400 INVALID_AMOUNT`). Added to the available balance at once. `201` with the ledger entry. Audited `AddLedgerAdjustment` |
| `GET /api/v1/admin/payouts?status=&consultantUserId=&from=&to=&pageNumber=&pageSize=` | SuperAdmin | Paged, newest first: `{ id, consultantUserId, consultantName, periodStartUtc, periodEndUtc, amount, currency, status, method, accountMaskedSuffix, gatewayProvider, gatewayPayoutId, failureCode, createdAtUtc, paidAtUtc, failedAtUtc, resolvedByUserId, resolutionReason }`. `status=Failed` and `RequiresManualReview` list the payouts that need attention |
| `POST /api/v1/admin/payouts/{payoutId}/resolve` | SuperAdmin | `{ outcome: "Paid" \| "Failed", gatewayReference?, reason }` after checking the provider. `Paid` keeps the balance claimed (and stores the reference); `Failed` returns the money to the balance. Audited `ResolvePayout`. `404 PAYOUT_NOT_FOUND`, `409 PAYOUT_NOT_RESOLVABLE` (not in `RequiresManualReview`) |
| `GET /api/v1/admin/reports/commission?from=&to=&groupBy=month\|consultant&pageNumber=&pageSize=` | SuperAdmin | `{ fromUtc, toUtc, groupBy, currency, totalCommission, rows: { items: [{ key, label, consultationsPaid, gross, refunded, commission }] } }` from ledger entries created in the range; `commission` is net of refunds; month keys are UTC `yyyy-MM`, consultant keys the user id. `400 INVALID_DATE_RANGE` (both required, at most 366 days, `groupBy` month or consultant) |
| `GET /api/v1/admin/reports/payouts?from=&to=` | SuperAdmin | `{ fromUtc, toUtc, currency, byStatus: [{ status, count, amount }] }` for payouts created in the range (every status listed). `400 INVALID_DATE_RANGE` |
| `GET /api/v1/admin/reports/consultant-balances?pageNumber=&pageSize=` | SuperAdmin | Consultants with a non-zero balance, largest available first: `{ consultantUserId, consultantName, currency, pendingAmount, availableAmount, onPayoutHold, hasPayoutAccount, payoutAccountUsableFromUtc, commissionPercent }` |
| `GET /api/v1/consultants/me/earnings?pageNumber=&pageSize=` | Consultant | `{ currency, pendingAmount, availableAmount, onPayoutHold, commissionPercent, minimumPayoutAmount, nextPayoutRunAtUtc, entries }`; `entries` is a page of `{ id, entryType, amount, commissionPercent, consultationId, paymentId, payoutId, state, availableAtUtc, createdAtUtc, reason }`, newest first. `availableAmount` may be negative after a refund that followed a payout |
| `GET /api/v1/consultants/me/statements?pageNumber=&pageSize=` | Consultant | Weekly statements, newest first: `{ id, weekStartUtc, weekEndUtc, consultationsPaid, gross, commission, refunds, adjustments, net, currency, payoutId, payoutAmount, payoutStatus }` |
| `GET /api/v1/consultants/me/statements/{statementId}/print?columns=` | Consultant | `PrintableDocument` (`documentType` `ConsultantStatement`, thermal layout for 24 to 64 columns): summary and one line per consultation id with gross, commission and refund; never patient names. `404 STATEMENT_NOT_FOUND` for another consultant's statement |
| `GET /api/v1/consultants/me/statements/{statementId}/print.pdf` | Consultant | The same statement as a PDF |
| `GET /api/v1/consultants/me/payout-account` | Consultant | `{ method, holderName, bankName, maskedSuffix, changedAtUtc, usableFromUtc }`; only the last 4 characters of the number. `404 PAYOUT_ACCOUNT_NOT_FOUND` |
| `PUT /api/v1/consultants/me/payout-account` | Consultant | `{ method: "BankAccount" \| "MobileWallet", holderName, accountNumber, bankName? }`: bank name required for a bank account; the number is 6 to 64 letters, digits, `-` or `+` (a wallet number 7 to 15 digits). Stored encrypted. A change restarts the 48-hour payout hold (`usableFromUtc`), is audited (masked values only) and notifies the consultant (`PAYOUT_ACCOUNT_CHANGED`); saving the same account again changes nothing. Allowed while the tenant's module is read-only |

Weekly run (no route): Sunday 06:00 Cairo time (settings), for the local week that just ended. It releases earnings whose hold ended (`Payouts:HoldDays` after completion or a cancellation without a refund), writes the statements, and pays each consultant whose available balance reaches `Payouts:MinimumAmount` and whose payout account is past its change hold and not on hold. The consultant receives `PAYOUT_PAID` or `PAYOUT_FAILED` (the money returns to the balance). A payout with an unknown outcome waits in `RequiresManualReview` and is never retried automatically. Outside Development payouts stay disabled until a payout provider is integrated: statements are still written and balances wait.

Compatibility: the consultant `subscription` route, provisioning fields and listing filter stay as deprecated adapters (section 3.2); the public consultant listing uses its own shape (section 3.5); consultants receive `403 CONSULTANT_SUSPENDED` instead of `SUBSCRIPTION_INACTIVE`; `SUBSCRIPTION_UPDATED` is no longer sent to consultants (`CONSULTANT_STATUS_UPDATED` replaces it).

---

### 3.13 Registered Devices, Branch Sessions and the Branch Activity Report (task 13)

Behavior: `docs/Architecture.md` section 2.1f. Routes are shown in `/api/v1` form (the unversioned alias also works). Changes honor `Idempotency-Key` except where noted. List routes take optional `pageNumber` and `pageSize` (defaults 1 and 20).

| Route | Who | Notes |
|---|---|---|
| `POST /api/v1/tenant/devices` | TenantAdmin | `{ name, branchId, kind? }` (an active branch of the caller's tenant: `404 BRANCH_NOT_FOUND` otherwise; `kind` is `Workstation` (default) or `QueueDisplay`, task 15b). `201` with `{ device, deviceKey }`; the key (`erpdev_...`) is shown once, only its hash is stored. No idempotency (the response carries a secret). Audited |
| `GET /api/v1/tenant/devices?branchId&status&kind` | TenantAdmin | Paged `DeviceResponse`: `id, name, branchId, branchName, keyPrefix, status, registeredByUserId, registeredAtUtc, lastSeenAtUtc, revokedAtUtc, revokeReason, kind`. Never the key |
| `GET /api/v1/hospital-bookings/queue-display/device?departmentId` | A `QueueDisplay` device (header `X-Display-Key: <key>`, no bearer token) | The queue display feed (section 3.16) of the device's own branch; rate-limited per client address (`429`). `401 DISPLAY_KEY_INVALID` for a missing, wrong, rotated or revoked key or a workstation key; `403 MODULE_NOT_ENABLED` when the tenant never subscribed to HospitalBookings. The display key works nowhere else (every other route and both hubs answer `401`), and a login that sends it as `deviceKey` gets `403 DEVICE_NOT_FOR_SIGN_IN` (task 15b) |
| `PATCH /api/v1/tenant/devices/{deviceId}` | TenantAdmin | `{ name?, branchId? }` (at least one). Audited. `404 DEVICE_NOT_FOUND` (also for another tenant's device), `403 DEVICE_REVOKED` |
| `POST /api/v1/tenant/devices/{deviceId}/rotate-key` | TenantAdmin | New key returned once, old key stops working at once. No idempotency. Audited |
| `POST /api/v1/tenant/devices/{deviceId}/revoke` | TenantAdmin | `{ reason }` (required). Ends the device's open sessions (refresh tokens revoked, hub connections closed). Audited |
| `POST /api/v1/core/auth/select-branch` | Tenant staff | `{ branchId }` starts the branch session of staff who signed in without one, or switches branch on an unregistered device. Returns `{ token, accessToken, accessTokenExpiresAtUtc, branchId, branchName, sessionId }`; the previous access token fails with `401 SESSION_REVOKED`. `404 BRANCH_NOT_FOUND` (not an active branch of the caller's tenant), `409 BRANCH_SWITCH_NOT_ALLOWED` (registered device), `403 FORBIDDEN` (not tenant staff). No idempotency (returns a token) |
| `GET /api/v1/core/me/sessions?includeEnded` | Authenticated | The caller's sessions, newest first (open only unless `includeEnded=true`): `id, branchId, branchName, deviceId, deviceName, branchSource, signedInAtUtc, lastSeenAtUtc, signedOutAtUtc, endReason, isOpen, isCurrent` |
| `POST /api/v1/core/me/sessions/{sessionId}/sign-out` | Authenticated | Signs one of the caller's own sessions out (`RemoteSignOut`, or `SignOut` for the current one); revokes its refresh tokens and closes its hub connections. `404 SESSION_NOT_FOUND` for anyone else's session. Signing out an ended session changes nothing |
| `GET /api/v1/tenant/staff/{userId}/sessions?includeEnded` | TenantAdmin | Sessions of a Doctor, Reception, Nurse or TenantAdmin of the caller's tenant; `404 USER_NOT_FOUND` for anyone else |
| `POST /api/v1/tenant/staff/{userId}/sessions/{sessionId}/sign-out` | TenantAdmin | Same effect as above for a staff member's session; audited (`SignOutStaffSession`). `404 SESSION_NOT_FOUND` |
| `GET /api/v1/tenant/reports/branch-activity?from&to&branchId` | TenantAdmin | `from` and `to` required, at most 366 days (`400 INVALID_DATE_RANGE`). `{ fromUtc, toUtc, rows }` with paged rows `branchId, branchName, userId, fullName, role, sessions, openSessions, firstSignInAtUtc, lastSignOutAtUtc, signedInSeconds` (clipped to the range; `branchId` null means no branch). `404 BRANCH_NOT_FOUND` for another tenant's branch |

SuperAdmin never reaches these tenant routes. Compatibility: login without `deviceKey` or `branchId` behaves as before (the response only gains fields); access tokens issued before this release carry no `sid` and work until they expire.

### 3.14 Push Tokens, Notification Preferences, Templates and Delivery Counts (task 13)

Behavior: `docs/Architecture.md` section 7.1. External channels carry no clinical data; the in-app inbox (section 3.x `/api/core/notifications`) and SignalR are unchanged.

| Route | Who | Notes |
|---|---|---|
| `POST /api/v1/core/me/push-tokens` | Authenticated | `{ platform: "Android" \| "iOS" \| "Web", token, appVersion? }`; upserts by token (a token that belonged to another user moves to the caller). `400 PUSH_TOKEN_INVALID` for a token shorter than 16 characters or with whitespace. Returns `{ id, platform, appVersion, lastSeenAtUtc }` |
| `DELETE /api/v1/core/me/push-tokens/{tokenId}` | Authenticated | Removes one of the caller's tokens; `404 PUSH_TOKEN_NOT_FOUND` for anyone else's |
| `GET /api/v1/core/me/notification-preferences` | Authenticated | `{ preferredLocale, categories: [{ category, mandatory, channels: [{ channel, enabled, providerAvailable }] }] }` for Push, Sms, Email and WhatsApp |
| `PUT /api/v1/core/me/notification-preferences` | Authenticated | `{ preferredLocale?: "ar" \| "en", preferences?: [{ category, channel, enabled }] }`; answers the same shape. `400 VALIDATION_ERROR` for an unknown category or the `InApp` channel, or for switching push or email off in a mandatory category |
| `GET /api/v1/admin/notifications/templates?notificationType&channel&locale&includeHistory` | SuperAdmin | Paged `{ id, notificationType, channel, locale, version, subject, body, isActive, createdAtUtc }` for Email, Sms and WhatsApp (type `DEFAULT` is the fallback text) |
| `POST /api/v1/admin/notifications/templates` | SuperAdmin | `{ notificationType, channel, locale, subject?, body }` adds the first template for a type, channel and language; `409 DUPLICATE_RESOURCE` when an active one exists. Audited |
| `PUT /api/v1/admin/notifications/templates/{templateId}` | SuperAdmin | `{ subject?, body }` publishes a new version (the response) and deactivates the previous; only the placeholders `{{fullName}}` and `{{appName}}` are accepted (`400 VALIDATION_ERROR`); `subject` only for email. `404 NOTIFICATION_TEMPLATE_NOT_FOUND`. Audited |
| `GET /api/v1/admin/notifications/deliveries/summary?from&to` | SuperAdmin | Counts per channel and status (`Queued`, `Sending`, `Sent`, `Failed`, `Skipped`) and each channel's provider (`Fcm`, `Smtp`, `Development`, `Disabled`); default last 7 days; no recipients and no content |

`POST /api/v1/core/auth/logout` accepts `pushToken` to remove the device's push token on sign-out. Push messages carry the generic title `New notification` plus `type` and `notificationId` in the data payload; the app reads the details with `GET /api/v1/core/notifications`.

### 3.15 Reporting Engine (`/api/reports`, task 14)

Behavior, report catalog and measure definitions: `docs/Architecture.md` section 4.5. Policy `ReportsRead` (`SuperAdmin`, `TenantAdmin`, `Reception`, `Doctor`); each report also lists the roles that may run it and the scope each gets, checked on every call (`403 FORBIDDEN` for another role, `403 MODULE_NOT_ENABLED` when the tenant never subscribed to the report's module, `404 REPORT_NOT_FOUND` for an unknown key). The group is not module-gated as a whole: a read-only module keeps its reports. Changes honor `Idempotency-Key`; runs and drill-downs are `POST` reads and honor it as well.

**Query** (body of `run`, `drill-down`, and `query` of saved reports and exports):

```json
{
  "from": "2026-12-01T00:00:00Z", "to": "2027-01-01T00:00:00Z",
  "relativePeriod": null,
  "filters": { "branchId": "8c5c...", "status": "Completed" },
  "groupBy": ["department", "month"],
  "measures": ["bookings", "noShowRatePercent"],
  "compareTo": "PreviousPeriod",
  "sortBy": "bookings", "sortDescending": true
}
```

- Give `from` and `to` (to after from, at most the report's `maxRangeDays`, else `400 INVALID_DATE_RANGE`) or a `relativePeriod` (`Today`, `Yesterday`, `Last7Days`, `Last30Days`, `ThisWeek`, `LastWeek`, `ThisMonth`, `LastMonth`, `ThisYear`), never both (`400 VALIDATION_ERROR`). Relative periods and time buckets use the catalog's `timeZone` (`Africa/Cairo`); reports with `alignment` `Day` or `Month` widen the range to whole local days or calendar months, and the response shows the range used (`fromUtc`, `toUtc`, end exclusive).
- `groupBy` takes the report's dimension keys (at most `maxDimensions`, one time grain at most, `requiredDimensions` included; default `defaultGroupBy`; `[]` gives totals only). `measures` defaults to `defaultMeasures`. Filters take the report's filter keys (`Guid`, `Text`, or `Choice` from the listed values). `compareTo` (`PreviousPeriod` or `SamePeriodLastYear`) needs `supportsComparison` and no time grain. Anything else is `400 REPORT_QUERY_INVALID`.

| Route | Who | Notes |
|---|---|---|
| `GET /api/v1/reports/catalog` | ReportsRead | `{ timeZone, currency, minimumGroupSize, relativePeriods, reports: [{ key, module, title, description, scope, privacyClass, dimensions: [{ key, label, isTime }], measures: [{ key, label, kind, additive, definition }], filters: [{ key, label, type, choices }], defaultGroupBy, defaultMeasures, requiredDimensions, maxDimensions, maxRangeDays, alignment, supportsComparison, supportsDrillDown, dateBasis }] }`: the reports the caller may run |
| `POST /api/v1/reports/{reportKey}/run` | Per report | The query plus `pageNumber`, `pageSize` (1 to 100, default 20). `{ reportKey, title, privacyClass, fromUtc, toUtc, timeZone, compareTo, compareFromUtc, compareToUtc, dimensions: [{ key, label, kind }], measures: [{ key, label, kind, definition }], totals: [..], previousTotals, totalsCoverShownGroupsOnly, minimumGroupSize, suppressedGroups, currency, generatedAtUtc, rows: { items: [{ keys, labels, values, previousValues }], totalCount, pageNumber, pageSize } }`. `values` follow `measures` in order; `keys` and `labels` follow `dimensions` (a null key is "none", for example no branch). Totals come from the database (for clinical aggregates, the sum of the shown groups) |
| `POST /api/v1/reports/{reportKey}/drill-down` | Per report | The query plus `groupKeys` (one per `groupBy` entry, null allowed) and paging: `{ reportKey, fromUtc, toUtc, columns: [{ key, label }], rows: { items: [[..values in column order]], totalCount, ... } }`, newest first. No patient identifiers or clinical fields; research and clinical aggregate reports answer `400 REPORT_QUERY_INVALID` |
| `POST /api/v1/reports/{reportKey}/exports` | Per report | `{ query, format: "Csv" \| "Xlsx" \| "Pdf" }` validates the query and answers `202` with `{ id, reportKey, format, status: "Queued", rowCount, sizeBytes, failureCode, scheduleId, createdAtUtc, completedAtUtc, expiresAtUtc }`. At most 10 queued or running per user (`429 TOO_MANY_REQUESTS`). The worker runs the report as the requester (access re-checked); more rows than `Reporting:MaxExportRows` (PDF: `Reporting:MaxPdfRows`) end as `Failed` with `failureCode` `EXPORT_TOO_LARGE`. Audited when produced |
| `GET /api/v1/reports/exports` | ReportsRead | The caller's own exports (manual and scheduled), newest first, paged |
| `GET /api/v1/reports/exports/{exportId}` | Requester | Status; `404 REPORT_EXPORT_NOT_FOUND` for anyone else's export |
| `GET /api/v1/reports/exports/{exportId}/download` | Requester | `{ url, method, expiresAtUtc, fileName, contentType, sizeBytes }`: a signed link valid `Reporting:DownloadLinkMinutes` (5); download it without the bearer token. `409 REPORT_EXPORT_NOT_READY` unless `Ready` (also after `Reporting:ExportRetentionDays`, 7, when the file is deleted), `503 STORAGE_UNAVAILABLE` |
| `GET /api/v1/reports/saved` | ReportsRead | Paged `{ id, reportKey, name, query, sharedWithRoles, ownerUserId, isOwner, createdAtUtc, updatedAtUtc }`: the caller's own and those shared with the caller's role in the caller's tenant |
| `GET /api/v1/reports/saved/{savedReportId}` | Owner or shared role | `404 SAVED_REPORT_NOT_FOUND` otherwise |
| `POST /api/v1/reports/saved` | Per report | `{ reportKey, name, query, sharedWithRoles? }` (`TenantAdmin`, `Reception`, `Doctor`, `Nurse`; tenant reports only). The query is validated and the owner must be allowed to run the report. `201`. Audited |
| `PUT /api/v1/reports/saved/{savedReportId}` | Owner | Same body; the report key cannot change (`400 REPORT_QUERY_INVALID`). Audited. `404 SAVED_REPORT_NOT_FOUND` for anyone else |
| `DELETE /api/v1/reports/saved/{savedReportId}` | Owner | Soft delete, with its schedules. `204`. Audited |
| `GET /api/v1/reports/schedules` | ReportsRead | The caller's schedules, by next run |
| `POST /api/v1/reports/schedules` | Saved report owner | `{ savedReportId, frequency: "Daily" \| "Weekly" \| "Monthly", localTime: "HH:mm", dayOfWeek? (weekly, 0 = Sunday to 6), dayOfMonth? (monthly, 1 to 28), format, recipientUserIds (1 to 20) }`. The saved query needs a `relativePeriod` (`400 REPORT_QUERY_INVALID`); every recipient must be an active user of the owner's tenant (another SuperAdmin for platform reports) whose role may run the report (`400 REPORT_RECIPIENT_NOT_ALLOWED`). `201` with `{ id, savedReportId, frequency, localTime, timeZone, dayOfWeek, dayOfMonth, format, recipientUserIds, nextRunAtUtc, lastRunAtUtc, isActive, deactivationReason }`. Audited |
| `PUT /api/v1/reports/schedules/{scheduleId}` | Owner | Same body plus `isActive`; the saved report cannot change. Audited. `404 REPORT_SCHEDULE_NOT_FOUND` |
| `DELETE /api/v1/reports/schedules/{scheduleId}` | Owner | Soft delete. `204`. Audited |

At each scheduled time every recipient gets an export computed with their own access and a `REPORT_READY` notification (`metadataJson: { exportId, reportKey }`; push and email carry the generic template only, never report data). A schedule whose saved report was deleted, or whose owner lost access, is deactivated (`isActive: false`, `deactivationReason`). Compatibility: the task 10 to 13 report routes are unchanged; `GET /api/v1/hospital-bookings/analytics/research` keeps its shape but widens the range to whole UTC days, hides complementary cells and computes diagnosis percentages over the shown groups (V-15). Task 26 (M-04, differencing): range figures (totals, booking types, completed visits) are `null` when any day of the range has a non-empty cell below 5 patients; a specialty or status with such a day is left out; the diagnosis list is empty when any diagnosis has such a day. The engine report `hospital.research` is month-aligned (no `day` grain, `400 REPORT_QUERY_INVALID`): a group with any month below 5 patients is hidden, and the total is `null` when any month is small or a group was hidden for that reason.

### 3.16 Front Desk Basics and Patient Experience (task 15)

All routes are under `/api/v1` (the unversioned alias works too). List routes take optional `pageNumber` and `pageSize` (default 20). Behavior: `docs/Architecture.md` sections 2.1g, 6.6 and 8.2.

**Header profile and letterhead (Core)**

| Route | Who | Notes |
|---|---|---|
| `GET /core/me` | Any signed-in user | `{ userId, fullName, email, role, preferredLocale, patientId, tenantId, tenantName, branchId, branchName, sessionId, deviceId, branchSelectionRequired, photoFileId, photoUrl, photoUrlExpiresAtUtc }`. The branch is the current session's (task 13) |
| `POST /core/me/photo/uploads` | Tenant staff, patients | `{ fileName, contentType: "image/...", sizeBytes }` returns the signed upload ticket (`201`); other roles `400 PHOTO_NOT_SUPPORTED` |
| `POST /core/me/photo/{fileId}/confirm`, `DELETE /core/me/photo` | Same | Confirm makes it the photo (audited); the link appears once the media worker marks it Ready |
| `GET /tenant/branding` | Tenant staff | `TenantLetterhead`: `displayName`, `legalName`, `address`, `phone`, `email`, `taxRegistrationNumber`, `commercialRegistrationNumber`, `footerText`, `logoFileId`, `logoUrl` (5 minutes), `isConfigured` |
| `PUT /tenant/branding` | TenantAdmin | Same text fields; audited |
| `POST /tenant/branding/logo/uploads`, `POST /tenant/branding/logo/{fileId}/confirm` | TenantAdmin | Logo image in the tenant's storage partition; audited |

Receipts and queue tickets of a tenant with a letterhead (`isConfigured`) print its name, address, phone, registration numbers and footer, and their JSON carries `letterhead` (with `logoUrl`); the PDF stays text only.

**Patient registry (Core)**

| Route | Who | Notes |
|---|---|---|
| `POST /tenant/patients` | TenantAdmin, Reception | Registers a patient without an app account: `{ id?, fullName, phoneNumber, nationalId? (14 digits, must match dateOfBirth), passportNumber?, nationality?, dateOfBirth, gender, healthDataConsent: { documentVersionId, paperReference? , signedFormFileId?, id? }, historySharingConsent?, email?, emergencyContactName?, emergencyContactPhone?, preferredLocale?, confirmNotDuplicate }`. An Egyptian sends `nationalId`; a foreign patient sends `passportNumber` with `nationality` (ISO alpha-2, not `EG`) instead (task 15b). `201 { patient, created: true }`; the same document and birth date of an existing patient links it instead (`200`, `linkedExisting: true`). Errors: `NATIONAL_ID_INVALID`, `NATIONAL_ID_ALREADY_EXISTS`, `PASSPORT_ALREADY_EXISTS`, `IDENTITY_DOCUMENT_REQUIRED` (an adult with neither; a child is registered as a dependent, below), `VALIDATION_ERROR` (both documents, or `EG` with a passport), `PHONE_ALREADY_EXISTS`, `EMAIL_ALREADY_EXISTS`, `POSSIBLE_DUPLICATE_PATIENT` (`errors.candidatePatientIds`), `DUPLICATE_RESOURCE`, `FILE_NOT_FOUND`, `LEGAL_DOCUMENT_NOT_FOUND` (the version must be the published health-data consent text). The account cannot sign in |
| `GET /tenant/patients/search?q=&nationality=` | Tenant staff (rate-limited per user, `429 TOO_MANY_REQUESTS`) | With `nationality`: an exact passport number of that nationality. Otherwise 14 digits: national id; `+` or 10 to 13 digits: phone; up to 9 digits: the tenant's file number; otherwise a name among the tenant's patients. A national id or passport match also lists that patient's dependents. Returns `PatientRegistryCard { patientId, fullName, fileNumber, phone (masked unless the tenant has a file; null for a dependent without a phone), maskedNationalId (null without one), dateOfBirth, gender, knownToTenant, hasAppAccount, registeredByThisTenant, mergedIntoPatientId, nationality, maskedPassportNumber, guardianPatientIds }`. Audited, never clinical data |
| `POST /tenant/patients/{guardianPatientId}/dependents` | TenantAdmin, Reception | Family link (task 15b) after the desk checked the papers: `{ relationship: "Parent" \| "LegalGuardian", dependentPatientId? , newDependent?: { id?, fullName, dateOfBirth, gender, healthDataConsent, historySharingConsent?, nationalId?, passportNumber?, nationality?, confirmNotDuplicate }, id? }` (exactly one of `dependentPatientId`, a patient of the tenant, or `newDependent`). `201 DependentLinkResponse { id, guardianPatientId, dependentPatientId, relationship, verifiedByDesk, verifiedAtUtc, endedAtUtc, endReason, dependent: card }`. The guardian must be a patient of the tenant (`404 PATIENT_NOT_FOUND`) aged 18 or more; a `Parent` link needs a dependent under 18; a dependent without a document must be under 18 (`400 IDENTITY_DOCUMENT_REQUIRED`); `409 GUARDIANSHIP_NOT_ELIGIBLE`, `409 DEPENDENT_ALREADY_LINKED`, `409 POSSIBLE_DUPLICATE_PATIENT` (same name and birth date at the tenant or among the guardian's dependents). A new dependent has no phone or email and cannot sign in. Audited `LinkDependent` |
| `GET /tenant/patients/{guardianPatientId}/dependents` | Tenant staff | The guardian's open links with each dependent's card; `404 PATIENT_NOT_FOUND` when the tenant has no file for the guardian |
| `POST /tenant/patients/{guardianPatientId}/dependents/{dependentPatientId}/end` | TenantAdmin, Reception | `{ reason }`. Ends the link (kept for history), the guardian loses access at once; `404 DEPENDENT_LINK_NOT_FOUND`. Audited `EndDependentLink` |
| `GET /tenant/patients/{patientId}` | Tenant staff | The card of a patient the tenant has a file for; otherwise `404 PATIENT_NOT_FOUND` |
| `GET /tenant/patients/duplicates` | TenantAdmin, Reception | `{ matchReason: "NameAndDateOfBirth", patients: [card] }` groups |
| `POST /tenant/patients/{targetPatientId}/merge` | TenantAdmin, Reception | `{ sourcePatientId, reason }`. The source must be desk-registered by this tenant, without an app account and unknown to other tenants (`409 PATIENT_MERGE_NOT_ALLOWED`); `409 PATIENT_ALREADY_MERGED`. The tenant's bookings and visits of the source move to the target |
| `GET /tenant/patient-merges`, `POST /tenant/patient-merges/{mergeId}/undo` | List: TenantAdmin, Reception; undo: TenantAdmin | Undo `{ reason }` moves exactly the moved records back; `404 PATIENT_MERGE_NOT_FOUND` |

The desk consent routes (section 3.9) also accept a patient the tenant has a file for.

The guardian acts for a dependent from the patient app with `dependentPatientId` on `POST /hospital-bookings/schedules/slots/{slotId}/hold` (query), `POST /hospital-bookings/bookings/online` (body), `GET /hospital-bookings/bookings` and `GET /hospital-bookings/patients/me/visits` (query); the booking detail, cancel, confirm-attendance, check-in code, feedback, ticket, receipt and visit print accept the guardian like the patient. `GET /core/patients/me/dependents` lists the guardian's dependents and `POST /core/patients/me/dependents` adds a new child from the app (section 3.3, task 16b). Every action and read for a dependent is audited; anyone else gets `403 DEPENDENT_NOT_LINKED` (or `403 FORBIDDEN` on a booking). Every guardian with an open link receives the dependent's booking notifications (confirmation, reminder with its confirm and cancel links, reschedule, swap, cancellation including system cancellations, no-show, waitlist offer, feedback request, booking refund) in the guardian's own inbox and channels, with the child's first name in the in-app message only and `dependentPatientId` in `metadataJson` (task 16b); a link ended at the desk stops them at once.

**Schedule rules, follow-up (HospitalBookings)**

| Route | Who | Notes |
|---|---|---|
| `GET/PUT /hospital-bookings/doctors/{doctorUserId}/working-hours` | Read: tenant staff (`?hospitalCenterId=`); write: TenantAdmin, Reception, the doctor for themselves | `{ hospitalCenterId, days: [{ dayOfWeek, start: "HH:mm", end }] }` in `HospitalBookings:TimeZone`; replaces the set; an empty list removes the restriction |
| `GET /hospital-bookings/schedule-blocks` | Tenant staff | Filters `hospitalCenterId`, `doctorUserId`, `from`, `to` |
| `POST /hospital-bookings/schedule-blocks` | TenantAdmin, Reception, a doctor (own vacation only) | `{ kind: "Vacation" \| "Holiday", startUtc, endUtc, reason, doctorUserId? (vacation), hospitalCenterId? (holiday of one branch) }`. `201 { block, withdrawnSlotIds, affectedBookingIds }`: free slots inside are withdrawn, bookings are kept and the desk and doctor get `SCHEDULE_BLOCK_CONFLICT` |
| `DELETE /hospital-bookings/schedule-blocks/{blockId}` | Same | `204`; `404 SCHEDULE_BLOCK_NOT_FOUND` |
| `GET/PUT /hospital-bookings/doctors/{doctorUserId}/follow-up-policy` | Read: tenant staff; write: TenantAdmin | `{ freeFollowUpDays: 0..90 }`, audited |
| `GET /hospital-bookings/patients/{patientId}/follow-up-eligibility?doctorUserId=&at=` | TenantAdmin, Reception | `{ eligible, windowDays, originalBookingId, windowEndsAtUtc }` |
| `GET /hospital-bookings/patients/me/follow-up-eligibility?hospitalCenterId=&doctorUserId=&at=` | Patient | Same shape |

Slot creation answers `409 SLOT_BLOCKED` or `409 SLOT_OUTSIDE_WORKING_HOURS`. Walk-in (`useFreeFollowUp`, `provisionalReceiptReference`) and online booking (`useFreeFollowUp`) requests gained fields; a free follow-up answers `paymentMethod: "FreeFollowUp"`, `paidAmount: 0`, or `409 FOLLOW_UP_NOT_ELIGIBLE`. Booking responses and the bookings feed gained `receiptNumber`, `provisionalReceiptReference`, `calledInAtUtc`, `attendanceConfirmedAtUtc`, `isFreeFollowUp`, `followUpOfBookingId` and `cashDrawerShiftId`; the receipt's `documentNumber` is the receipt number (`R-00000001`, per branch, gapless) for bookings paid since task 15.

**Cash drawer (HospitalBookings)**

| Route | Who | Notes |
|---|---|---|
| `POST /hospital-bookings/cash-drawer/shifts` | TenantAdmin, Reception | `{ id?, hospitalCenterId, openingBalance, openedOnDeviceAtUtc? }` (client id; works in a sync batch). `201 CashDrawerShiftReport`. `409 CASH_DRAWER_SHIFT_ALREADY_OPEN` |
| `GET /hospital-bookings/cash-drawer/shifts/current?hospitalCenterId=` | TenantAdmin, Reception | The caller's open drawer with running totals |
| `POST /hospital-bookings/cash-drawer/shifts/{shiftId}/close` | The cashier (Reception) or the TenantAdmin | `{ countedCash, notes? }`; a variance needs `notes` (`400 VALIDATION_ERROR`); `409 CASH_DRAWER_SHIFT_CLOSED`, `409 CONCURRENCY_CONFLICT`. Audited |
| `GET /hospital-bookings/cash-drawer/shifts`, `GET .../shifts/{shiftId}`, `GET .../shifts/{shiftId}/report.pdf` | SuperAdmin (read), TenantAdmin, Reception (own) | `CashDrawerShiftReport { shift, cashCollected, cashRefunded, nonCashCollected, expectedCash, collections: [{ paymentMethod, count, amount }], refunds, document }` |
| `GET /hospital-bookings/sync/cash-drawer-shifts` | TenantAdmin, Reception (own) | Change feed (section 3.8) |

**Queue, QR check-in, reminders, waitlist, feedback (HospitalBookings)**

| Route | Who | Notes |
|---|---|---|
| `POST /hospital-bookings/bookings/{id}/call-in` | Tenant staff (a doctor: own bookings) | Arrived patients only (`409 INVALID_STATUS_TRANSITION`) |
| `GET /hospital-bookings/queue-display?hospitalCenterId=&departmentId=` | Tenant staff | `{ hospitalCenterId, hospitalName, generatedAtUtc, departments: [{ departmentId, departmentName, roomNumber, nowServing: [{ queueNumber, doctorName, calledAtUtc }], waiting, waitingCount }] }`; queue numbers only. Poll it |
| `GET /hospital-bookings/queue-display/device?departmentId=` | A registered `QueueDisplay` device (header `X-Display-Key`, no user token; task 15b) | The same feed, always for the device's own branch; `401 DISPLAY_KEY_INVALID`. The waiting-room screen should use this route instead of a staff account (section 3.13) |
| `POST /hospital-bookings/bookings/{id}/check-in-token` | Patient (own booking, or a linked dependent's) | `{ bookingId, token, expiresAtUtc }`; from 2 hours before the start to the end (`409 CHECK_IN_NOT_AVAILABLE`); no `Idempotency-Key` |
| `POST /hospital-bookings/check-in/qr` | TenantAdmin, Reception (kiosk) | `{ token }`; `400 ACTION_TOKEN_INVALID`, another tenant `404 BOOKING_NOT_FOUND` |
| `POST /hospital-bookings/booking-links/confirm`, `.../cancel` | Anyone holding the reminder token (no sign-in, rate-limited) | `{ token, reason? }` returns `{ bookingNumber, scheduledStartUtc, status, attendanceConfirmed, refundEligible }`; cancel is the patient's cancellation (refundable only 24 hours or more ahead) |
| `POST /hospital-bookings/bookings/{id}/confirm-attendance` | Patient (own booking) | In-app confirmation |
| `POST /hospital-bookings/waitlist` | Patient | `{ hospitalCenterId, doctorUserId, date: "yyyy-MM-dd" }`; `409 WAITLIST_ALREADY_JOINED` |
| `GET /hospital-bookings/waitlist/me`, `DELETE /hospital-bookings/waitlist/{entryId}` | Patient | An `Offered` entry shows `offeredSlotId`, `offeredBookingId` and `offerExpiresAtUtc`: pay with `POST /hospital-bookings/bookings/online { scheduleSlotId }` to book it |
| `GET /hospital-bookings/waitlist?hospitalCenterId=` | Tenant staff (a doctor: own) | Waiting and offered entries with patient names |
| `POST /hospital-bookings/bookings/{id}/feedback` | Patient (own completed visit, 30 days, once) | `{ rating: 1..5, comment? }`; `409 FEEDBACK_NOT_ALLOWED`, `409 FEEDBACK_ALREADY_SUBMITTED` |
| `GET /hospital-bookings/feedback` | TenantAdmin | `{ id, hospitalCenterId, departmentId, departmentName, doctorUserId, doctorName, rating, comment, submittedAtUtc }`; never the patient or the booking |

New notification types (through `ReceiveNotification` and the task 13 channels): `BOOKING_REMINDER` (`metadataJson`: `bookingId`, `scheduledStartUtc`, `confirmToken`, `cancelToken`, `tokensExpireAtUtc`, `confirmUrl`, `cancelUrl`), `WAITLIST_SLOT_OFFERED`, `FEEDBACK_REQUESTED`, `SCHEDULE_BLOCK_CONFLICT`. New reports: `hospital.cash-drawer`, `hospital.feedback`; `hospital.wait-time` now ends the wait at the first call-in.

### 3.17 Price Lists, Chargeable Items and Running Bills (`/api/billing`, task 19)

The `Accounting` foundation (Architecture section 4.6). Every route is gated by the caller's `HospitalBookings` access (`403 MODULE_NOT_ENABLED`; while read-only, reads work and writes answer `403 SUBSCRIPTION_INACTIVE`). Tenant staff only, except the patient's own bill; `SuperAdmin` gets `403` everywhere. Another tenant's list, service, payer or encounter answers `404`. Every change honors `Idempotency-Key` and can run inside `POST /api/v1/sync/batch`; creates accept an optional client-generated `id` (`409 DUPLICATE_RESOURCE`). List routes take optional `pageNumber` (1) and `pageSize` (20, at most 100).

| Method and route | Roles | Notes |
|---|---|---|
| `GET /api/v1/billing/services` | `TenantStaff` | Catalog, paged; filters `serviceType`, `q` (code or name), `activeOnly`. Item: `id, serviceType, code, name, nameAr, unit, doctorUserId, departmentId, taxCategory, isActive, createdAt, updatedAt` |
| `POST /api/v1/billing/services` | `TenantAdmin` | `{ serviceType, code, name, unit, nameAr?, doctorUserId?, departmentId?, taxCategory?, id? }`. `serviceType`: `OutpatientExamination`, `InpatientAdmissionFee`, `InpatientStay`, `InpatientProcedure`, `InpatientMedication`, `Consumable`; `unit`: `PerVisit`, `PerDay`, `PerProcedure`, `PerUnit`, `PerDose`; code 1 to 50 letters, digits, `_`, `.`, `-` (stored upper-case, unique per tenant, `409 DUPLICATE_RESOURCE`); doctor and department qualifiers only for examinations (`400 VALIDATION_ERROR`), the doctor an active `Doctor` of the tenant (`404 DOCTOR_NOT_FOUND`). `201`; audited `CreateBillableService` |
| `PUT /api/v1/billing/services/{serviceId}` | `TenantAdmin` | `{ name, unit, isActive, nameAr?, taxCategory? }` (code, type and qualifiers never change); `404 BILLABLE_SERVICE_NOT_FOUND`; audited `UpdateBillableService` |
| `GET /api/v1/billing/payers`, `POST /api/v1/billing/payers`, `PUT /api/v1/billing/payers/{payerId}` | read `TenantStaff`, write `TenantAdmin` | `{ name, payerType: Insurance \| Corporate \| Government, isActive (PUT), id? (POST) }`; `404 PAYER_NOT_FOUND`; audited `CreatePayer`, `UpdatePayer`. Structure only (no coverage or claims yet) |
| `GET /api/v1/billing/price-lists` | `TenantStaff` | Paged; filters `kind`, `payerId`, `branchId`, `status`. Item: `id, name, kind, payerId, branchId, currency, isDefault, status, archivedAtUtc, createdAt, updatedAt` |
| `GET /api/v1/billing/price-lists/{priceListId}?at=` | `TenantStaff` | `{ priceList, atUtc, items: [{ id, priceListId, billableServiceId, serviceType, code, name, unit, unitPrice, validFromUtc, validToUtc, changedByUserId, changeReason }] }`: the prices valid now or at `at`; `404 PRICE_LIST_NOT_FOUND` |
| `POST /api/v1/billing/price-lists` | `TenantAdmin` | `{ name, kind: SelfPay \| Payer, payerId? (required for Payer, refused for SelfPay), branchId?, isDefault, id? }`; currency is `Payments:Currency`; `isDefault` moves the default flag from the previous default list of the same scope (tenant, kind, payer, branch). `404 PAYER_NOT_FOUND`, `404 BRANCH_NOT_FOUND`; audited `CreatePriceList` |
| `POST /api/v1/billing/price-lists/{priceListId}/make-default` | `TenantAdmin` | Makes the list the default of its scope; audited `MakeDefaultPriceList` |
| `PUT /api/v1/billing/price-lists/{priceListId}/items/{serviceId}` | `TenantAdmin` | `{ unitPrice (0 to 10,000,000, 2 decimals), reason? }`: closes the current row and opens a new one from now; the same price again changes nothing. `400 INVALID_AMOUNT`, `404 PRICE_LIST_NOT_FOUND`, `404 BILLABLE_SERVICE_NOT_FOUND`, `409 INVALID_STATUS_TRANSITION` (archived list or inactive service), `409 CONCURRENCY_CONFLICT` (another edit of the list won); audited `ChangePrice` (old and new price, reason) |
| `POST /api/v1/billing/price-lists/{priceListId}/archive` | `TenantAdmin` | `{ reason }`; `409 PRICE_LIST_IN_USE` for the default list of its scope; audited `ArchivePriceList` |
| `GET /api/v1/billing/price-lists/{priceListId}/history?serviceId=` | `TenantAdmin` | Every price row of the service in the list, newest first |
| `GET /api/v1/billing/price-quote?serviceType=&code=&branchId=&doctorUserId=&departmentId=&payerId=` | `TenantStaff` | The price the system charges now: `{ priceListItemId, priceListId, billableServiceId, serviceType, code, name, unit, unitPrice, currency, isPayerPrice, payerId }`; `404 PRICE_NOT_SET`, `404 PAYER_NOT_FOUND`, `400 VALIDATION_ERROR` (unknown service type). Resolution: payer list of the branch, payer tenant-wide list, self-pay list of the branch, tenant-wide self-pay list; inside a list the most specific item (doctor and department, doctor, department, none) |
| `GET /api/v1/billing/running-bills/{encounterType}/{encounterId}` | `TenantAdmin`, `Reception` (`BillingDeskRead`) | `encounterType` `Outpatient` (booking id) or `Inpatient` (admission id). `{ encounterType, encounterId, patientId, currency, groups: [{ serviceType, itemized, count, quantity, total, lines }], chargesTotal, paidAtPointOfServiceTotal, onAccountTotal, depositsTotal, depositRefundsTotal, balance, unpricedCount, voidedCount }`; `InpatientProcedure` and `InpatientMedication` groups have `itemized: false` and no lines. Line: `chargeItemId, encounterType, encounterId, branchId, serviceType, serviceCode, description, quantity, unitPrice, listUnitPrice, amount, currency, priceSource, paymentMethod, settlementStatus, status (Active \| Voided), renderedAtUtc, voidReasonCode, voidedAtUtc`. Totals exclude voided lines; balance = on account - deposits + deposit refunds. `404 ENCOUNTER_NOT_FOUND` |
| `GET /api/v1/billing/me/running-bills/Outpatient/{bookingId}?dependentPatientId=` | `Patient` | The caller's own outpatient bill (a guardian: a dependent's with `dependentPatientId`, `403 DEPENDENT_NOT_LINKED`); every line itemized. An `Inpatient` encounter always answers `404 ENCOUNTER_NOT_FOUND` (no inpatient bill in the app) |
| `GET /api/v1/billing/patients/{patientId}/charges` | `TenantAdmin`, `Reception` | The patient's charge lines at the tenant, newest first, paged; filters `from`, `to` (`400 INVALID_DATE_RANGE` when reversed), `encounterType`, `status`; procedure and medicine lines have no `serviceCode` or `description` |
| `GET /api/v1/billing/sync/billable-services`, `/sync/price-lists`, `/sync/price-list-items` | `TenantStaff` | Change feeds (section 3.8 format, tenant scope) so an offline desk prices walk-ins: `{ serviceType, code, name, nameAr, unit, doctorUserId, departmentId, isActive }`, `{ name, kind, payerId, branchId, currency, isDefault, status }`, `{ priceListId, billableServiceId, unitPrice, validFromUtc, validToUtc }`; a closed price row arrives again with its `validToUtc`. `400 SYNC_CURSOR_INVALID` |

Changes to existing routes (additive): `POST /api/v1/hospital-bookings/schedules/slots` accepts a missing `consultationFee` (`409 PRICE_NOT_SET` when no list price applies); `POST /api/v1/hospital-bookings/bookings/walk-in` without `fee` takes the list price. New report `billing.charges` (TenantAdmin, financial; section 3.15). Price source values of charge lines: `PriceList`, `SlotFee`, `Override`, `Free`, `Unpriced` (null for items received in contract version 1). Since task 17 an `Inpatient` running bill also answers for an admission that has deposits but no charge yet.

### 3.18 Inpatient Core (`/api/inpatient`, task 17)

Architecture section 4.7. Every route is gated by the caller's `Inpatient` module (`403 MODULE_NOT_ENABLED`; while read-only, reads and the writes marked RO work, setup writes and new admissions answer `403 SUBSCRIPTION_INACTIVE`). Tenant staff only except the patient route; `SuperAdmin` gets `403` everywhere; another tenant's resource answers `404`. Every change honors `Idempotency-Key` and can run inside `POST /api/v1/sync/batch`; creates accept an optional client-generated `id` (`409 DUPLICATE_RESOURCE`). Enums: `WardType` (`General`, `Surgical`, `Medical`, `Pediatric`, `Maternity`, `IntensiveCare`, `Isolation`, `Emergency`, `Other`), `GenderPolicy` (`Mixed`, `Male`, `Female`), `BedStatus` (`Available`, `Reserved`, `Occupied`, `Cleaning`, `OutOfService`), `AdmissionType` (`Elective`, `Emergency`), `AdmissionRequestStatus` (`Pending`, `BedReserved`, `Admitted`, `Cancelled`, `Expired`), `AdmissionStatus` (`Admitted`, `DischargeOrdered`, `Discharged`, `Cancelled`), `DischargeType` (`Routine`, `TransferToOtherFacility`, `AgainstMedicalAdvice`, `Death`), `CareTeamRole` (`Attending`, `Consulting`, `PrimaryNurse`), `DepositMethod` (`Cash`, `Card`, `POS`, `BankTransfer`).

| Method and route | Roles | Notes |
|---|---|---|
| `GET /api/v1/inpatient/room-types`, `POST`, `PUT .../{roomTypeId}` | read `TenantStaff`; write `TenantAdmin` | `{ code, name, electiveDepositAmount?, id? }` / `{ name, electiveDepositAmount, isActive }`; code unique per tenant (the `InpatientStay` price code); `400 INVALID_AMOUNT`, `404 ROOM_TYPE_NOT_FOUND`; audited `ChangeInpatientSetup` |
| `GET /api/v1/inpatient/wards?branchId=`, `POST`, `PUT .../{wardId}` | read `TenantStaff`; write `TenantAdmin` | `{ branchId, code, name, wardType, genderPolicy, id? }`; `404 BRANCH_NOT_FOUND`, `404 WARD_NOT_FOUND` |
| `POST /api/v1/inpatient/wards/{wardId}/rooms` | `TenantAdmin` | `{ code, roomTypeId, id? }`; `404 WARD_NOT_FOUND`, `404 ROOM_TYPE_NOT_FOUND` |
| `POST /api/v1/inpatient/rooms/{roomId}/beds`, `PUT /api/v1/inpatient/beds/{bedId}` | `TenantAdmin` | `{ label, id? }` / `{ label, isActive }`; `404 ROOM_NOT_FOUND`, `404 BED_NOT_FOUND`, `409 BED_IN_USE` |
| `POST /api/v1/inpatient/beds/{bedId}/mark-clean`, `/out-of-service`, `/back-in-service` | `TenantAdmin`, `Reception`, `Nurse` | RO; `{ reason? }` (required for out of service); `409 INVALID_STATUS_TRANSITION`; audited `ChangeBedStatus` |
| `GET/PUT /api/v1/inpatient/settings` | read `TenantStaff`; write `TenantAdmin` | `{ censusLocalTime: "HH:mm", minimumChargedDays (0 to 30), requireElectiveDeposit }`; the response adds `timeZone`; audited |
| `POST /api/v1/inpatient/admission-requests` | `Doctor`, `Reception`, `TenantAdmin` | `{ patientId, branchId, attendingDoctorUserId, admissionType, sourceBookingId?, requestedWardType?, requestedRoomTypeId?, expectedAdmissionDate?, expectedLengthOfStayDays?, payerId?, clinicalReason?, provisionalDiagnosisCode?, id? }`; clinical fields only from a doctor (`403`), a doctor only from the own booking (`403`); `404 PATIENT_NOT_FOUND` also for a patient with no file and no current booking at the tenant (task 26, M-01), `BRANCH_NOT_FOUND`, `DOCTOR_NOT_FOUND`, `PAYER_NOT_FOUND`, `BOOKING_NOT_FOUND`, `ROOM_TYPE_NOT_FOUND`; `409 ADMISSION_SOURCE_INVALID` |
| `GET /api/v1/inpatient/admission-requests?branchId=&status=`, `GET .../{requestId}` | `TenantStaff` | Paged list without clinical fields; one request with `clinicalReason` and `provisionalDiagnosisCode` for the tenant's `Nurse` and, since task 26 (M-03), only for a `Doctor` who is the attending or requesting doctor or on the care team of the resulting admission (audited `ReadInpatientChart`); `404 ADMISSION_REQUEST_NOT_FOUND` |
| `POST /api/v1/inpatient/admission-requests/{requestId}/cancel` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | RO; `{ reason }`; `409 INVALID_STATUS_TRANSITION` |
| `POST /api/v1/inpatient/admissions` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | `{ bedId, admissionRequestId? or (patientId, attendingDoctorUserId, admissionType), expectedDischargeDate?, payerId?, overrideGenderPolicy, overrideReason?, initialDeposit?: { amount, method, provisionalReceiptReference? }, id? }`. `201` with the admission (and `initialDeposit` with its receipt number). `404 ADMISSION_REQUEST_NOT_FOUND`, `BED_NOT_FOUND`, `PATIENT_NOT_FOUND` (also a patient with no file and no current booking at the tenant, task 26), `DOCTOR_NOT_FOUND`, `PAYER_NOT_FOUND`; `409 BED_NOT_AVAILABLE`, `PATIENT_ALREADY_ADMITTED`, `WARD_GENDER_MISMATCH`, `ELECTIVE_DEPOSIT_REQUIRED` (message names the room type and minimum amount), `INVALID_STATUS_TRANSITION` (closed request); `403` when a clinician sends `initialDeposit` |
| `GET /api/v1/inpatient/admissions?branchId=&wardId=&status=&attendingDoctorUserId=`, `GET .../{admissionId}`, `GET .../{admissionId}/history` | `TenantStaff` | Admission: `id, admissionNumber, branchId, patientId, patientName, fileNumber, admissionRequestId, sourceBookingId, wardId, wardName, bedId, bedLabel, roomTypeCode, attendingDoctorUserId, attendingDoctorName, payerId, admissionType, status, admittedAtUtc, expectedDischargeDate, dischargeType, dischargeOrderedAtUtc, dischargedAtUtc, summaryPending, cancelReason, careTeam: [{ id, userId, name, role, addedAtUtc }]`; no clinical field. History: `action, actorUserId, actorRole, fromBedId, toBedId, reason, occurredAtUtc`; `404 ADMISSION_NOT_FOUND` |
| `POST /api/v1/inpatient/admissions/{admissionId}/transfer` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | RO; `{ toBedId, reason, overrideGenderPolicy?, id? }`; `409 TRANSFER_NOT_ALLOWED` (another branch), `BED_NOT_AVAILABLE`, `WARD_GENDER_MISMATCH`, `INVALID_STATUS_TRANSITION` |
| `PUT /api/v1/inpatient/admissions/{admissionId}/attending-doctor` | `TenantAdmin`, `Reception`, the attending doctor | RO; `{ doctorUserId, reason? }`; `404 DOCTOR_NOT_FOUND` |
| `POST /api/v1/inpatient/admissions/{admissionId}/care-team`, `DELETE .../care-team/{memberId}` | the attending doctor (doctors and nurses); `TenantAdmin`, `Reception` (nurses only) | RO; `{ userId, role: Consulting \| PrimaryNurse, id? }`; adding an open member again returns it; `404 DOCTOR_NOT_FOUND`, `400 NURSE_NOT_ELIGIBLE`, `404 CARE_TEAM_MEMBER_NOT_FOUND` |
| `POST /api/v1/inpatient/admissions/{admissionId}/discharge-order`, `DELETE .../discharge-order?reason=` | `Doctor` on the care team (attending or consulting) | RO; `{ dischargeType, summary: { primaryDiagnosisCode, summary, secondaryDiagnosisCodes?, dischargeMedications?: [{ name, dose?, frequency?, duration?, instructions? }], followUpInstructions? }, expectedDischargeDate? }`; `409 INVALID_STATUS_TRANSITION` |
| `GET /api/v1/inpatient/admissions/{admissionId}/discharge-summary` | `Doctor` on the care team; `Nurse` of the tenant; both only while the admission is open or closed within `Inpatient:ChartAccessDaysAfterDischarge` (task 26, L-01: the window now applies to doctors too) | Latest version; audited `ReadInpatientChart`; `404 DISCHARGE_SUMMARY_NOT_FOUND` |
| `POST /api/v1/inpatient/admissions/{admissionId}/discharge` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | RO; `{ dischargedAtUtc?, dischargeType? }` (without an order only `AgainstMedicalAdvice`, by a doctor or nurse, or `Death`, by a doctor). Task 26 (L-02): turning an ordered discharge into `AgainstMedicalAdvice` is a doctor or nurse only, and `Death` only a doctor of the care team; `409 INVALID_STATUS_TRANSITION`, `403` for the wrong role |
| `POST /api/v1/inpatient/admissions/{admissionId}/cancel` | `TenantAdmin`, `Reception` | RO; `{ reason }`; `409 ADMISSION_CANCEL_NOT_ALLOWED` |
| `POST /api/v1/inpatient/admissions/{admissionId}/deposits`, `GET .../deposits` | `TenantAdmin`, `Reception` | RO; `{ amount, method, provisionalReceiptReference?, id? }` → `{ id, admissionId, amount, currency, method, receiptNumber, provisionalReceiptReference, receivedByUserId, receivedAtUtc }`; the list adds refunds, totals and the balance; `400 INVALID_AMOUNT`, `409 INVALID_STATUS_TRANSITION` (cancelled admission) |
| `POST /api/v1/inpatient/admissions/{admissionId}/deposit-refunds` | `TenantAdmin`; `Reception` in the `ReceptionAllowed` refund mode | RO; `{ amount, method, reason, id?, overrideUnpaidCharges? }`; `409 DEPOSIT_REFUND_NOT_ALLOWED`, `DEPOSIT_REFUND_EXCEEDS_BALANCE`, `DEPOSIT_REFUND_UNPAID_CHARGES` (the refund would leave unpaid on-account charges of the running bill uncovered; the message gives the refundable amount); `overrideUnpaidCharges: true` is accepted from the `TenantAdmin` only (`403` otherwise) and audited with the reason |
| `GET /api/v1/inpatient/deposits/{depositId}/receipt`, `/receipt.pdf` | `TenantAdmin`, `Reception` | `PrintableDocument` (`DepositReceipt`) and PDF; `404 DEPOSIT_NOT_FOUND` |
| `GET /api/v1/inpatient/bed-board?branchId=` | `TenantStaff` | `{ branchId, today, pendingAdmissionRequests, wards: [{ wardId, code, name, wardType, genderPolicy, bedsByStatus, occupancyRate, expectedDischargesToday, beds: [{ bedId, label, roomId, roomCode, roomTypeCode, status, statusSinceUtc, admissionId, admissionNumber, patientName, fileNumber, admittedAtUtc, expectedDischargeDate, dischargeOrdered, attendingDoctorName }] }] }`; `404 BRANCH_NOT_FOUND` |
| `GET /api/v1/inpatient/patients/me/admissions?dependentPatientId=` | `Patient` | `[{ admissionId, status, branchId, branchName, wardName, admittedAtUtc, dischargedAtUtc, statusOnly, admissionNumber, dischargeSummary: { summary, dischargeMedications, followUpInstructions, writtenAtUtc } }]`; a guardian gets `statusOnly` rows (a minor's open and closed admissions, an adult dependent's closed ones only); this needs a desk-verified link (a child the guardian added in the app gets `403 DEPENDENT_NOT_LINKED` until a desk links it); `403 DEPENDENT_NOT_LINKED`, `400 INVALID_PATIENT_IDENTITY` |
| `GET /api/v1/inpatient/sync/beds`, `/sync/admissions` | `TenantStaff` | Change feeds (section 3.8 format, tenant scope): `{ roomId, wardId, label, status, statusChangedAtUtc, currentAdmissionId, isActive }`, `{ admissionNumber, branchId, patientId, currentWardId, currentBedId, attendingDoctorUserId, admissionType, status, admittedAtUtc, expectedDischargeDate, dischargedAtUtc }`; `400 SYNC_CURSOR_INVALID` |

Changes to existing routes (additive): `GET /api/v1/core/me` returns `modules: [{ name, access: Enabled | ReadOnly | NotEnabled }]` for the caller's tenant (empty without a tenant). Cash drawer shift reports (`/api/v1/hospital-bookings/cash-drawer/shifts/...`) add `deposits` and `depositRefunds` lines, and their cash totals include cash deposits and cash deposit refunds. `POST /api/v1/admin/tenants` accepts `Inpatient` in `enabledModulesJson` for hospitals together with `HospitalBookings`. New notification types (category `Inpatient`): `ADMISSION_REQUESTED`, `PATIENT_ADMITTED`, `DISCHARGE_ORDERED`, `PATIENT_DISCHARGED`, `DISCHARGE_SUMMARY_PENDING`.

### 3.19 Inpatient Clinical Chart (`/api/inpatient`, task 18)

Architecture section 4.8. Gated by `Inpatient`; every write below is RO (allowed while the module is read-only) and honors `Idempotency-Key` and `POST /api/v1/sync/batch`. Readers: `Doctor` on the admission's care team (`Attending`, `Consulting`) and every `Nurse` of the tenant, while the admission is open or closed within 30 days; `TenantAdmin`, `Reception`, `SuperAdmin` and patients get `403`; another tenant's admission `404 ADMISSION_NOT_FOUND`. New records need an open admission (`409 ADMISSION_NOT_OPEN`). Every list is audited `ReadInpatientChart`. Append-only records accept `id` (client id; a replay returns `200` with the stored record) and a correction `{ correctsRecordId, correctionKind: EnteredInError | Amended, correctionReason }` (`404 CLINICAL_RECORD_NOT_FOUND`); lists mark corrected records `superseded: true`. Enums: `SpO2Scale` (`Scale1`, `Scale2`), `Consciousness` (`Alert`, `NewConfusion`, `Voice`, `Pain`, `Unresponsive`), `EarlyWarningBand` (`Low`, `LowMedium`, `Medium`, `High`), `MedicationRoute` (`Oral`, `Intravenous`, `Intramuscular`, `Subcutaneous`, `Topical`, `Inhaled`, `Rectal`, `Sublingual`, `Other`), `MedicationScheduleType` (`Scheduled`, `Prn`, `Once`), `MedicationOrderStatus` (`Active`, `Discontinued`), `AdministrationOutcome` (`Given`, `Held`, `Refused`, `NotAvailable`), `DoseStatus` (`Upcoming`, `Due`, `Overdue`, `Given`, `Held`, `Refused`, `NotAvailable`), `ClinicalNoteKind` (`Nursing`, `DoctorProgress`), `WardTaskStatus` (`Open`, `Done`, `Cancelled`), `HandoverStatus` (`Draft`, `Given`, `Acknowledged`).

| Method and route (`/api/v1/inpatient/...`) | Writers | Request and response |
|---|---|---|
| `POST`, `GET admissions/{admissionId}/vitals` | `Nurse`; care-team `Doctor` | `{ respirationRate?, spO2?, spO2Scale?, onOxygen?, oxygenFlowLitresPerMinute?, oxygenDevice?, systolicPressure?, diastolicPressure?, pulse?, consciousness?, temperatureCelsius?, painScore?, bloodGlucose?, weightKg?, takenAtUtc?, recordedOnDeviceAtUtc?, correction fields, id? }` → `{ id, ..., earlyWarningScore, earlyWarningBand, anySingleParameterThree, scoringScheme, policyVersion, earlyWarningPolicyReviewed (false), notScoredReason (UnderMinimumAge, ExcludedByDoctor, IncompleteSet, EnteredInError), nextObservationDueAtUtc, alertId, superseded }` |
| `PUT admissions/{admissionId}/early-warning-exclusion` | attending `Doctor` | `{ reason? }` (null includes the admission again); `204`; audited |
| `GET admissions/{admissionId}/early-warning-alerts`; `POST .../early-warning-alerts/{alertId}/acknowledge` | acknowledge: care-team `Doctor` | `{ responseNote? }` → `{ id, admissionId, wardId, vitalSignsRecordId, band, score, openedAtUtc, acknowledgedAtUtc, acknowledgedByUserId, responseNote }`; `404 EARLY_WARNING_ALERT_NOT_FOUND`, `409 ALERT_ALREADY_ACKNOWLEDGED` |
| `POST`, `GET admissions/{admissionId}/medication-orders` | care-team `Doctor` | `{ drugName, drugCatalogCode?, doseAmount, doseUnit, route, scheduleType, timesOfDay? ("HH:mm" list, Scheduled), intervalHours? (Scheduled), prnMinIntervalMinutes, prnMaxDosesPer24Hours (Prn), startAtUtc?, endAtUtc?, instructions?, isHighAlert, isTimeCritical, priceListCode?, replacesOrderId?, id? }`; start and end are whole minutes; `404 MEDICATION_ORDER_NOT_FOUND` (replaced order) |
| `POST admissions/{admissionId}/medication-orders/{orderId}/discontinue` | care-team `Doctor` | `{ reason }`; `409 INVALID_STATUS_TRANSITION` when already discontinued |
| `GET admissions/{admissionId}/medication-schedule?fromUtc=&toUtc=` | read | `{ admissionId, fromUtc, toUtc, doses: [{ doseId, medicationOrderId, drugName, doseAmount, doseUnit, route, isHighAlert, isTimeCritical, scheduledForUtc, status, administrationId }], prnOrders }`; at most 7 days (`400 VALIDATION_ERROR`) |
| `POST`, `GET admissions/{admissionId}/medication-administrations` | `Nurse`; care-team `Doctor` | `{ medicationOrderId, scheduledForUtc? (required unless Prn), outcome, outcomeReason? (required unless Given), amountGiven?, unit?, route?, site?, administeredAtUtc?, patientIdScanned, medicationScanned, witnessUserId?, recordedOffline, acknowledgeDuplicate, duplicateReason?, correction fields, id? }` → `{ ..., doseId, possibleDuplicate, duplicateAcknowledged, safetyFlagId, superseded }`; `400 DOSE_NOT_SCHEDULED`, `400 WITNESS_REQUIRED`, `409 DOSE_ALREADY_GIVEN`, `409 PRN_INTERVAL_NOT_REACHED`, `409 PRN_MAX_DOSES_REACHED`, `409 MEDICATION_ORDER_NOT_ACTIVE` (online only; `recordedOffline` records are stored and flagged) |
| `GET admissions/{admissionId}/medication-safety-flags`; `POST .../medication-safety-flags/{flagId}/review` | `Nurse`; care-team `Doctor` | `{ outcome }` → `{ id, admissionId, medicationOrderId, administrationId, kind, raisedAtUtc, reviewedAtUtc, reviewedByUserId, reviewOutcome }`; `404 SAFETY_FLAG_NOT_FOUND`, `409 SAFETY_FLAG_ALREADY_REVIEWED` |
| `POST`, `GET admissions/{admissionId}/procedures` | `Nurse`; care-team `Doctor` | `{ serviceCode (InpatientProcedure), performedAtUtc?, performedByUserId?, notes?, correction fields, id? }`; one charge item; `404 USER_NOT_FOUND` (performer) |
| `POST`, `GET admissions/{admissionId}/consumables` | `Nurse`; care-team `Doctor` | `{ serviceCode (Consumable), quantity, procedureRecordId?, usedAtUtc?, correction fields, id? }`; one charge item with the quantity |
| `POST`, `GET admissions/{admissionId}/notes` | `Nurse` (`Nursing`); care-team `Doctor` (`DoctorProgress`) | `{ kind, text, recordedOnDeviceAtUtc?, correction fields, id? }` |
| `POST`, `GET admissions/{admissionId}/tasks`; `POST .../tasks/{taskId}/complete`, `.../cancel` | `Nurse`; care-team `Doctor` | `{ title, details?, dueAtUtc?, shiftCode?, id? }`; cancel `{ reason }`; a repeated completion returns the done task; `404 WARD_TASK_NOT_FOUND`, `409 INVALID_STATUS_TRANSITION` |
| `GET wards/{wardId}/handover-draft` | `Nurse` | `{ wardId, generatedAtUtc, lastAcknowledgedHandoverAtUtc, patients: [{ admissionId, admissionNumber, patientId, patientName, bedLabel, admittedAtUtc, latestEarlyWarningScore, latestEarlyWarningBand, latestVitalsAtUtc, openAlerts, activeMedicationOrders, dosesDueOrOverdueNextHours, notesSinceLastHandover }] }`; `404 WARD_NOT_FOUND` |
| `POST handovers`; `GET handovers?wardId=`; `GET handovers/{id}` | `Nurse` | `{ wardId, shiftDate, shiftCode, receivingNurseUserId, entries: [{ admissionId, situation, background, assessment, recommendation }], id? }` → `{ id, wardId, shiftDate, shiftCode, outgoingNurseUserId, receivingNurseUserId, status, givenAtUtc, acknowledgedAtUtc, acknowledgmentNote, createdAtUtc, entries }`; `400 NURSE_NOT_ELIGIBLE`, `404 ADMISSION_NOT_FOUND` (entry not open in the ward), `404 HANDOVER_NOT_FOUND` |
| `PUT handovers/{id}/entries`; `POST handovers/{id}/give`; `POST handovers/{id}/acknowledge` | edit and give: the outgoing nurse (`Draft` only); acknowledge: the receiving nurse only | `{ entries }`; `{ note? }`; `403 FORBIDDEN`, `409 INVALID_STATUS_TRANSITION`, `409 HANDOVER_ALREADY_ACKNOWLEDGED` |

Changes to existing behavior: discharge discontinues active medication orders and cancels open tasks (actor `System`); an admission with clinical records can no longer be cancelled in error. New notification category `ClinicalAlerts` (mandatory, in-app and push only) with `EWS_ESCALATION` and `MEDICATION_DUPLICATE_FLAGGED`; `HANDOVER_PENDING_ACK` in `Inpatient`. Charge items: `InpatientMedication` (given doses of coded orders), `InpatientProcedure`, `Consumable`, all `OnAccount` on the admission.

---

## 4. End-to-End Business Workflow Sequence

```mermaid
sequenceDiagram
    autonumber
    actor Patient as Patient (Flutter App)
    participant API as .NET 9 Backend
    participant Hub as SignalR ConsultationHub
    actor Pharm as Pharmacist (React Web)

    Patient->>API: 1. GET /api/consultations/consultants (List approved & available)
    Patient->>API: 2. POST /api/consultations (Create request - Status: PendingApproval)
    API-->>Pharm: 3. Notification CONSULTATION_REQUESTED (inbox + SignalR)
    Pharm->>API: 4. GET /api/core/patients/{id}/clinical-summary (Review allergies & meds)
    Pharm->>API: 5. POST /api/consultations/{id}/accept (Status: AcceptedAwaitingPayment)
    API-->>Patient: 6. Notification CONSULTATION_ACCEPTED (or CONSULTATION_FEE_CHANGED, then approve-fee)
    Patient->>API: 7. POST /api/core/payments/checkout (Pay fee - Status: Confirmed & ChatRoom opened)
    Patient->>Hub: 8. Hub.JoinRoom(chatRoomId)
    Pharm->>Hub: 9. Hub.JoinRoom(chatRoomId)
    Patient->>Hub: 10. Hub.SendMessage(chatRoomId, "Hello doctor")
    Hub-->>Pharm: 11. Event: ReceiveMessage
    Pharm->>API: 12. POST /api/consultations/{id}/start-video (Status: InVideoCall, consultant's moderator JWT)
    API-->>Hub: 13. Event: VideoCallStarted (no room, no token)
    Hub-->>Patient: 14. Event: IncomingVideoCall (Enables 'Join Video' button)
    Patient->>API: 15. POST /api/consultations/{id}/join-video (patient's own room-scoped JWT), then joins Jitsi with serverUrl + roomName + token
    Pharm->>API: 16. POST /api/consultations/{id}/end-video (Status: ActiveChat, room closed)
    API-->>Hub: 17. Event: VideoCallEnded
    Pharm->>API: 18. POST /api/consultations/{id}/prescriptions
    API-->>Hub: 19. Event: PrescriptionIssued (ChatRoom isReadOnly=true, Status: Completed)
    API->>API: 20. PrescriptionIssuedHandler updates PatientClinicalSummary in Core
```

---

## 5. SignalR Real-Time Hub Integration (`/hubs/consultation`)

> [!NOTE]
> The complete hub contract (both hubs, every method, event, payload, authorization rule and refusal message, session revocation behavior) is in [SignalR_Contract.md](SignalR_Contract.md). This section keeps the client snippets.

### 5.1 Connection Contract

- Endpoint: `https://<api-domain>/hubs/consultation?access_token=<JWT>`
- Transports: WebSockets with Long Polling fallback.

### 5.2 Client-to-Server Methods

| Method | Parameters | Description |
|---|---|---|
| `JoinRoom` | `Guid chatRoomId` | Subscribes the socket connection to the chat room group and emits `JoinedRoom` to caller. |
| `LeaveRoom` | `Guid chatRoomId` | Unsubscribes from the chat room group. |
| `SendMessage` | `Guid chatRoomId`, `string? messageContent`, `string messageType`, `string? attachmentUrl` | Sends a chat message (`messageContent` or `attachmentUrl` required; room must not be read-only). The consultation must be `Confirmed`, `ActiveChat` or `InVideoCall`; the room is closed on completion, cancellation, rejection and expiry. `attachmentUrl` is the `attachmentUrl` returned by the upload endpoints (or the bare file id) of the sender's own confirmed upload to this consultation, attached once; anything else is refused with a `HubException`. The message type comes from the file (`Image`, `Video`, `VoiceNote`, `File`) or is `Text`; `"SystemNotice"` is refused, as is a caller whose role is not a chat participant role. |
| `MarkMessagesDelivered` | `Guid chatRoomId` | Records delivery of the other participant's messages and broadcasts `MessagesDelivered` if any were updated. |
| `MarkMessagesRead` | `Guid chatRoomId` | Marks unread messages from the other participant as read and broadcasts `MessagesRead` if any were updated. |
| `StartTyping` / `StopTyping` | `Guid chatRoomId` | Only after `JoinRoom`; sends `UserTyping` to the other member. Not stored. |

### 5.3 Server-to-Client Events

| Event Name | Payload Type | Description |
|---|---|---|
| `JoinedRoom` | `{ chatRoomId: string, isReadOnly: boolean }` | Emitted to caller confirming successful room subscription. |
| `ReceiveMessage` | `ChatMessageResponse` | Broadcast to all room participants when a new message is posted (`id`, `chatRoomId`, `senderUserId`, `senderRole`, `messageType`, `messageContent`, `attachmentUrl`, `isRead`, `sentAtUtc`, `status`, `deliveredAtUtc`, `readAtUtc`, `attachmentFileId`, `attachment`). |
| `MessagesDelivered` | `{ chatRoomId, deliveredToUserId, markedCount, deliveredAtUtc, upToMessageId }` | Broadcast when the other participant's app recorded delivery. |
| `MessagesRead` | `{ chatRoomId: string, readByUserId: string, markedCount: number, readAtUtc: string, upToMessageId }` | Broadcast to room when unread messages are marked as read via `MarkMessagesRead`. |
| `UserTyping` | `{ chatRoomId, userId, senderRole, isTyping, atUtc }` | Sent to the other member of the room. |
| `AttachmentStatusChanged` | `{ consultationId, chatRoomId, fileId, status, rejectionCode, processedAtUtc }` | The media worker finished a file of this consultation (`Ready`, `Rejected`, `Failed`). |
| `VideoCallStarted` | `VideoCallStartedEvent` | Broadcast to room when the consultant starts a video call (`videoSessionId`, `consultationId`, `provider`, `status`, `startedAtUtc`); no room name and no token. |
| `IncomingVideoCall` | `VideoCallStartedEvent` | Broadcast alongside `VideoCallStarted` to ring the patient device; the app then calls `POST /api/consultations/{id}/join-video` for its own token. |
| `VideoCallEnded` | `EndVideoResponse` | Broadcast to room when a call ends: end-video, a restart (for the replaced session), cancellation, or prescription issue (`consultationId`, `videoSessionId`, `status`, `endedAtUtc`, `durationSeconds`). |
| `PrescriptionIssued` | `{ prescriptionId: string, prescriptionNumber: string, consultationId: string, issuedAtUtc: string, isChatClosed: true }` | Broadcast when session is completed and chat is locked. |

---

### 5.4 React Web Integration Snippet (`@microsoft/signalr`)

```typescript
import { HttpTransportType, HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

export class ConsultationSocketService {
  private connection: HubConnection | null = null;

  public async connect(token: string, chatRoomId: string): Promise<void> {
    this.connection = new HubConnectionBuilder()
      .withUrl('/hubs/consultation', {
        accessTokenFactory: () => token,
        transport: HttpTransportType.WebSockets,
        skipNegotiation: true
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(LogLevel.Information)
      .build();

    // Register event listeners
    this.connection.on('ReceiveMessage', (message) => {
      console.log('New message received:', message);
    });

    this.connection.on('VideoCallStarted', (call) => {
      // No room or token in the event: request this participant's own token
      console.log('Video call started, call join-video for consultation', call.consultationId);
    });

    this.connection.on('VideoCallEnded', (event) => {
      console.log('Video session terminated:', event);
    });

    this.connection.on('PrescriptionIssued', (rxEvent) => {
      console.log('Prescription issued, session finished:', rxEvent);
    });

    await this.connection.start();
    await this.connection.invoke('JoinRoom', chatRoomId);
  }

  public async sendMessage(chatRoomId: string, content: string): Promise<void> {
    if (!this.connection) return;
    await this.connection.invoke('SendMessage', chatRoomId, content, 'Text', null);
  }

  public async disconnect(chatRoomId: string): Promise<void> {
    if (!this.connection) return;
    await this.connection.invoke('LeaveRoom', chatRoomId);
    await this.connection.stop();
  }
}
```

---

### 5.5 Flutter Mobile Integration Snippet (`signalr_netcore`)

```dart
import 'package:signalr_netcore/signalr_netcore.dart';

class ConsultationHubClient {
  late HubConnection _connection;

  Future<void> init({required String baseUrl, required String jwtToken, required String chatRoomId}) async {
    _connection = HubConnectionBuilder()
        .withUrl('$baseUrl/hubs/consultation',
            options: HttpConnectionOptions(
              accessTokenFactory: () async => jwtToken,
              transport: HttpTransportType.WebSockets,
              skipNegotiation: true,
            ))
        .withAutomaticReconnect(retryDelays: [0, 2000, 5000, 10000])
        .build();

    // Register event handlers
    _connection.on('ReceiveMessage', (arguments) {
      final message = arguments?.first as Map<String, dynamic>;
      print('Incoming message: ${message['messageContent']}');
    });

    _connection.on('IncomingVideoCall', (arguments) {
      final callInfo = arguments?.first as Map<String, dynamic>;
      final consultationId = callInfo['consultationId'] as String;
      // Ring, then POST /api/v1/consultations/$consultationId/join-video for serverUrl, roomName and token
      print('Incoming call for consultation $consultationId');
    });

    _connection.on('VideoCallEnded', (arguments) {
      print('Call finished by pharmacist');
    });

    _connection.on('PrescriptionIssued', (arguments) {
      print('Prescription issued, chat room locked');
    });

    await _connection.start();
    await _connection.invoke('JoinRoom', args: [chatRoomId]);
  }

  Future<void> sendMessage({required String chatRoomId, required String? content, String messageType = 'Text', String? attachmentUrl}) async {
    await _connection.invoke('SendMessage', args: [chatRoomId, content, messageType, attachmentUrl]);
  }

  Future<void> dispose(String chatRoomId) async {
    await _connection.invoke('LeaveRoom', args: [chatRoomId]);
    await _connection.stop();
  }
}
```

---

## 6. Jitsi Meet Video Call Integration

The backend selects the video server through `IVideoProvider` (self-hosted Jitsi or JaaS, by configuration). Client applications MUST NEVER hardcode a server or room. Always take `serverUrl`, `roomName` and `token` from `VideoJoinResponse`: the consultant from `start-video`, the patient (and the consultant again after a reconnect) from `join-video`. The server accepts a participant only with its own valid token:
- Pass `token` to the SDK as the JWT (`jwt` in the web SDKs, `token` in the Flutter SDK); never put it in logs, analytics or shared links.
- The token is valid for one room and expires at `tokenExpiresAtUtc` (default 10 minutes after issue). If joining or rejoining fails after that, call `join-video` again.
- `isModerator` tells the app whether to show moderator controls; the server enforces the role from the token.
- Hang up on `VideoCallEnded`; after it, `join-video` returns `409 VIDEO_CALL_NOT_ACTIVE`.
- With JaaS, `roomName` already contains the app id prefix (`<app id>/<room>`) and `serverUrl` is `https://8x8.vc`.

### 6.1 React Web SDK Integration (`@jitsi/react-sdk`)

Installation:
```bash
npm install @jitsi/react-sdk
```

Component:
```tsx
import React from 'react';
import { JitsiMeeting } from '@jitsi/react-sdk';

interface VideoCallProps {
  serverUrl: string; // From VideoJoinResponse (your Jitsi server, or https://8x8.vc for JaaS)
  roomName: string;  // From VideoJoinResponse
  token: string;     // From VideoJoinResponse: this participant's own Jitsi JWT
  displayName: string;
  onCallEnded: () => void;
}

export const TeleConsultationVideoRoom: React.FC<VideoCallProps> = ({
  serverUrl,
  roomName,
  token,
  displayName,
  onCallEnded
}) => {
  // Strip protocol for domain property if required by SDK
  const domain = serverUrl.replace(/^https?:\/\//, '');

  return (
    <div style={{ height: '100vh', width: '100%' }}>
      <JitsiMeeting
        domain={domain}
        roomName={roomName}
        jwt={token}
        configOverwrite={{
          startWithAudioMuted: false,
          startWithVideoMuted: false,
          disableDeepLinking: true,
          enableWelcomePage: false,
          prejoinPageEnabled: false
        }}
        interfaceConfigOverwrite={{
          SHOW_JITSI_WATERMARK: false,
          SHOW_WATERMARK_FOR_GUESTS: false,
          TOOLBAR_BUTTONS: [
            'microphone', 'camera', 'closedcaptions', 'desktop', 'fullscreen',
            'fodeviceselection', 'hangup', 'chat', 'settings', 'tileview'
          ]
        }}
        userInfo={{
          displayName: displayName
        }}
        onReadyToClose={onCallEnded}
        getIFrameRef={(iframeRef) => {
          iframeRef.style.height = '100%';
          iframeRef.style.width = '100%';
        }}
      />
    </div>
  );
};
```

---

### 6.2 Flutter Mobile SDK Integration (`jitsi_meet_flutter_sdk`)

Add to `pubspec.yaml`:
```yaml
dependencies:
  jitsi_meet_flutter_sdk: ^11.1.0
```

Implementation:
```dart
import 'package:jitsi_meet_flutter_sdk/jitsi_meet_flutter_sdk.dart';

class VideoCallService {
  final _jitsiMeet = JitsiMeet();

  Future<void> joinCall({
    required String serverUrl, // From VideoJoinResponse
    required String roomName,  // From VideoJoinResponse
    required String token,     // From VideoJoinResponse: this participant's own Jitsi JWT
    required String userName,
    required String userEmail,
  }) async {
    final options = JitsiMeetConferenceOptions(
      serverURL: serverUrl,
      room: roomName,
      token: token,
      configOverrides: {
        'startWithAudioMuted': false,
        'startWithVideoMuted': false,
        'subject': 'Healthcare Consultation',
      },
      featureFlags: {
        'welcomepage.enabled': false,
        'prejoinpage.enabled': false,
        'add-people.enabled': false,
        'invite.enabled': false,
      },
      userInfo: JitsiMeetUserInfo(
        displayName: userName,
        email: userEmail,
      ),
    );

    final listener = JitsiMeetEventListener(
      conferenceTerminated: (url, error) {
        print('Conference ended: $url');
      },
    );

    await _jitsiMeet.join(options, listener);
  }

  void leaveCall() {
    _jitsiMeet.hangUp();
  }
}
```

---

## 7. Error Codes Reference Table

All API errors return a standardized JSON structure:

```json
{
  "success": false,
  "statusCode": 400,
  "code": "VALIDATION_ERROR",
  "message": "Please describe your main complaint and symptoms.",
  "errors": null,
  "traceId": "0HN1234567890"
}
```

Frontend (React) and Mobile (Flutter) applications should map the machine-readable `code` directly in their localization files (`ar.json`, `en.json`).

| Code | HTTP Status | Default English Message | When It Occurs |
|---|---|---|---|
| `BAD_REQUEST` | 400 | The submitted request is invalid. | Generic malformed request or invalid route parameters. |
| `VALIDATION_ERROR` | 400 | One or more validation errors occurred. | Request validation failure (FluentValidation, section 3.0); `errors` lists every failing field. |
| `INVALID_DATE_RANGE` | 400 | Both from and to are required for research analytics. | Research analytics without `from`/`to`, with `from >= to`, or with a span over 366 days. |
| `INVALID_DATA_FORMAT` | 400 | The submitted data format is invalid. | Malformed JSON in request payload or unparseable JSON fields. |
| `INVALID_FILE_TYPE` | 400 | Only JPEG, PNG or WEBP images, MP4 or MOV videos, PDF files and voice notes are allowed... | Upload request with a type outside the list or an extension that does not match it (a content mismatch found later by the media worker shows as the file's `rejectionCode`). |
| `FILE_TOO_LARGE` | 400 | Image files can be at most 10 MB. | Declared size above the type's limit, or the stored object larger than declared at confirm. |
| `MEDIA_DURATION_TOO_LONG` | 400 | Video files can be at most 60 seconds long. | Declared duration above the limit (the worker also checks the real duration). |
| `INVALID_AMOUNT` | 400 | Payment amount must be greater than zero. | Checkout with a non-positive amount, consultant accept with a fee of zero or less, negative walk-in fee or slot fee. |
| `TENANT_REQUIRED` | 400 | TenantId is required to provision staff. | `SuperAdmin` calls `register-staff` without `tenantId`. |
| `INVALID_PATIENT_IDENTITY` | 400 | Unable to determine patient identity. | Token lacks required patient identifier claim when initiating consultation. |
| `CONSULTANT_UNAVAILABLE` | 400 | This consultant is currently unavailable for new consultations. | Consultation requested with a consultant who is unapproved, set to unavailable, or suspended (one answer for all three, task 15b). |
| `APPROVAL_CODE_REQUIRED` | 400 | An approval code is required to approve this refund. | `Reception` approves a refund in `ReceptionWithApprovalCode` mode without `approvalCode`. |
| `ROLE_NOT_ELIGIBLE` | 400 | Only doctors and nurses can be authorized to issue refund approval codes. | Granting the code permission to `Reception` or another role. |
| `CONSULTANT_NOT_APPROVED` | 400 | Only approved consultants can accept consultation requests. | Consultant attempts to set availability or manage slots before license verification is approved. |
| `INVALID_CREDENTIALS` | 401 | Invalid email or password. | Login attempt with invalid username/email or incorrect password. |
| `INVALID_REFRESH_TOKEN` | 401 | Refresh token is invalid or has expired. | Refresh attempt with a missing, malformed, expired, or revoked/reused refresh token. |
| `SESSION_EXPIRED` | 401 | Your session has expired. Please sign in again. | Missing, expired, or invalid Bearer JWT, or missing authentication claims. |
| `SESSION_REVOKED` | 401 | Your session is no longer valid. Please sign in again. | Valid JWT whose user was deactivated or deleted, or whose security stamp changed (role, tenant or password change); also returned when opening a SignalR connection. |
| `TENANT_DEACTIVATED` | 401 / 403 | Your organization's account has been deactivated. | 401 on any request with a token of a deactivated tenant's user; 403 on login or refresh. |
| `FORBIDDEN` | 403 | You do not have permission to perform this action. | Access control failure or IDOR violation (e.g. patient accessing another patient's record, wrong role for the route, creating data under another tenant's hospital, staff account without a tenant, non-`SuperAdmin` verifying a consultant). |
| `SUBSCRIPTION_INACTIVE` | 403 | The organization's subscription for this module is inactive or expired. | A write that starts new activity while the tenant's module is read-only (pending, expired after the grace period, suspended, removed). Consultants receive `CONSULTANT_SUSPENDED` instead. |
| `MODULE_NOT_ENABLED` | 403 | This module is not part of the organization's subscription. | Any route of a module the caller's tenant never subscribed to; a patient booking or consultation request at such a tenant. |
| `MODULE_DEPENDENCY_MISSING` | 409 | A required module is not active through the covered period. | Recording a payment for `Inpatient` or `Surgery` without `HospitalBookings` covering the same period or in the same payment. |
| `MODULE_NOT_AVAILABLE` | 409 | The module is not sold to this type of tenant. | Recording a payment for `Inpatient` or `Surgery` for a clinic or pharmacy tenant. |
| `MODULE_PRICE_NOT_SET` | 409 | No current price for this module and period. | Recording a payment before the module's price is set. |
| `MODULE_NOT_SUBSCRIBED` | 404 | The tenant's subscription has no such active module. | Removing a module the tenant does not have. |
| `SUBSCRIPTION_PAYMENT_NOT_FOUND` | 404 | The subscription payment could not be found. | Voiding an unknown payment or another tenant's payment. |
| `PAYMENT_ALREADY_VOIDED` | 409 | This payment is already voided. | Voiding a payment twice. |
| `PLAN_NOT_FOUND` | 404 | The plan could not be found. | Assigning or editing an unknown plan. |
| `SUBSCRIBER_NOT_FOUND` | 404 | The subscriber could not be found. | Notes for an unknown tenant or consultant, a pharmacy (none exist yet) or an unknown subscriber type. |
| `CONTACT_NOT_FOUND` | 404 | The contact could not be found for this tenant. | Updating or removing a removed contact or another tenant's contact. |
| `EXPORT_TOO_LARGE` | 400 | The export has more rows than can be exported at once. | A console export above `Console:MaxExportRows` (10 000); narrow the filters. |
| `INVALID_APPROVAL_CODE` | 403 | The approval code is invalid, expired, already used, or not issued for this payment. | Wrong, expired, used, revoked or other-payment code, or the issuer lost authorization. |
| `APPROVAL_CODE_LOCKED` | 403 | This approval code is locked after too many failed attempts. | Five wrong attempts were made against the payment's active code. |
| `CONSULTANT_NOT_VERIFIED` | 403 | Only verified consultants can accept consultation requests. | Accept by a consultant whose verification is not `Approved`. |
| `CONSULTANT_SUSPENDED` | 403 | This consultant account is suspended. | Acceptance, slot publishing or availability by a consultant whose account the platform owner suspended. Patients never receive it: their request answers `CONSULTANT_UNAVAILABLE` (task 15b). |
| `COMMISSION_RATE_NOT_SET` | 409 | This consultant cannot be paid through the app yet. | Checkout for a consultant without a commission rate in effect; nothing is charged. |
| `PAYOUT_NOT_FOUND` | 404 | The payout could not be found. | Resolving an unknown payout. |
| `PAYOUT_NOT_RESOLVABLE` | 409 | Only a payout in RequiresManualReview can be resolved. | Resolving a payout that is pending, processing, paid or failed. |
| `STATEMENT_NOT_FOUND` | 404 | The statement could not be found. | Printing a statement that is not the caller's own. |
| `PAYOUT_ACCOUNT_NOT_FOUND` | 404 | No payout account is set yet. | Reading the payout account before setting one. |
| `DEVICE_KEY_INVALID` | 401 | The device key is not valid. | Login with a `deviceKey` that matches no registered device. |
| `DEVICE_REVOKED` | 403 | This device was revoked by the administrator. | Login from a revoked device, or changing a revoked device. |
| `DEVICE_TENANT_MISMATCH` | 403 | This device is not registered for your organization. | A device key of another tenant, or a user who is not tenant staff. |
| `DEVICE_NOT_FOUND` | 404 | The device could not be found. | A device id that is not in the caller's tenant. |
| `BRANCH_NOT_FOUND` | 404 | The branch could not be found. | A branch that does not exist, is inactive or belongs to another tenant (login, select-branch, devices, branch activity). |
| `BRANCH_SWITCH_NOT_ALLOWED` | 409 | This device is registered to a branch; ask the administrator to move the device. | `select-branch` from a registered device. |
| `SESSION_NOT_FOUND` | 404 | The session could not be found. | Signing out a session that is not the caller's own (or the staff member's). |
| `PUSH_TOKEN_INVALID` | 400 | The push token is not valid. | Registering a token that is too short or has whitespace. |
| `PUSH_TOKEN_NOT_FOUND` | 404 | The push token could not be found. | Removing a token that is not the caller's own. |
| `NOTIFICATION_TEMPLATE_NOT_FOUND` | 404 | The notification template could not be found. | Updating an unknown template. |
| `REPORT_NOT_FOUND` | 404 | The report does not exist. | An unknown report key. |
| `REPORT_QUERY_INVALID` | 400 | (specific message) | An unknown or disallowed dimension, measure, filter, sort or comparison, too many groups, or a drill-down on a report without one. |
| `SAVED_REPORT_NOT_FOUND` | 404 | The saved report does not exist or is not visible to you. | A saved report that is neither the caller's own nor shared with the caller's role; changing someone else's. |
| `REPORT_EXPORT_NOT_FOUND` | 404 | The export does not exist among your exports. | Another user's export. |
| `REPORT_EXPORT_NOT_READY` | 409 | The export is not ready. | Asking for a download link while the export is queued, running, failed or expired. |
| `REPORT_SCHEDULE_NOT_FOUND` | 404 | The report schedule does not exist among your schedules. | Changing or deleting someone else's schedule. |
| `REPORT_RECIPIENT_NOT_ALLOWED` | 400 | Every recipient must be an active user of your organization whose role may run this report. | A schedule recipient of another tenant, inactive, or with a role the report does not allow. |
| `RECEPTION_PERMISSION_DENIED` | 403 | Reception staff are not permitted to reschedule or swap bookings for this hospital. | Reception attempts reschedule/swap when `AllowReceptionRescheduleOrSwap` is `false`. |
| `ACCOUNT_DEACTIVATED` | 403 | Your account has been deactivated. Please contact support. | Login attempt by a user whose account is inactive (`IsActive = false`). |
| `TENANT_NOT_FOUND` | 404 | Tenant could not be found. | Tenant record does not exist for the specified identifier. |
| `USER_NOT_FOUND` | 404 | User account could not be found. | Target user record does not exist for the specified identifier. |
| `PHONE_ALREADY_EXISTS` | 409 | This phone number is already registered. | Account creation attempt with a duplicate phone number. |
| `CANNOT_DEACTIVATE_SELF` | 409 | You cannot deactivate your own SuperAdmin account. | SuperAdmin attempts to deactivate their own account. |
| `LAST_SUPERADMIN_PROTECTED` | 409 | Cannot deactivate the last remaining active SuperAdmin account. | Attempt to deactivate the only remaining active `SuperAdmin`. |
| `RESOURCE_NOT_FOUND` | 404 | The requested resource was not found. | General resource lookup failure or unmatched endpoint route. |
| `PATIENT_NOT_FOUND` | 404 | Patient profile could not be found. | Patient record does not exist for the specified identifier. |
| `CLINICAL_SUMMARY_NOT_FOUND` | 404 | Clinical summary could not be found. | Patient clinical summary record does not exist. |
| `CONSULTANT_NOT_FOUND` | 404 | Consultant profile could not be found. | Consultant profile record does not exist for the specified identifier. |
| `HERB_NOT_FOUND` | 404 | The requested herb could not be found. | Herb catalog entry does not exist for the given ID. |
| `CONSULTATION_NOT_FOUND` | 404 | The requested consultation could not be found. | Consultation record does not exist for the given ID. |
| `HOSPITAL_NOT_FOUND` | 404 | Hospital center could not be found. | Hospital center record does not exist for the given ID. |
| `DEPARTMENT_NOT_FOUND` | 404 | Department could not be found in the specified hospital. | Department record does not exist for the given ID/hospital. |
| `BOOKING_NOT_FOUND` | 404 | Booking could not be found. | Hospital booking record does not exist for the given ID, or belongs to another tenant. |
| `VISIT_NOT_FOUND` | 404 | Clinical visit could not be found. | Clinical visit record does not exist for the given ID, or belongs to another tenant and the caller is not a `Doctor`/`Nurse`. |
| `DOCTOR_NOT_FOUND` | 404 | Doctor could not be found in this hospital's tenant. | Schedule slot `doctorUserId` is not an active `Doctor` of the hospital's tenant. |
| `CHAT_ROOM_NOT_FOUND` | 404 | Chat room could not be found for this consultation. | Consultation has no active or associated chat room. |
| `CONFLICT` | 409 | A conflict occurred with the current state of the resource. | Generic entity state conflict. |
| `EMAIL_ALREADY_EXISTS` | 409 | This email address is already registered. | Registration attempt with an email that is already registered, ignoring letter case and surrounding spaces. |
| `NATIONAL_ID_ALREADY_EXISTS` | 409 | This national ID is already registered. | Patient registration attempt with a duplicate National ID. |
| `LICENSE_ALREADY_EXISTS` | 409 | This syndicate license number is already registered. | Pharmacist registration attempt with a duplicate syndicate license number. |
| `INVALID_STATUS_TRANSITION` | 409 | This action cannot be completed in the current status. | Lifecycle state machine guard failure (e.g. accepting non-pending, video before active chat, paying unaccepted), returned by endpoint checks or aggregate invariants; never derived from unrelated exceptions. |
| `CONCURRENCY_CONFLICT` | 409 | The resource was changed by another request. | Two requests changed the same consultation, booking, slot or payment at the same time (`xmin` token); reload and retry. |
| `DUPLICATE_RESOURCE` | 409 | A resource with the same unique value already exists. | A unique database constraint rejected the write (for example registering a phone number that is already used), or a client-generated id already exists. |
| `IDEMPOTENCY_KEY_INVALID` | 400 | The Idempotency-Key header is not valid. | Key shorter than 8 or longer than 128 characters, characters outside letters, digits, `.`, `_`, `:`, `-`, or the header sent twice. |
| `IDEMPOTENCY_KEY_REUSED` | 422 | This idempotency key was already used for a different request. | Same user and key with a different method, path, query or body inside the retention window. |
| `IDEMPOTENCY_KEY_IN_PROGRESS` | 409 | A request with this idempotency key is still being processed. | A retry arrived while the first request with the key is still running; retry later. |
| `SYNC_CURSOR_INVALID` | 400 | The sync cursor is not valid for this feed. | Malformed cursor, or a cursor issued to another user, collection or scope; start again without a cursor. |
| `BATCH_OPERATION_NOT_SUPPORTED` | 400 | This endpoint cannot be used in a sync batch. | A batch operation targets an endpoint that ignores idempotency keys (its response carries a secret). |
| `TENANT_NOT_PROVISIONABLE` | 409 | Only hospital and clinic tenants are provisioned with a center. | Re-provisioning a pharmacy tenant. |
| `APPROVAL_CODE_NOT_ENABLED` | 409 | Approval codes are used only in `ReceptionWithApprovalCode` mode. | Issuing a code while the tenant mode is `AdminOnly` or `ReceptionAllowed`. |
| `FEE_APPROVAL_REQUIRED` | 409 | The consultant changed the fee. Approve the new fee before paying. | Checkout while the consultation is `AwaitingFeeApproval`. |
| `HOLD_LIMIT_REACHED` | 409 | You can have at most one slot per doctor per day and 3 slots in total. | Hospital slot hold, online booking or waitlist offer beyond the per-patient limits (holds and upcoming `PendingPayment`, `Confirmed` and `CheckedIn` bookings count). |
| `NO_SHOW_TOO_EARLY` | 409 | A no-show can be marked only 10 minutes or more after the scheduled start. | No-show attempted before `scheduledStartUtc + 10 minutes`. |
| `DOCTOR_MISMATCH` | 409 | Reschedule and swap are allowed only between slots of the same doctor. | Target slot or other booking belongs to another doctor. |
| `ALREADY_CANCELLED` | 409 | This booking or consultation has already been cancelled. | Cancellation attempted on an already cancelled consultation or hospital booking. |
| `CANNOT_CANCEL_COMPLETED` | 409 | Completed bookings or consultations cannot be cancelled. | Cancellation attempted after completion. |
| `PAYMENT_ALREADY_REFUNDED` | 409 | This payment has already been refunded. | Duplicate `approve-refund` attempt on an already refunded payment. |
| `INVALID_PAYMENT_STATE` | 409 | Payment cannot be refunded from its current status. | `approve-refund` called on a payment not in `RefundPending` or `RequiresManualReview` (or, for a consultant, not a `Paid` payment of a cancelled consultation). |
| `PAYMENT_REQUIRES_MANUAL_REVIEW` | 409 | The charge may have been captured but the booking/consultation was not confirmed. | Gateway error or timeout during capture (unknown outcome), or slot/status/concurrency conflict after capture; the payment is in `RequiresManualReview` for refund review by the tenant admin or consultant (a hospital booking is cancelled and its slot released). |
| `AMOUNT_MISMATCH` | 400 | The payment amount does not match the agreed consultation fee. | Checkout `amount` differs from the server-side consultation fee; rejected before any charge. |
| `CURRENCY_MISMATCH` | 400 | Payments are accepted in the configured currency only. | Checkout `currency` differs from `Payments:Currency`; rejected before any charge. |
| `PAYMENT_ALREADY_EXISTS` | 409 | A payment for this consultation already exists. | Second or concurrent checkout for the same consultation; no second charge. |
| `PAYMENT_GATEWAY_FAILED` | 409 | The payment could not be completed. | The gateway declined or failed before capture; nothing is charged and a hospital slot claim is released. |
| `PAYMENT_NOT_FOUND` | 404 | Payment record could not be found. | Target payment ID does not exist. |
| `REFUND_GATEWAY_FAILED` | 409 | Payment gateway refund failed. | External payment gateway returned an unsuccessful refund response. |
| `CONSULTATION_EXPIRED` | 409 | This consultation request has expired. | Accepting or paying a consultation whose request window (`expiresAtUtc`) has passed. |
| `NOTIFICATION_NOT_FOUND` | 404 | Notification could not be found. | Marking or deleting a notification that does not exist or belongs to another user. |
| `HERB_NOT_APPROVED` | 400 | One or more referenced herbs are not approved for prescription. | Consultation prescription references a catalog herb with `isApprovedForPrescription = false`. |
| `INVALID_ATTACHMENT` | 400 | The prescription document must be a PDF you uploaded to this consultation. | `pdfDocumentUrl` is not a PDF the consultant uploaded to this consultation, or a message attaches a file that is not the sender's confirmed upload (or was already attached, or was rejected). |
| `CHAT_CLOSED` | 409 | Attachments can be added only while the consultation is in progress. | Message, upload request, confirm or document attach before payment or after completion, cancellation, rejection or expiry. |
| `ATTACHMENT_QUOTA_EXCEEDED` / `STORAGE_QUOTA_EXCEEDED` | 409 | This consultation reached its attachment storage limit. | Consultation quota, or the tenant, consultant or patient storage quota. |
| `UPLOAD_NOT_RECEIVED` / `UPLOAD_EXPIRED` | 409 | The file has not been uploaded yet. | Confirm before the upload reached storage, or after the confirm window. |
| `ATTACHMENT_NOT_READY` | 409 | The file is still being checked or was rejected. | Save to documents or attach a document whose file is not `Ready`. |
| `FILE_NOT_FOUND` / `DOCUMENT_NOT_FOUND` | 404 | The file could not be found. | A file id of another consultation, or a document of another patient. |
| `UPLOAD_RATE_LIMITED` | 429 | Too many uploads in a short time. | More than the per-user or per-tenant upload requests per minute; `Retry-After` is set. |
| `STORAGE_UNAVAILABLE` | 503 | File storage is temporarily unavailable. | The storage server did not answer; only file operations are affected. |
| `VIDEO_CALL_NOT_ACTIVE` | 409 | No video call is in progress for this consultation. | `join-video` before `start-video`, or after the call ended, the consultation was cancelled or completed. |
| `REFUND_APPROVAL_NOT_PERMITTED` | 403 | Refunds for this tenant can only be approved by the tenant admin. | `Reception` approving a refund or recording a desk refund when the tenant mode does not allow it. |
| `SLOT_OVERLAP` | 409 | One or more requested slots overlap with existing calendar slots. | Calendar or schedule slots overlapping existing non-deleted slots (hospital slots also overlapping unscheduled walk-ins). |
| `OUTBOX_MESSAGE_NOT_FOUND` | 404 | No dead-lettered message with this id exists in that module. | Requeue of an unknown, not dead-lettered, or other-module outbox message. |
| `SLOT_UNAVAILABLE` | 409 | The selected calendar slot is no longer available. | Patient books a slot that is already booked, held by someone else, or in the past. |
| `ONLINE_PAID_SLOT_PROTECTED` | 409 | This slot is reserved by a confirmed and paid online booking and cannot be displaced. | Walk-in attempts to book or overlap a confirmed/paid online hospital booking slot. |
| `SLOT_NOT_FOUND` | 404 | Availability slot could not be found. | Target calendar or schedule slot does not exist, or the hospital schedule slot belongs to another tenant. |
| `METHOD_NOT_ALLOWED` | 405 | The requested HTTP method is not allowed for this endpoint. | HTTP method is not supported by the requested endpoint route. |
| `UNSUPPORTED_MEDIA_TYPE` | 415 | The submitted media format is unsupported. Please use application/json. | Content-Type header is not `application/json`. |
| `LOGIN_LOCKED` | 429 | Too many failed sign-in attempts for this account. | 5 failed logins for the same email or phone within 15 minutes; `Retry-After` gives the remaining seconds. |
| `TOO_MANY_REQUESTS` | 429 | Too many authentication requests. Please try again later. | Fixed-window rate limit (`10` req/min per IP) exceeded on `register`, `login`, or `refresh`. |
| `INTERNAL_ERROR` | 500 | Something went wrong on our end. Please try again later. | Unhandled server error; the message is fixed in every environment and never includes exception text (use `traceId` to find the server log). |
| `API_VERSION_UNSUPPORTED` | 404 | This API version is not supported. Use /api/v1. | A route with an `/api/vN` prefix other than `/api/v1` (section 1.4). |
| `RECEIPT_NOT_AVAILABLE` | 409 | The booking has no completed payment, so no receipt exists. | Receipt of an unpaid online hold (section 3.7, "Printable documents"). |
| `LEGAL_ACCEPTANCE_REQUIRED` | 403 | Accept the current legal documents before starting new activity. | New activity (booking, hold, consultation request or acceptance, checkout, upload, TenantAdmin writes) while a required legal version is not accepted; `errors.documentVersionIds` lists the versions (section 3.9). |
| `CONSENT_REQUIRED` | 403 | Grant the required consent before starting new activity. | Patient new activity without an active health-data processing consent, or a consultation request without telemedicine consent. |
| `LEGAL_DOCUMENT_NOT_FOUND` | 404 | The legal document version could not be found. | Unknown, draft, `Website` or other-audience version id. |
| `LEGAL_VERSION_OUTDATED` | 409 | A legal document version is no longer current. | Accepting a version that is neither in force nor upcoming. |
| `LEGAL_VERSION_NOT_DRAFT` | 409 | Only a draft version can be changed or published. | Editing or publishing a published or retired version. |
| `CONSENT_NOT_FOUND` | 404 | There is no active consent of this type. | Withdrawing a consent that is not active. |
| `NURSE_NOT_ELIGIBLE` | 400 | The user is not an active nurse of this booking's tenant. | Care team assignment of a user who is not an active `Nurse` of the booking's tenant. |
| `CARE_ASSIGNMENT_NOT_FOUND` | 404 | The care team assignment could not be found on this booking. | Removing an unknown or already removed assignment. |
| `POSSIBLE_DUPLICATE_PATIENT` | 409 | A patient of this tenant has the same name and date of birth. | Desk registration; `errors.candidatePatientIds` lists the candidates; resend with `confirmNotDuplicate` (section 3.16). |
| `NATIONAL_ID_INVALID` | 400 | The national id is not valid or does not match the date of birth. | Desk registration with an id that is not a valid Egyptian national number for that birth date. |
| `SLOT_BLOCKED` / `SLOT_OUTSIDE_WORKING_HOURS` | 409 | The time overlaps a vacation or holiday / is outside the working hours. | Slot creation (section 3.16). |
| `FOLLOW_UP_NOT_ELIGIBLE` | 409 | No completed visit inside the free follow-up window. | Walk-in or online booking with `useFreeFollowUp`. |
| `ACTION_TOKEN_INVALID` | 400 | The code is invalid or expired. | Reminder links and QR check-in codes that are forged, expired or used for another purpose. |
| `IDENTITY_DOCUMENT_REQUIRED` | 400 | A national id, or a passport number with its nationality, is required. | Desk registration of an adult without a document; a child without one is registered as a dependent (section 3.16). |
| `PASSPORT_ALREADY_EXISTS` | 409 | This passport number is already registered for this nationality. | App or desk registration with a known passport of the same nationality and another date of birth. |
| `DEPENDENT_NOT_LINKED` | 403 | You can act only for yourself or a dependent linked to your account. | `dependentPatientId` that is not an open family link of the caller. |
| `DEPENDENT_REQUIRES_DESK_VISIT` | 409 | This child may already be registered. Visit a front desk with the birth certificate. | Adding a child in the app whose document, or name and birth date, may match an existing record (the record is never named). |
| `GUARDIANSHIP_NOT_ELIGIBLE` / `DEPENDENT_ALREADY_LINKED` / `DEPENDENT_LINK_NOT_FOUND` | 409 / 409 / 404 | The family link is not allowed / already exists / does not exist. | Linking and ending family links (section 3.16). |
| `PRICE_NOT_SET` | 404 / 409 | No price applies to this service. | A price quote with no fitting current price (404); a slot created without `consultationFee` and no examination price for its doctor and department (409) (section 3.17). |
| `PRICE_LIST_NOT_FOUND` / `BILLABLE_SERVICE_NOT_FOUND` / `PAYER_NOT_FOUND` / `ENCOUNTER_NOT_FOUND` | 404 | The price list, billable service, payer or encounter's charges do not exist for the caller. | Billing routes (section 3.17); another tenant's resource answers the same. |
| `PRICE_LIST_IN_USE` | 409 | The default price list cannot be archived. | Archiving the default list of its scope; make another list the default first. |
| `DISPLAY_KEY_INVALID` | 401 | The display key is not valid. | The queue display device feed without a valid, active `QueueDisplay` key in `X-Display-Key`. |
| `DEVICE_NOT_FOR_SIGN_IN` | 403 | This device is a queue display; nobody signs in with its key. | Login with a `QueueDisplay` device key. |

The complete, test-checked list of every code with its status and meaning is in [API_Error_Catalog.md](API_Error_Catalog.md); the OpenAPI document lists, per operation and status, the codes it can return.

---

## 8. Client types

The API is client-agnostic: nothing in it assumes a particular client technology. The same routes, policies, tenant isolation, audit and error contract serve every client. This section lists what each kind of client needs and where it is documented.

| Client | Technology | Roles | Typical needs |
|---|---|---|---|
| Reception desk | Flutter desktop or a web app (either, without any API change) | `Reception`, `TenantAdmin` | Walk-in and online bookings, check-in, cash and card payments, refunds, receipts and queue tickets on a thermal printer, offline operation |
| Staff tablet | Flutter | `Doctor`, `Nurse`, `Reception` | Today's patients, visit completion and prescriptions, offline operation |
| Patient app | Flutter (mobile) | `Patient` | Booking, payment, consultations, chat, video, notifications, own history |
| Consultant and admin dashboards | Web | `Consultant`, `TenantAdmin`, `SuperAdmin` | Reports, management, consultations |

### 8.1 Authentication without cookies

- Sign-in and refresh are plain JSON: `POST /api/v1/core/auth/login` returns `accessToken` (15 minutes) and `refreshToken`; `POST /api/v1/core/auth/refresh` with `{ "refreshToken": "..." }` returns a new pair and rotates the refresh token. Nothing uses cookies, `Set-Cookie` is never sent, and no request depends on a cookie jar, so a desktop app, a mobile app and a browser behave the same.
- Store the refresh token in the platform's secure storage (Keychain, Keystore, secure storage plugin; for a browser app prefer memory or an HttpOnly session you control in your own backend-for-frontend). Send `Authorization: Bearer <accessToken>` on every call.
- Refresh when `accessTokenExpiresAtUtc` is near, and once on a `401 SESSION_EXPIRED`. Use each refresh token once: reusing a rotated one answers `401 INVALID_REFRESH_TOKEN` and revokes the whole token family, so serialize refreshes in the client (one in flight at a time, queue the other requests behind it).
- `401 SESSION_REVOKED` or `401 TENANT_DEACTIVATED` means the account or tenant was disabled: stop retrying and show the sign-in screen. A suspended or expired subscription is different: reads still work and only new activity answers `403 SUBSCRIPTION_INACTIVE`.
- Sign-in is limited per IP and per identifier (`429 TOO_MANY_REQUESTS`, `429 LOGIN_LOCKED`).

### 8.2 Web origins and CORS

- A web client must be served from an origin listed in `Cors:AllowedOrigins` (environment variable `CORS__ALLOWEDORIGINS__0`, `__1`, ...); Development accepts every origin. Preflight requests for any method and header are answered.
- Credentials mode is allowed but not needed (no cookies).
- Response headers exposed to browser code: `Idempotent-Replayed`, `Api-Version`, `Location`, `Content-Disposition` (download file name of a PDF), `Retry-After`.
- SignalR from a browser uses the same origin rule and the `access_token` query string ([SignalR_Contract.md](SignalR_Contract.md)).
- Desktop and mobile clients are not subject to CORS.

### 8.3 Offline operation

Desk and tablet apps that must work without a connection use the offline sync API, documented in section 3.8, and built from the same routes the online client uses:

1. Download and keep current a local copy of the tenant's data with the change feeds under `/api/hospital-bookings/sync/...` (centers, departments, schedule slots, bookings; per patient the clinical visits and prescriptions for doctors and nurses). Each feed returns changes oldest first after an opaque `cursor`, with tombstones for deleted records and server timestamps; page until `hasMore` is false and poll with the stored `nextCursor`.
2. While offline, queue every change as the HTTP call it would have been, with a client-generated operation id, a client-generated `Idempotency-Key`, and a client-generated record id where the create supports one (walk-in booking, clinical visit, prescription item).
3. When back online, upload the queue in order with `POST /api/v1/sync/batch` (1 to 100 operations). Each operation returns `Applied`, `Duplicate`, `Conflict`, `Rejected` or `Failed`; resend `Failed` operations with the same keys, show `Conflict` and `Rejected` to the user. A lost response is safe: resend the same batch and every finished operation answers `Duplicate`.
4. Printing works offline when the client renders its own documents from locally known data; a receipt for a payment that already happened is fetched as JSON once online.

Both `/api/v1/...` and `/api/...` paths are accepted in a batch (section 1.4). Login, refresh and the batch route itself are never part of a batch.

### 8.4 Printable documents: JSON for the client, PDF for the server

Every printable document (queue ticket, payment receipt, visit report, prescription) has two representations with the same access rules (section 3.7, "Printable documents"):

- **Structured JSON** with `sections` for any layout and a ready **thermal layout** (`thermalLines` of at most `thermalColumns` characters, `?columns=48` for 80 mm and `?columns=32` for 58 mm paper). A Flutter desktop or web reception app prints these lines to an ESC/POS or browser printer, or renders the sections in its own template and language (including Arabic and right-to-left layouts).
- **Server-rendered PDF** (`.pdf` route), A4, Latin text, for download, email and printing from any device without client-side rendering code.

The invoice document will come with the `Accounting` module.

### 8.5 Idempotency and retries for every client

Send an `Idempotency-Key` (8 to 128 characters; a GUID is fine) on every `POST`, `PUT`, `PATCH` and `DELETE`, generate it once per user action and reuse it for every retry of that action. A retry returns the original response with `Idempotent-Replayed: true`. Details: section 3.8.

### 8.6 Code generation and checking

- Generate clients from `/swagger/v1/swagger.json`; every operation carries its authorization requirements and error codes (section 1.5).
- Branch on `code`, never on `message`; treat unknown codes as their status class ([API_Error_Catalog.md](API_Error_Catalog.md)).
- Use the Postman collection in `docs/api-collection/` as a reference sequence for each flow.

---

## 9. Planned API (Phase 4 design, not built)

> [!WARNING]
> Every slice of this section is built (9.1 in task 09, 9.2 in task 10, 9.3 in task 11, 9.4 in task 12, 9.5 in task 13, 9.6 in task 14, 9.7 in task 15); what remains is the record of each slice. It is the route design from task 08-design-phase4, so the web and mobile teams can plan screens. Routes are shown in canonical `/api/v1` form, and request and response details are final only when a slice ships and moves its routes into section 3. Behavior: `docs/Architecture.md` section 9. Planned error codes join `ErrorCatalog` and `docs/API_Error_Catalog.md` in the slice that introduces them.

**Rules for every slice** (sections 1.4, 3.8 and 8):
- **Compatibility.** Every existing route keeps working. Changes to existing requests and responses are additive only; the compatibility adapters are listed below.
- **Idempotency.** Every change honors `Idempotency-Key`, except the routes marked "no idempotency" below, whose responses carry a secret or tokens.
- **Client ids.** Routes marked "client id" accept a client-generated GUID; an id that already exists returns `409 DUPLICATE_RESOURCE`.
- **SignalR.** No new hub methods or events are planned. New notification types arrive through `ReceiveNotification`.
- **Postman collection.** Each slice adds its main flows to `docs/api-collection/`.

### 9.1 Legal documents and consent (task 09): built

Built in task 09 and documented in sections 3.1 (register, login and refresh fields), 3.3 (clinical summary views), 3.7 (care team, history with history-sharing consent), 3.8 (client ids, feeds) and 3.9 (legal and consent routes). Error codes are in `docs/API_Error_Catalog.md`.

### 9.2 Platform billing, module gating and plan limits (task 10): built

Built in task 10 and documented in sections 2 (enums), 3.2 (tenant routes and the deprecated adapter), 3.3 (hiding a patient document), 3.6 (HEIC off by default, plan quotas) and 3.10 (billing routes, reports, module gating). Error codes are in `docs/API_Error_Catalog.md` (`MODULE_NOT_ENABLED`, `MODULE_DEPENDENCY_MISSING`, `MODULE_NOT_AVAILABLE`, `MODULE_PRICE_NOT_SET`, `MODULE_NOT_SUBSCRIBED`, `SUBSCRIPTION_PAYMENT_NOT_FOUND`, `PAYMENT_ALREADY_VOIDED`, `PLAN_NOT_FOUND`). Beyond the design: `GET /api/v1/admin/billing/module-prices/history`, `GET /api/v1/admin/tenants/{tenantId}/subscription/payments` and `GET /api/v1/tenant/subscription/payments`.

### 9.3 Platform owner console (task 11): built

Built in task 11 and documented in section 3.11 (routes, row shapes, filters, sorts, exports). Error codes are in `docs/API_Error_Catalog.md` (`SUBSCRIBER_NOT_FOUND`, `CONTACT_NOT_FOUND`, `EXPORT_TOO_LARGE`). Beyond the design: `atRisk` filter and `GET /api/v1/admin/console/reports/churn/export`.

### 9.4 Consultant commission and payouts (task 12): built

Built in task 12 and documented in sections 2 (enums), 3.2 (provisioning, account status, deprecated adapters), 3.3 (`COMMISSION_RATE_NOT_SET` at checkout), 3.5 (public consultant listing), 3.11 (console consultant rows and summary) and 3.12 (commission, ledger, payouts, statements, payout account, reports). Error codes are in `docs/API_Error_Catalog.md` (`CONSULTANT_SUSPENDED`, `COMMISSION_RATE_NOT_SET`, `PAYOUT_NOT_FOUND`, `PAYOUT_NOT_RESOLVABLE`, `STATEMENT_NOT_FOUND`, `PAYOUT_ACCOUNT_NOT_FOUND`). `PAYOUT_ACCOUNT_REQUIRED` was not needed: payouts skip consultants without an account. Beyond the design: `GET /api/v1/admin/consultants/{id}/commission`, `GET /api/v1/admin/reports/payouts`, `GET /api/v1/admin/reports/consultant-balances`; `DELETE .../payout-hold` takes the reason as a query parameter.

### 9.5 Devices, branch sessions and notification channels (task 13): built

Built in task 13 and documented in sections 2 (enums), 3.1 (login, refresh and logout fields, `select-branch`), 3.13 (devices, sessions, branch activity report) and 3.14 (push tokens, preferences, templates, delivery counts). Error codes are in `docs/API_Error_Catalog.md` (`DEVICE_KEY_INVALID`, `DEVICE_REVOKED`, `DEVICE_TENANT_MISMATCH`, `DEVICE_NOT_FOUND`, `BRANCH_NOT_FOUND`, `BRANCH_SWITCH_NOT_ALLOWED`, `SESSION_NOT_FOUND`, `PUSH_TOKEN_INVALID`). Beyond the design: `POST /api/v1/admin/notifications/templates`, and the codes `PUSH_TOKEN_NOT_FOUND` and `NOTIFICATION_TEMPLATE_NOT_FOUND`. A session signed out remotely or ended by a device revocation answers the existing `401 SESSION_REVOKED`.

### 9.6 Reporting engine (task 14): built

Built in task 14 and documented in section 2 (enums), section 3.15 (routes, query, responses, schedules, exports) and the notification types list (`REPORT_READY`). Error codes are in `docs/API_Error_Catalog.md` (`REPORT_NOT_FOUND`, `REPORT_QUERY_INVALID`, `SAVED_REPORT_NOT_FOUND`, `REPORT_EXPORT_NOT_FOUND`, `REPORT_EXPORT_NOT_READY`; `EXPORT_TOO_LARGE` is an export's failure code; `INVALID_DATE_RANGE` keeps its meaning). Beyond the design: `GET /api/v1/reports/exports`, `GET /api/v1/reports/exports/{exportId}/download` (the link moved from the status route), `GET /api/v1/reports/saved/{savedReportId}`, and the codes `REPORT_SCHEDULE_NOT_FOUND` and `REPORT_RECIPIENT_NOT_ALLOWED`. Drill-down rows carry no patient fields for any role, and research and clinical aggregate reports have no drill-down.

### 9.7 Basics and patient experience (task 15): built

Built in task 15 and documented in sections 2 (enums), 3.7 (receipt numbers on printable documents), 3.16 (every route) and 7. Error codes are in `docs/API_Error_Catalog.md` (`NATIONAL_ID_INVALID`, `ACTION_TOKEN_INVALID`, `PHOTO_NOT_SUPPORTED`, `PATIENT_MERGE_NOT_FOUND`, `CASH_DRAWER_SHIFT_NOT_FOUND`, `SCHEDULE_BLOCK_NOT_FOUND`, `WAITLIST_ENTRY_NOT_FOUND`, `POSSIBLE_DUPLICATE_PATIENT`, `PATIENT_MERGE_NOT_ALLOWED`, `PATIENT_ALREADY_MERGED`, `SLOT_BLOCKED`, `SLOT_OUTSIDE_WORKING_HOURS`, `CASH_DRAWER_SHIFT_ALREADY_OPEN`, `CASH_DRAWER_SHIFT_CLOSED`, `WAITLIST_ALREADY_JOINED`, `FOLLOW_UP_NOT_ELIGIBLE`, `FEEDBACK_ALREADY_SUBMITTED`, `FEEDBACK_NOT_ALLOWED`, `CHECK_IN_NOT_AVAILABLE`). All changes to existing routes are additive (new optional request fields, new response fields).

Task 15b (owner follow-ups) changed these contracts, documented in sections 2, 3.1, 3.3, 3.5, 3.6, 3.7, 3.13 and 3.16:
- **Breaking for clients that relied on them:** `GET /analytics/research` refuses `hospitalCenterId`, `specialty` and `bookingType` (`400 VALIDATION_ERROR`); a patient's request to a suspended consultant answers `400 CONSULTANT_UNAVAILABLE` instead of `403 CONSULTANT_SUSPENDED`, and a suspended consultant's calendar is empty for patients; staff views of the clinical summary show the national id masked; `PatientRegistryCard.maskedNationalId` and `.phone` may be null.
- **Additive:** passports with nationality at app and desk registration; `nationality` on patient search; family links and `dependentPatientId`; `GET /core/patients/me/dependents`; device `kind` and the queue display device feed; new response fields (`nationality`, `passportNumber`, `maskedPassportNumber`, `guardianPatientIds`, device `kind`).
- **New codes:** `IDENTITY_DOCUMENT_REQUIRED`, `PASSPORT_ALREADY_EXISTS`, `DEPENDENT_NOT_LINKED`, `GUARDIANSHIP_NOT_ELIGIBLE`, `DEPENDENT_ALREADY_LINKED`, `DEPENDENT_LINK_NOT_FOUND`, `DISPLAY_KEY_INVALID`, `DEVICE_NOT_FOR_SIGN_IN`.

Task 16b (owner follow-ups for family links), documented in sections 3.3 and 3.16 and `docs/SignalR_Contract.md`. All changes are additive:
- `POST /core/patients/me/dependents`: a guardian adds a new child from the app (new code `DEPENDENT_REQUIRES_DESK_VISIT`).
- `GET /core/patients/me/dependents` also lists children the guardian added (new fields `verifiedByDesk`, `createdByGuardian`), and `dependentPatientId` accepts them.
- Guardians receive their dependents' booking notifications; the guardian's copy has `dependentPatientId` in `metadataJson`.

Task 26b (consultations for a dependent child), documented in sections 3.3 and 3.6 and `docs/SignalR_Contract.md`. All changes are additive:
- `POST /consultations` accepts `dependentPatientId` with `dependentWeightKg` (required together); consultation responses add `isForDependent`, `actingGuardianPatientId`, `dependentWeightKg`, `dependentWeightRecordedAtUtc`, `dependentDateOfBirth`, `dependentAgeYears`, `dependentAgeMonths`.
- `GET /core/patients/me/dependents` adds `lastWeightKg` and `lastWeightRecordedAtUtc`; the consultant brief adds `patient.weightRecordedAtUtc` and shows `patient.weightKg` when a guardian recorded it.
- The acting guardian is the patient side of the consultation (checkout, fee approval, cancel, chat, attachments, video); a consultation the caller requested for a dependent appears in the caller's `GET /consultations` while the link is open.
- Consultation notifications of a dependent's consultation reach every guardian with an open link (`dependentPatientId` in `metadataJson`). New code `DEPENDENT_WEIGHT_INVALID` (aggregate guard; the validator answers `VALIDATION_ERROR` first).

---

## 10. Planned API: Inpatient, Price Lists and Chargeable Services (task 16 design; 10.1 built in task 19)

> [!WARNING]
> Apart from 10.1 (built in task 19, now section 3.17), nothing in this section is built. It is the route design from task 16-design-inpatient, so the web and mobile teams can plan the bed board, the nursing tablet app and the price list screens. Real order of the slices: 19, 17, 18. Behavior: `docs/Architecture.md` section 10. Request and response details are final only when a slice ships and moves its routes into section 3; planned error codes join `ErrorCatalog` and `docs/API_Error_Catalog.md` in the slice that introduces them.

**Rules for every route below:** canonical `/api/v1` form; tenant staff only unless a patient route is named (`SuperAdmin` has no inpatient route); while `Inpatient` is read-only every write on an open admission still works and new admissions and setup writes answer `403 SUBSCRIPTION_INACTIVE` (Architecture 10.1); module gate `Inpatient` (inpatient routes) or `HospitalBookings` (price list and billing routes); every change honors `Idempotency-Key` and can run inside `POST /api/v1/sync/batch` (no route here returns a secret); "client id" marks creates that accept a client-generated GUID (`409 DUPLICATE_RESOURCE` when it exists); another tenant's resource answers `404`; "RO" marks writes still allowed while the module is read-only (`AllowWhenModuleReadOnly`). No new SignalR methods or events: new notification types arrive through `ReceiveNotification`.

### 10.1 Price lists, payers and billing (task 19): built

Built in task 19: section 3.17 (routes, shapes and codes) and Architecture section 4.6. Extra routes beyond this design: `POST /api/v1/billing/price-lists/{priceListId}/make-default`, `GET /api/v1/billing/me/running-bills/Outpatient/{bookingId}` (the patient's own outpatient bill) and the price feeds `GET /api/v1/billing/sync/billable-services`, `/price-lists`, `/price-list-items`.

### 10.2 Inpatient setup, admissions, bed board and deposits (task 17): built in part

Built in task 17 and documented in section 3.18 (routes, shapes, codes). Still planned from this table: `reserve-bed` and `release-bed` on requests, ward shift assignments, the feeds of wards, rooms, requests, shift assignments and deposits, `PUT .../discharge-summary` (new versions after the order), and the reports `inpatient.bed-occupancy` and `inpatient.admissions`. Built differently: the request cancel route takes the admitting roles (the requester included); the discharge summary is read through `GET .../discharge-summary`; settings carry no shift pattern yet.

| Method and route | Roles | Notes |
|---|---|---|
| `GET/POST /api/v1/inpatient/room-types`, `PUT .../{roomTypeId}` | read: tenant staff; write: `TenantAdmin` | Code unique per tenant; optional `electiveDepositAmount` (used only when the tenant turned on `requireElectiveDeposit`) |
| `GET/POST /api/v1/inpatient/wards`, `PUT .../{wardId}` | read: tenant staff; write: `TenantAdmin` | `branchId` an active branch of the tenant (`404 BRANCH_NOT_FOUND`) |
| `POST /api/v1/inpatient/wards/{wardId}/rooms`, `PUT /api/v1/inpatient/rooms/{roomId}` | `TenantAdmin` | |
| `POST /api/v1/inpatient/rooms/{roomId}/beds`, `PUT /api/v1/inpatient/beds/{bedId}` | `TenantAdmin` | Deactivating an occupied or reserved bed `409 BED_IN_USE` |
| `POST /api/v1/inpatient/beds/{bedId}/mark-clean`, `/out-of-service`, `/back-in-service` | `TenantAdmin`, `Reception`, `Nurse` | RO; reason for out of service; `409 INVALID_STATUS_TRANSITION` |
| `GET /api/v1/inpatient/bed-board?branchId=` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | Architecture 10.4; no clinical fields |
| `GET/PUT /api/v1/inpatient/settings` | read: tenant staff; write: `TenantAdmin` | Shifts, census time, minimum charged days, `requireElectiveDeposit` (default `false`); audited |
| `POST /api/v1/inpatient/admission-requests` | `Doctor`, `Reception`, `TenantAdmin` | client id; `sourceBookingId` or `direct`; `admissionType` (`Elective` or `Emergency`, required); clinical fields only from a doctor; `409 ADMISSION_SOURCE_INVALID`, `404 DOCTOR_NOT_FOUND`, `404 PAYER_NOT_FOUND` |
| `GET /api/v1/inpatient/admission-requests`, `GET .../{requestId}` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | Paged; `clinicalReason` and `provisionalDiagnosisCode` only for `Doctor` and `Nurse` |
| `POST /api/v1/inpatient/admission-requests/{requestId}/reserve-bed`, `/release-bed`, `/cancel` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` (cancel: also the requester) | `409 BED_NOT_AVAILABLE`; reason for release and cancel |
| `POST /api/v1/inpatient/admissions` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | client id; `admissionRequestId` or direct (`patientId`, `attendingDoctorUserId`, `branchId`), `bedId`, `admissionType` (direct only; from the request otherwise), `expectedDischargeDate`, `payerId`, `overrideGenderPolicy` with `reason`, `initialDeposit` (`amount`, `method`, `provisionalReceiptReference`; `TenantAdmin` and `Reception` only); `409 BED_NOT_AVAILABLE`, `409 PATIENT_ALREADY_ADMITTED`, `409 WARD_GENDER_MISMATCH`, `409 ELECTIVE_DEPOSIT_REQUIRED` (an `Elective` admission into a room type with a required deposit, when the tenant turned the rule on; never for `Emergency`) |
| `GET /api/v1/inpatient/admissions`, `GET .../{admissionId}` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | Paged, filters `branchId`, `wardId`, `status`, `attendingDoctorUserId`; operational fields |
| `POST /api/v1/inpatient/admissions/{admissionId}/transfer` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | RO; client id; `toBedId`, `reason`; same branch only (`409 TRANSFER_NOT_ALLOWED`) |
| `PUT /api/v1/inpatient/admissions/{admissionId}/attending-doctor` | `TenantAdmin`, `Reception`, the attending doctor | RO; audited |
| `POST /api/v1/inpatient/admissions/{admissionId}/care-team`, `DELETE .../care-team/{memberId}` | the attending doctor (doctors and nurses), `TenantAdmin`, `Reception` (nurses only) | RO; client id |
| `POST /api/v1/inpatient/admissions/{admissionId}/discharge-order`, `DELETE .../discharge-order` | `Doctor` in the care team | RO; type, summary, discharge medications, follow-up |
| `PUT /api/v1/inpatient/admissions/{admissionId}/discharge-summary` | `Doctor` in the care team | RO; new version of the summary |
| `POST /api/v1/inpatient/admissions/{admissionId}/discharge` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | RO; `dischargedAtUtc`; AMA by a nurse without an order; `Death` doctor only; `409 INVALID_STATUS_TRANSITION` |
| `POST /api/v1/inpatient/admissions/{admissionId}/cancel` | `TenantAdmin`, `Reception` | Admitted in error, reason; `409 ADMISSION_CANCEL_NOT_ALLOWED` |
| `GET /api/v1/inpatient/admissions/{admissionId}/history` | `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | Admission history rows |
| `POST /api/v1/inpatient/admissions/{admissionId}/deposits`, `GET .../deposits` | `TenantAdmin`, `Reception` | RO; client id; `amount`, `method`, `provisionalReceiptReference`; returns the receipt number |
| `GET /api/v1/inpatient/deposits/{depositId}/receipt`, `/receipt.pdf` | `TenantAdmin`, `Reception` | Deposit receipt (`PrintableDocument` and PDF) |
| `POST /api/v1/inpatient/admissions/{admissionId}/deposit-refunds` | `TenantAdmin`; `Reception` in `ReceptionAllowed` mode | RO; client id; after discharge or cancellation; at most deposits minus refunds minus unpaid on-account charges; `409 DEPOSIT_REFUND_NOT_ALLOWED`, `409 DEPOSIT_REFUND_EXCEEDS_BALANCE`, `409 DEPOSIT_REFUND_UNPAID_CHARGES` (`overrideUnpaidCharges`: `TenantAdmin` only) |
| `GET/POST /api/v1/inpatient/wards/{wardId}/shift-assignments`, `DELETE .../{assignmentId}` | read: `TenantAdmin`, `Nurse`, `Doctor`; write: `TenantAdmin`, the ward's nurse in charge | RO; client id; `404 SHIFT_NOT_DEFINED` for an unknown shift code |
| `GET /api/v1/inpatient/patients/me/admissions` | `Patient` | Own admissions; discharge summary after discharge; never vitals, notes, bed, deposits or bill. With `dependentPatientId` (open task 15b link, else `403 DEPENDENT_NOT_LINKED`): a minor's admissions as status rows (status, branch, ward, admitted and discharged times), open ones included; an adult dependent's open admissions are never listed; no summary, bed, deposit or bill |
| `GET /api/v1/inpatient/sync/wards`, `/rooms`, `/beds`, `/admissions`, `/admission-requests`, `/ward-shift-assignments`, `/deposits` | per Architecture 10.8 | Change feeds (`branchId`, `wardId` scopes) |

Changes to existing routes (additive): `GET /api/v1/core/me` gains `modules` (name and access of the caller's tenant), so clients show the admission option only when `Inpatient` is `Enabled`. Cash drawer reports and closing totals include deposits and deposit refunds (new `deposits` and `depositRefunds` fields). New reports `inpatient.bed-occupancy` and `inpatient.admissions`.

### 10.3 Inpatient clinical records (task 18): built in part

Built in task 18 with different routes: see section 3.19 (the built routes and codes replace the planned ones below). Still planned from this table: per-tenant `early-warning-policy`, the admission-level SpO2 scale setting, the ward medication round, the downtime report, the per-admission clinical feeds and the three quality reports.

Every clinical route requires `Doctor` or `Nurse` with the care relationship of Architecture 10.6 (`403 FORBIDDEN` otherwise; another tenant's admission `404 ADMISSION_NOT_FOUND`), every write is RO and takes a client id plus `recordedOnDeviceAtUtc`, and every list or feed page with records is audited.

| Method and route | Writers | Notes |
|---|---|---|
| `GET/POST /api/v1/inpatient/admissions/{admissionId}/vitals` | `Nurse`, `Doctor` | The response carries the server score, band and `earlyWarningPolicyReviewed` |
| `PUT /api/v1/inpatient/admissions/{admissionId}/early-warning-settings` | `Doctor` in the care team | SpO2 scale, exclusion with reason |
| `GET /api/v1/inpatient/admissions/{admissionId}/early-warning-alerts`, `POST /api/v1/inpatient/early-warning-alerts/{alertId}/acknowledge` | acknowledge: `Doctor` | `409 EWS_ALERT_ALREADY_ACKNOWLEDGED` |
| `GET/PUT /api/v1/inpatient/early-warning-policy` | read: `TenantAdmin`, `Doctor`, `Nurse`; write: `TenantAdmin` | New version per change, clinical sign-off fields; audited |
| `GET/POST /api/v1/inpatient/admissions/{admissionId}/medication-orders` | `Doctor` in the care team | `404 BILLABLE_SERVICE_NOT_FOUND` for an unknown `priceListCode` |
| `POST /api/v1/inpatient/medication-orders/{orderId}/discontinue` | `Doctor` in the care team | Reason; `409 MEDICATION_ORDER_NOT_ACTIVE` |
| `GET /api/v1/inpatient/admissions/{admissionId}/medication-doses?from=&to=` | read | Derived dose status |
| `GET /api/v1/inpatient/wards/{wardId}/medication-round?at=` | read (ward relationship) | Due and overdue doses of the ward |
| `POST /api/v1/inpatient/medication-orders/{orderId}/administrations` | `Nurse`, `Doctor` | `doseId`, outcome, scan flags, `witnessUserId`, `recordedOffline`, `acknowledgeDuplicate` with reason; `409 DOSE_ALREADY_GIVEN`, `409 PRN_INTERVAL_NOT_REACHED`, `409 PRN_MAX_DOSES_REACHED`, `400 WITNESS_REQUIRED`, `400 WITNESS_INVALID`, `409 MEDICATION_ORDER_NOT_ACTIVE` |
| `GET /api/v1/inpatient/wards/{wardId}/safety-flags`, `POST /api/v1/inpatient/safety-flags/{flagId}/review` | review: `Doctor`, the ward's nurse in charge | `409 SAFETY_FLAG_ALREADY_REVIEWED` |
| `GET/POST /api/v1/inpatient/admissions/{admissionId}/procedures` | `Doctor`, `Nurse` | Service code of type `InpatientProcedure` |
| `GET/POST /api/v1/inpatient/admissions/{admissionId}/consumables` | `Doctor`, `Nurse` | Service code of type `Consumable`, quantity |
| `GET/POST /api/v1/inpatient/admissions/{admissionId}/notes` | `Nurse` (`Nursing`), `Doctor` (`DoctorProgress`) | |
| `POST /api/v1/inpatient/clinical-records/{recordId}/corrections` | the record's kind of writer | `reason` `EnteredInError` or `Amended`, replacement content; `404 CLINICAL_RECORD_NOT_FOUND`, `409 RECORD_ALREADY_CORRECTED` |
| `GET/POST /api/v1/inpatient/admissions/{admissionId}/tasks`, `POST /api/v1/inpatient/tasks/{taskId}/complete`, `/cancel` | `Nurse`, `Doctor` | `404 TASK_NOT_FOUND` |
| `POST /api/v1/inpatient/wards/{wardId}/handovers` | `Nurse` assigned to the ward | client id; creates the draft with generated entries |
| `GET /api/v1/inpatient/handovers/{sessionId}`, `PUT .../entries/{entryId}` | outgoing nurse (edit while `Draft`) | SBAR text |
| `POST /api/v1/inpatient/handovers/{sessionId}/give`, `/acknowledge` | give: outgoing nurse; acknowledge: the receiving nurse only | `409 HANDOVER_ALREADY_ACKNOWLEDGED`, `404 HANDOVER_NOT_FOUND` |
| `GET /api/v1/inpatient/wards/{wardId}/downtime-report`, `.pdf` | read (ward relationship) | Audited |
| `GET /api/v1/inpatient/sync/admissions/{admissionId}/{collection}` | read | Collections in Architecture 10.8 |

New reports: `inpatient.ews-response`, `inpatient.medication-safety`, `inpatient.handover-compliance`.

### 10.4 Planned error codes

Task 19 (built, in `ErrorCatalog` and `docs/API_Error_Catalog.md`): `PRICE_NOT_SET`, `PRICE_LIST_NOT_FOUND`, `PRICE_LIST_IN_USE`, `BILLABLE_SERVICE_NOT_FOUND`, `PAYER_NOT_FOUND`, `ENCOUNTER_NOT_FOUND`. Task 17: `WARD_NOT_FOUND`, `ROOM_NOT_FOUND`, `ROOM_TYPE_NOT_FOUND`, `BED_NOT_FOUND`, `BED_NOT_AVAILABLE`, `BED_IN_USE`, `ADMISSION_REQUEST_NOT_FOUND`, `ADMISSION_SOURCE_INVALID`, `ADMISSION_NOT_FOUND`, `PATIENT_ALREADY_ADMITTED`, `WARD_GENDER_MISMATCH`, `TRANSFER_NOT_ALLOWED`, `ADMISSION_CANCEL_NOT_ALLOWED`, `ELECTIVE_DEPOSIT_REQUIRED`, `DEPOSIT_NOT_FOUND`, `DEPOSIT_REFUND_NOT_ALLOWED`, `DEPOSIT_REFUND_EXCEEDS_BALANCE`, `SHIFT_NOT_DEFINED`, `SHIFT_ASSIGNMENT_NOT_FOUND`. Task 18: `MEDICATION_ORDER_NOT_FOUND`, `MEDICATION_ORDER_NOT_ACTIVE`, `DOSE_NOT_FOUND`, `DOSE_ALREADY_GIVEN`, `PRN_INTERVAL_NOT_REACHED`, `PRN_MAX_DOSES_REACHED`, `WITNESS_REQUIRED`, `WITNESS_INVALID`, `CLINICAL_RECORD_NOT_FOUND`, `RECORD_ALREADY_CORRECTED`, `EWS_ALERT_NOT_FOUND`, `EWS_ALERT_ALREADY_ACKNOWLEDGED`, `SAFETY_FLAG_NOT_FOUND`, `SAFETY_FLAG_ALREADY_REVIEWED`, `TASK_NOT_FOUND`, `HANDOVER_NOT_FOUND`, `HANDOVER_ALREADY_ACKNOWLEDGED`. Existing codes keep their meaning (`INVALID_STATUS_TRANSITION`, `DOCTOR_NOT_FOUND`, `BRANCH_NOT_FOUND`, `BOOKING_NOT_FOUND`, `MODULE_NOT_ENABLED`, `SUBSCRIPTION_INACTIVE`, `DUPLICATE_RESOURCE`, `CONCURRENCY_CONFLICT`).

## 11. Planned API: Pharmacy Marketplace (task 20 design; planned, not built)

> [!NOTE]
> None of these routes exist yet. Behavior, states and access rules: `docs/Architecture.md` section 11. Patient and pharmacy routes live under `/api/v1/pharmacy-marketplace`, platform routes under `/api/v1/admin`. Creating writes accept a client id or an `Idempotency-Key` (section 9.0 item 3). Lists use `pageNumber` and `pageSize` and return `PagedResult<T>`. Errors use `ErrorResponse`. Patient routes need `PatientOnly`; pharmacy routes need the pharmacy roles named below and the caller's partner; platform routes need `SuperAdmin`.

### 11.1 Partners, branches, staff, documents, catalog and offers (task 21)

| Route | Who | Notes |
|---|---|---|
| `POST /api/v1/admin/pharmacy-partners` | `SuperAdmin` | Creates the pharmacy tenant, partner, first `PharmacyOwner` and first commission rate (`commissionPercent` required); audited |
| `GET /api/v1/admin/pharmacy-partners`, `GET .../{partnerId}` | `SuperAdmin` | Filter `status`; verification queue = `status=UnderReview` |
| `POST /api/v1/admin/pharmacy-partners/{partnerId}/verify`, `/reject`, `/suspend`, `/reinstate` | `SuperAdmin` | Reason required except verify; `409 PHARMACY_VERIFICATION_INCOMPLETE` lists the missing items as codes |
| `POST /api/v1/admin/pharmacy-documents/{documentId}/approve`, `/reject` | `SuperAdmin` | Reject needs a reason |
| `PUT`, `GET /api/v1/admin/pharmacy-partners/{partnerId}/commission` | `SuperAdmin` | Rate history, effective now or later, reason required |
| `GET /api/v1/pharmacy-marketplace/partner` | pharmacy staff | Own partner, status, missing items for verification |
| `PUT /api/v1/pharmacy-marketplace/partner` | `PharmacyOwner` | Contact data, `acceptsCash` |
| `POST /api/v1/pharmacy-marketplace/partner/submit` | `PharmacyOwner` | `PendingDocuments`, `Rejected` or `DocumentsExpired` -> `UnderReview` |
| `POST /api/v1/pharmacy-marketplace/documents/uploads` | `PharmacyOwner` | Returns a pre-signed upload ticket (task 07 flow), then `POST .../documents` with type, number, dates, optional `branchId`, `fileId`; `GET .../documents`; `GET .../documents/{id}/link` (owner and `SuperAdmin`) |
| `GET`, `POST /api/v1/pharmacy-marketplace/branches`, `PUT .../branches/{branchId}`, `PUT .../branches/{branchId}/hours` | read: staff; write: `PharmacyOwner` | Location, radius, fee, minimum, estimated minutes, pickup, active |
| `GET`, `POST /api/v1/pharmacy-marketplace/staff`, `POST .../staff/{userId}/deactivate` | `PharmacyOwner` | Roles `PharmacyPharmacist` (syndicate number required) and `PharmacyAssistant` |
| `GET /api/v1/pharmacy-marketplace/catalog?search=&controlled=&prescriptionOnly=` | any signed-in user | Active items; withdrawn items only with `includeWithdrawn=true` for pharmacy staff and `SuperAdmin` |
| `GET /api/v1/pharmacy-marketplace/catalog/{itemId}/generics` | any signed-in user | Same active ingredients, strength and form |
| `POST /api/v1/admin/drug-catalog/imports` | `SuperAdmin` | Stages a version from the configured `IDrugCatalogSource`; `503 CATALOG_SOURCE_NOT_CONFIGURED` outside Development; `409 CATALOG_IMPORT_IN_PROGRESS` |
| `GET /api/v1/admin/drug-catalog/imports`, `GET .../{versionId}`, `GET .../{versionId}/rows?outcome=` | `SuperAdmin` | Summary counts and rows |
| `POST /api/v1/admin/drug-catalog/imports/{versionId}/publish`, `/discard` | `SuperAdmin` | `409 CATALOG_VERSION_NOT_STAGED` |
| `GET`, `POST /api/v1/pharmacy-marketplace/branches/{branchId}/offers`, `PUT .../offers/{offerId}` | pharmacy staff | Catalog item or product, price, in stock, quantity, active; `409 PRICE_ABOVE_OFFICIAL`, `409 CONTROLLED_MEDICINE_NOT_ORDERABLE`, `409 CATALOG_ITEM_WITHDRAWN` |
| `GET`, `POST /api/v1/pharmacy-marketplace/products`, `PUT .../products/{productId}`, `POST .../products/{productId}/photo-upload` | `PharmacyOwner`, `PharmacyPharmacist`, `PharmacyAssistant` | `409 PRODUCT_IS_MEDICINE` |
| `POST /api/v1/admin/pharmacy-products/{productId}/hide` | `SuperAdmin` | Reason required |
| Owner console `GET /api/admin/console/subscribers?type=Pharmacy` | `SuperAdmin` | Existing route (and its export); rows now come from `IPharmacyPartnerReader` (status, branches, verified at, created at; task 22 adds commission percent and cash debt) |

### 11.2 Orders, payments and money (task 22)

| Route | Who | Notes |
|---|---|---|
| `GET /api/v1/pharmacy-marketplace/me/prescriptions?dependentPatientId=` | `PatientOnly` (guardian with an open link for a dependent) | Orderable platform prescriptions with items, auto-matched catalog item, controlled marker and fill state |
| `POST /api/v1/pharmacy-marketplace/orders` | `PatientOnly` | Draft: `source`, `prescriptionId` (+ `sourceModule`), `items` (catalog item or product with quantity), `dependentPatientId`, `clientId`; `409 PRESCRIPTION_REQUIRED`, `409 PRESCRIPTION_ALREADY_FILLED`, `409 PRESCRIPTION_EXPIRED`, `409 CONTROLLED_MEDICINE_NOT_ORDERABLE`, `404 PRESCRIPTION_NOT_FOUND` |
| `POST /api/v1/pharmacy-marketplace/orders/{orderId}/photo-upload` | order's patient or guardian | Draft only; pre-signed upload ticket, then confirm |
| `GET /api/v1/pharmacy-marketplace/pharmacies/search?orderId=&lat=&lng=&fulfillment=` | order's patient or guardian | Branches with availability `Full` or `Partial`, items total, delivery fee, minimum order, estimated minutes, distance, `cashAvailable` |
| `POST /api/v1/pharmacy-marketplace/orders/{orderId}/submit` | order's patient or guardian | `branchId`, `fulfillment`, delivery details, `paymentMethod`, `consentToShare` (must be `true`); legal acceptance of `PharmacyOrderingTerms`; `400 PRESCRIPTION_SHARE_CONSENT_REQUIRED`, `409 CASH_NOT_AVAILABLE`, `409 PHARMACY_NOT_AVAILABLE`, `409 OUTSIDE_DELIVERY_AREA`, `409 BELOW_MINIMUM_ORDER`, `409 ROUTING_ATTEMPTS_EXCEEDED` |
| `POST /api/v1/pharmacy-marketplace/orders/{orderId}/changes/approve`, `/decline` | order's patient or guardian | While `SubstitutionProposed` |
| `POST /api/v1/pharmacy-marketplace/orders/{orderId}/checkout` | order's patient or guardian | Card only, `AwaitingPayment`; amount loaded server-side; `409 PAYMENT_WINDOW_EXPIRED` |
| `POST /api/v1/pharmacy-marketplace/orders/{orderId}/cancel` | order's patient or guardian | Until `Preparing`; card refunded in full |
| `GET /api/v1/pharmacy-marketplace/me/orders?dependentPatientId=`, `GET .../orders/{orderId}`, `GET .../orders/{orderId}/receipt` | order's patient or guardian | History, detail with history rows, `PrintableDocument` receipt |
| `POST /api/v1/pharmacy-marketplace/orders/{orderId}/reorder` | order's patient or guardian | New draft with the catalog lines and products; used prescription lines dropped with `droppedLines` |
| `GET /api/v1/pharmacy-marketplace/pharmacy/orders/queue?branchId=&status=&changedSince=` | pharmacy staff | Polled queue |
| `GET /api/v1/pharmacy-marketplace/pharmacy/orders/{orderId}` | pharmacy staff of the routed or accepting partner | `PharmacyOrderView` only (Architecture 11.6); `GET .../prescription-photo-link` audited |
| `POST .../pharmacy/orders/{orderId}/lines/{lineId}/map`, `/remove`, `/quantity`, `/substitute`, `POST .../propose-changes` | `PharmacyPharmacist` | Audited; `409 CONTROLLED_MEDICINE_NOT_ORDERABLE`, `409 QUANTITY_ABOVE_PRESCRIBED` |
| `POST .../pharmacy/orders/{orderId}/accept`, `/reject` | `PharmacyPharmacist` | Accept: `409 ORDER_LINES_UNCONFIRMED`; reject: `reasonCode`, `reasonText` |
| `POST .../pharmacy/orders/{orderId}/preparing`, `/out-for-delivery`, `/ready-for-pickup`, `/delivered`, `/picked-up`, `/delivery-failed`, `/cancel` | pharmacy staff | `delivered` and `picked-up` take `originalPrescriptionSeen`; `cancel` and `delivery-failed` need a reason |
| `GET`, `PUT /api/v1/pharmacy-marketplace/pharmacy/payout-account` | `PharmacyOwner` | Last 4 only; audited and notified |
| `GET /api/v1/pharmacy-marketplace/pharmacy/balance`, `GET .../statements`, `GET .../statements/{id}/print`, `.pdf` | `PharmacyOwner` | Pending, available, cash debt, limit, cash paused, next run |
| `GET /api/v1/pharmacy-marketplace/pharmacy/reports/summary?from=&to=&branchId=` | `PharmacyOwner`, `PharmacyPharmacist` | Architecture 11.10 |
| `PUT /api/v1/admin/pharmacy-partners/{partnerId}/debt-limit`, `POST .../settlements`, `POST .../adjustments`, `POST`, `DELETE .../payout-hold` | `SuperAdmin` | Audited; reason or transfer reference required |
| `GET /api/v1/admin/pharmacy-payouts`, `POST /api/v1/admin/pharmacy-payouts/{payoutId}/resolve` | `SuperAdmin` | Resolve `Paid` or `Failed`, audited |
| `GET /api/v1/admin/reports/pharmacy-marketplace?from=&to=`, `GET /api/v1/admin/reports/pharmacy-partners?from=&to=` | `SuperAdmin` | Aggregates only, no patient data |

New notification types (through the existing `ReceiveNotification` event): `PHARMACY_VERIFICATION_UPDATED`, `PHARMACY_DOCUMENT_EXPIRING`, `PHARMACY_DOCUMENT_EXPIRED`, `PHARMACY_OFFERS_REPRICED` (task 21); `PHARMACY_ORDER_RECEIVED`, `PHARMACY_ORDER_UPDATED`, `PHARMACY_DEBT_WARNING`, `PHARMACY_CASH_PAUSED` (task 22), category `PharmacyOrders`.

### 11.3 Planned error codes

Task 21: `PHARMACY_PARTNER_NOT_FOUND`, `PHARMACY_NOT_ACTIVE`, `PHARMACY_VERIFICATION_INCOMPLETE`, `PHARMACY_BRANCH_NOT_FOUND`, `PHARMACY_DOCUMENT_NOT_FOUND`, `PHARMACY_STAFF_NOT_FOUND`, `SYNDICATE_NUMBER_REQUIRED`, `COMMISSION_RATE_NOT_SET` (existing code, reused), `CATALOG_ITEM_NOT_FOUND`, `CATALOG_ITEM_WITHDRAWN`, `CATALOG_SOURCE_NOT_CONFIGURED`, `CATALOG_IMPORT_IN_PROGRESS`, `CATALOG_VERSION_NOT_FOUND`, `CATALOG_VERSION_NOT_STAGED`, `OFFER_NOT_FOUND`, `PRICE_ABOVE_OFFICIAL`, `CONTROLLED_MEDICINE_NOT_ORDERABLE`, `PRODUCT_NOT_FOUND`, `PRODUCT_IS_MEDICINE`. Task 22: `PHARMACY_ORDER_NOT_FOUND`, `PRESCRIPTION_NOT_FOUND`, `PRESCRIPTION_REQUIRED`, `PRESCRIPTION_EXPIRED`, `PRESCRIPTION_ALREADY_FILLED`, `PRESCRIPTION_SHARE_CONSENT_REQUIRED`, `PHARMACY_NOT_AVAILABLE`, `OUTSIDE_DELIVERY_AREA`, `BELOW_MINIMUM_ORDER`, `CASH_NOT_AVAILABLE`, `ROUTING_ATTEMPTS_EXCEEDED`, `ORDER_LINES_UNCONFIRMED`, `QUANTITY_ABOVE_PRESCRIBED`, `PAYMENT_WINDOW_EXPIRED`, `PHARMACY_PAYOUT_NOT_FOUND`, `PAYOUT_ACCOUNT_NOT_FOUND` (existing code, reused). Existing codes keep their meaning (`INVALID_STATUS_TRANSITION`, `AMOUNT_MISMATCH`, `LEGAL_ACCEPTANCE_REQUIRED`, `DUPLICATE_RESOURCE`, `CONCURRENCY_CONFLICT`). They join `ErrorCatalog` and `docs/API_Error_Catalog.md` when built.

## 12. Planned API: Hospital Pharmacy and Inventory (task 27 design; planned, not built)

Design in `docs/Architecture.md` section 12 (access matrix in 12.12). Every route is under `/api/v1/pharmacy`, requires the `Pharmacy` module (`403 MODULE_NOT_ENABLED` otherwise, existing gating), is tenant-scoped through `PharmacyAccessGuard`, takes `Idempotency-Key` or `clientId` on creating writes, and pages lists with `PagedResult<T>`. Quantities are sent with a unit (`unit` must be the base unit or a pack unit of the item) and returned in base units.

### 12.1 Core stock (task 28a)

| Route | Roles | Notes |
|---|---|---|
| `GET`, `POST /stores`, `PUT /stores/{id}` | `TenantAdmin`, `PharmacyManager` (write); pharmacy roles (read) | Ward store maps one `wardId` |
| `GET /catalog/drugs?search=` | pharmacy roles | Through `IDrugCatalogReader` |
| `GET`, `POST /items`, `PUT /items/{id}`, `POST /items/{id}/units`, `PUT /items/{id}/store-settings/{storeId}` | `TenantAdmin`, `PharmacyManager` (write) | Medicine needs `drugCatalogItemId`; controlled flag from the catalog |
| `GET`, `POST /suppliers`, `PUT /suppliers/{id}` | `TenantAdmin`, `PharmacyManager` | |
| `POST /purchase-orders`, `POST .../{id}/approve`, `POST .../{id}/cancel`, `GET /purchase-orders` | create: `PharmacyManager`, `HospitalPharmacist`, `StoreKeeper`; approve: `TenantAdmin`, `PharmacyManager` | |
| `POST /goods-receipts`, `POST /goods-receipts/{id}/post` | `PharmacyManager`, `HospitalPharmacist`, `StoreKeeper` | Batch and expiry per line; short shelf life needs a reason |
| `POST /supplier-returns`, `POST .../{id}/post` | same | |
| `POST /transfers`, `POST .../{id}/dispatch`, `POST .../{id}/receive`, `POST .../{id}/cancel` | same | Between branches: main stores and pharmacies only |
| `POST /adjustments`, `POST .../{id}/approve`, `POST .../{id}/post` | create: keepers; approve: `PharmacyManager` or `TenantAdmin` (not the creator) | Reason required |
| `POST /stock-counts`, `PUT .../{id}/lines`, `POST .../{id}/submit`, `POST .../{id}/approve`, `POST .../{id}/reject` | count: keepers (and ward nurses for ward stores); approve: `PharmacyManager`, `TenantAdmin` above the threshold | Counters never see system quantities |
| `GET /stores/{id}/balances`, `GET /items/{id}/stock-card?storeId=&from=&to=` | pharmacy roles | |
| `GET /reports/stock-valuation`, `/reports/expiry`, `/reports/purchases`, `/reports/count-variances` | `TenantAdmin`, `PharmacyManager`, `HospitalPharmacist`, `StoreKeeper` | Report engine sources `pharmacy.stock`, `pharmacy.expiry`, `pharmacy.purchases`, `pharmacy.counts` |

### 12.2 Ward stock, controlled drugs and reports (task 28b)

| Route | Roles | Notes |
|---|---|---|
| `POST /ward-requisitions` (offline-capable), `POST .../{id}/approve`, `.../dispatch`, `.../receive` (offline-capable), `.../reject` | submit and receive: ward `Nurse` in charge; approve and dispatch: `PharmacyManager`, `HospitalPharmacist` | Empty-return items capped by returned empties; `emptiesOverride` with reason for `PharmacyManager` |
| `POST /patient-issues`, `POST /patient-issues/{id}/return` | `PharmacyManager`, `HospitalPharmacist` | Publishes or voids the charge |
| `POST /empty-returns` (offline-capable), `POST .../{id}/confirm`, `.../dispute` | return: `Nurse`; confirm: `HospitalPharmacist`, `PharmacyManager` | Broken or wasted needs `witnessUserId` |
| `GET /wards/{wardId}/empties` | ward nurses, pharmacy roles | Outstanding per item and nurse |
| `POST /controlled/{storeId}/balance-checks`, `POST /controlled/discrepancies/{id}/resolve`, `POST /controlled/destructions` | pharmacy roles; resolve: `PharmacyManager` | Witness required; destruction two witnesses |
| `GET /controlled/{storeId}/register?itemId=&from=&to=`, `GET .../register.pdf` | `TenantAdmin`, `PharmacyManager`, `HospitalPharmacist`; ward nurse for own ward store | Audited `PrintControlledRegister` |
| `GET /sync/items`, `/sync/ward-balances?wardId=`, `/sync/ward-empties?wardId=` | ward nurses, pharmacy roles | Cursor change feeds |
| `GET /reports/consumption`, `/reports/batch-trace`, `/reports/movers`, `/reports/abc`, `/reports/reorder`, `/reports/empties` | as 12.12 | Patient-level rows only to bill-reading roles, audited |

Inpatient changes (task 28b): medication order and consumable requests accept an optional `stockItemId`; administration responses show `chargedBy` (`Inpatient` or `Pharmacy`).

New notification types: `STOCK_SHORTFALL`, `CONTROLLED_DISCREPANCY`, `STOCK_BELOW_REORDER`, `BATCH_NEAR_EXPIRY`, `REQUISITION_DISPATCHED`.

### 12.3 Planned error codes

`STORE_NOT_FOUND`, `STOCK_ITEM_NOT_FOUND`, `UNIT_NOT_VALID_FOR_ITEM`, `BATCH_NOT_FOUND`, `BATCH_EXPIRED`, `INSUFFICIENT_STOCK`, `SHORT_SHELF_LIFE_REASON_REQUIRED`, `SUPPLIER_NOT_FOUND`, `PURCHASE_ORDER_NOT_FOUND`, `RECEIPT_EXCEEDS_ORDER`, `TRANSFER_NOT_FOUND`, `TRANSFER_NOT_ALLOWED`, `REQUISITION_NOT_FOUND`, `EMPTIES_OUTSTANDING`, `STORE_NOT_FOR_CONTROLLED`, `CONTROLLED_DISCREPANCY_OPEN`, `WITNESS_REQUIRED` (existing code, reused), `WITNESS_SAME_AS_ACTOR`, `APPROVER_SAME_AS_CREATOR`, `STOCK_COUNT_NOT_FOUND`, `ADJUSTMENT_NOT_FOUND`, `CATALOG_ITEM_NOT_FOUND` (task 21 code, reused). Existing codes keep their meaning (`INVALID_STATUS_TRANSITION`, `MODULE_NOT_ENABLED`, `DUPLICATE_RESOURCE`, `CONCURRENCY_CONFLICT`). They join `ErrorCatalog` and `docs/API_Error_Catalog.md` when built.

