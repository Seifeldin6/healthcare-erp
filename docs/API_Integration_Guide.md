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

> [!NOTE]
> Frontend (React) and Mobile (Flutter) teams can import `http://localhost:5000/swagger/v1/swagger.json` into client code generators (such as `openapi-generator`, `orval`, or `swagger_dart_codegen`) to automatically scaffold strongly-typed DTOs, API clients, and enums.

### 1.2 Development Seeded Accounts

The development database seeds the following verified accounts upon initial startup:

| Role | Email | Password | Identifier Details |
|---|---|---|---|
| SuperAdmin | `superadmin@erp.local` (dev fallback or `SUPERADMIN_EMAIL`) | `Password123!` (or `SUPERADMIN_PASSWORD`) | UserId: `99999999-9999-9999-9999-999999999999`<br/>Role: `SuperAdmin` |
| Pharmacist / Consultant | `pharmacist@erp.local` | `Password123!` | UserId: `22222222-2222-2222-2222-222222222222`<br/>ProfileId: `55555555-5555-5555-5555-555555555555`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Specialization: `HerbalAndComplementaryMedicine`<br/>SubscriptionStatus: `Active`<br/>Fee: `150.00 EGP`<br/>Status: `Approved`, `Available` |
| Patient | `patient@erp.local` | `Password123!` | UserId: `33333333-3333-3333-3333-333333333333`<br/>PatientId: `44444444-4444-4444-4444-444444444444`<br/>NationalId: `29001011234567`<br/>Gender: `Male`, BloodType: `APositive` |
| Hospital Admin | `admin@erp.local` | `Password123!` | UserId: `66666666-6666-6666-6666-666666666666`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Role: `TenantAdmin` |
| Reception | `reception@erp.local` | `Password123!` | UserId: `77777777-7777-7777-7777-777777777777`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Role: `Reception` |
| Hospital Doctor | `doctor@erp.local` | `Password123!` | UserId: `88888888-8888-8888-8888-888888888888`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Role: `Doctor` |

### 1.3 HTTP Authorization Header Format

All endpoints except registration and login require an authorization header containing the Bearer JWT:

```http
Authorization: Bearer <token>
```

For SignalR WebSockets, the token is supplied via the query string:
`ws://localhost:5000/hubs/consultation?access_token=<token>`

---

## 2. Complete Enum String Values Reference

All enums are serialized as strings in JSON payloads. Integer values are also accepted by the backend during deserialization.

| Enum Type | Allowed String Values | Description |
|---|---|---|
| `Gender` | `"Male"`, `"Female"` | Biological sex of patient |
| `BloodType` | `"APositive"`, `"ANegative"`, `"BPositive"`, `"BNegative"`, `"ABPositive"`, `"ABNegative"`, `"OPositive"`, `"ONegative"`, `"Unknown"` | ABO and Rh blood group |
| `ConsultationSpecialization` | `"GeneralMedicine"`, `"Nutrition"`, `"Orthopedics"`, `"Cardiology"`, `"Pulmonology"`, `"Dermatology"`, `"Pediatrics"`, `"InternalMedicine"`, `"Neurology"`, `"Psychiatry"`, `"Gynecology"`, `"Ophthalmology"`, `"ENT"`, `"Urology"`, `"ClinicalPharmacy"`, `"HerbalAndComplementaryMedicine"`, `"HerbalMedicine"`, `"GeneralPractice"` | Consultant clinical domain |
| `SubscriptionStatus` | `"Pending"`, `"Active"`, `"Suspended"`, `"Expired"` | Tenant and consultant manual subscription status |
| `SubscriptionPlan` | `"Basic"`, `"Pro"`, `"Enterprise"` | Tenant subscription tier |
| `TenantType` | `"Hospital"`, `"Clinic"`, `"Pharmacy"` | Tenant organization type |
| `SlotStatus` | `"Available"`, `"Held"`, `"Booked"`, `"Blocked"` | Calendar slot reservation status |
| `VerificationStatus` | `"PendingReview"`, `"Approved"`, `"Rejected"`, `"Suspended"` | Consultant license status |
| `ConsultationStatus` | `"Pending"`, `"PendingApproval"`, `"Rejected"`, `"Expired"`, `"AcceptedAwaitingPayment"`, `"Confirmed"`, `"ActiveChat"`, `"InVideoCall"`, `"Completed"`, `"Cancelled"` | Consultation state machine lifecycle |
| `ChatSenderRole` | `"Patient"`, `"Pharmacist"`, `"Consultant"`, `"Doctor"`, `"System"` | Identity role of chat message sender |
| `ChatMessageType` | `"Text"`, `"Image"`, `"File"`, `"SystemNotice"` | Chat message category |
| `PrescriptionItemType` | `"Herb"`, `"Medication"` | Unified prescription item category |
| `VideoProviderType` | `"Jitsi"`, `"Agora"`, `"CustomWebRtc"` | WebRTC infrastructure provider |
| `VideoSessionStatus` | `"Ringing"`, `"Active"`, `"Ended"`, `"Missed"` | Video call state |
| `UserRole` | `"SuperAdmin"`, `"TenantAdmin"`, `"Doctor"`, `"Pharmacist"`, `"Consultant"`, `"Nurse"`, `"Reception"`, `"Patient"` | IAM role |
| `PaymentStatus` | `"Pending"`, `"Paid"`, `"Completed"`, `"Failed"`, `"RefundPending"`, `"Refunded"`, `"RequiresManualReview"` | Financial transaction status |
| `HospitalCenterType` | `"Hospital"`, `"MedicalCenter"`, `"Clinic"` | Medical facility type |
| `HospitalSlotStatus` | `"Available"`, `"Held"`, `"Booked"`, `"Blocked"` | Hospital doctor schedule slot status |
| `BookingType` | `"Online"`, `"WalkIn"` | Hospital booking channel |
| `BookingPriority` | `"Normal"`, `"Urgent"`, `"Emergency"` | Hospital queue priority |
| `BookingStatus` | `"PendingPayment"`, `"Confirmed"`, `"CheckedIn"`, `"InProgress"`, `"Completed"`, `"Cancelled"`, `"NoShow"` | Hospital booking lifecycle status |
| `BookingPaymentMethod` | `"OnlineGateway"`, `"Cash"`, `"Card"`, `"POS"` | Hospital booking payment method |
| `BookingPaymentStatus` | `"Paid"`, `"Pending"`, `"RefundPending"`, `"Refunded"`, `"RefundedAtDesk"` | Hospital booking payment state |
| `BookingHistoryAction` | `"Created"`, `"Rescheduled"`, `"Swapped"`, `"CheckedIn"`, `"Started"`, `"Completed"`, `"Cancelled"`, `"NoShow"` | Immutable hospital booking history action |

---

## 3. REST API Reference

### 3.1 Authentication Module (`/api/core/auth`)

> [!NOTE]
> `register-patient`, `login`, and `refresh` are protected by a fixed-window rate limiter (`10` requests per minute per client IP). Exceeding the limit returns `429 Too Many Requests` with error code `TOO_MANY_REQUESTS`.
> Only `Patient` accounts may self-register publicly via `POST /api/core/auth/register-patient`. All `SuperAdmin`, `TenantAdmin`, `Doctor`, `Reception`, `Nurse`, and `Consultant` accounts are provisioned internally via `/api/admin/*` or `/api/tenant/staff`.

#### `POST /api/core/auth/register-patient`
Registers a new patient profile and returns an authentication token.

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
  "emergencyContactPhone": "+201087654321"
}
```

- Response `200 OK`:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "userId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "patientId": "c56a4180-65aa-42ec-a945-5fd21dec0538",
  "role": "Patient"
}
```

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
Provisions hospital or tenant staff (`TenantAdmin`, `Reception`, `Doctor`, or `Nurse`) under policy `HospitalAdmin`.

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
  "password": "Password123!"
}
```

- Response `200 OK`:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "userId": "33333333-3333-3333-3333-333333333333",
  "role": "Patient",
  "tenantId": null,
  "patientId": "44444444-4444-4444-4444-444444444444",
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refreshToken": "dGhpcy1pcy1hLXNlY3VyZS1yYW5kb20tcmVmcmVzaC10b2tlbg"
}
```

> [!NOTE]
> `token` and `accessToken` contain the same JWT string for backward compatibility. New mobile and web clients should read `accessToken` and `refreshToken`.

---

#### `POST /api/core/auth/refresh`
Validates and rotates an active refresh token, revoking the old token and returning a fresh `accessToken` + `refreshToken` pair.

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
  "patientId": "44444444-4444-4444-4444-444444444444"
}
```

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
Revokes the active refresh token (or all active refresh tokens for the authenticated user if `refreshToken` is omitted).

- Headers: `Authorization: Bearer <accessToken>`
- Request Body (optional):
```json
{
  "refreshToken": "bmV3LXJvdGF0ZWQtcmVmcmVzaC10b2tlbi12YWx1ZQ"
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

#### Manual Hospital Subscriptions & Tenants (`/api/admin/tenants`, Policy: `SuperAdmin`)
- `POST /api/admin/tenants` — Atomically creates a `Tenant` and its initial `TenantAdmin` user inside a transaction, then publishes `TenantProvisionedIntegrationEvent` after commit for `Hospital` / `Clinic` tenants.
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
- `GET /api/admin/tenants?pageNumber=1&pageSize=20&subscriptionStatus=Active&tenantType=Hospital` — Paginated list of tenants with optional `subscriptionStatus` and `tenantType` filters.
- `PATCH /api/admin/tenants/{tenantId}/subscription` — Manually updates `subscriptionStatus`, optional `subscriptionPlan`, and `subscriptionExpiresAtUtc` with a required `reason` string.

#### Global User Provisioning (`/api/admin/users`, Policy: `SuperAdmin`)
- `POST /api/admin/users` — Provisions a staff account (`TenantAdmin`, `Doctor`, `Reception`, or `Nurse`) assigned to a specific `tenantId`.
- `PATCH /api/admin/users/{userId}/status` — Activates or deactivates any user account (enforcing `CANNOT_DEACTIVATE_SELF` and `LAST_SUPERADMIN_PROTECTED` when targeting a `SuperAdmin`).

#### Consultant Provisioning & Subscriptions (`/api/admin/consultants`, Policy: `SuperAdmin`)
- `POST /api/admin/consultants` — Provisions a `Consultant` user in `Core` via `IUserProvisioningService` and creates their `ConsultantProfile` with `specialization`, `consultationFee`, `subscriptionStatus`, and `subscriptionExpiresAtUtc` (with automatic user compensation on failure).
  ```json
  {
    "email": "dr.cardio@erp.local",
    "phoneNumber": "+201044445555",
    "password": "Password123!",
    "fullName": "Dr. Kareem Nabil",
    "syndicateLicenseNumber": "DOC-CARDIO-2026-01",
    "specialization": "Cardiology",
    "consultationFee": 350.00,
    "subscriptionStatus": "Active",
    "subscriptionExpiresAtUtc": "2027-12-31T23:59:59Z",
    "bio": "Consultant Cardiologist",
    "autoApprove": true,
    "reason": "Verified cardiology onboarding"
  }
  ```
- `GET /api/admin/consultants?pageNumber=1&pageSize=20&specialization=Cardiology&subscriptionStatus=Active` — Paginated consultant listing filtered by `specialization` and `subscriptionStatus`.
- `PATCH /api/admin/consultants/{consultantId}/subscription` — Manually updates `subscriptionStatus` and `subscriptionExpiresAtUtc` with a required `reason`.

#### TenantAdmin Staff & Hospital Settings (`/api/tenant/staff` & `/api/tenant/settings`, Policy: `TenantAdmin`)
- `POST /api/tenant/staff` — Creates hospital staff (`Doctor`, `Reception`, or `Nurse` only) bound strictly to the caller's `TenantId`. Attempting to assign `SuperAdmin`, `TenantAdmin`, `Consultant`, or `Patient` returns `403 FORBIDDEN`.
- `GET /api/tenant/staff?pageNumber=1&pageSize=20&role=Doctor&isActive=true` — Paginated staff list scoped strictly to the caller's `TenantId`.
- `PATCH /api/tenant/staff/{userId}/status` — Activates or deactivates staff (`Doctor`, `Reception`, `Nurse`) within the caller's `TenantId`. Cross-tenant targets return `403 FORBIDDEN`.
- `PATCH /api/tenant/settings` — Updates the hospital's `allowReceptionRescheduleOrSwap` setting (`{ "allowReceptionRescheduleOrSwap": true, "hospitalCenterId": null, "reason": "Enable front desk rescheduling" }`) with strict tenant IDOR protection.

#### SuperAdmin Platform Overview & Read-Only Payments (`/api/admin/dashboard`, `/api/admin/payments`, Policy: `SuperAdmin`)
- `GET /api/admin/dashboard` — Returns platform overview metrics (`tenants` grouped by `SubscriptionStatus` + `expiringWithin30Days`, `consultants` grouped by `SubscriptionStatus` + `expiringWithin30Days`, and `activeUsers` grouped by `UserRole`).
- `GET /api/admin/payments?status=RefundPending|RequiresManualReview&pageNumber=1&pageSize=20` — Strictly **Read-Only** paginated list of platform payments for oversight and audit (defaults to `RefundPending` and `RequiresManualReview` when `status` is omitted). Refund execution is delegated to `TenantAdmin` (hospital bookings) and `Consultant` (consultations).

#### Operational Refund Approval (`/api/tenant/payments` & `/api/consultations/payments`)
- **Hospital Payments (`TenantAdmin`):**
  - `GET /api/tenant/payments?status=RefundPending|RequiresManualReview&pageNumber=1&pageSize=20` — Lists payments scoped strictly to the caller's `TenantId`.
  - `POST /api/tenant/payments/{paymentId}/approve-refund` — Atomically claims the payment into `PaymentStatus.Refunding` (`ExecuteUpdateAsync` from `RefundPending` or `RequiresManualReview`), calls `IPaymentGateway.RefundAsync(...)`, reverts to the prior status if the gateway fails, or transitions to `Refunded` with `refundReferenceId`, `refundedAtUtc`, `refundApprovedByUserId`, `AuditLog`, and `PaymentRefundedIntegrationEvent`. Enforces tenant IDOR (`403 FORBIDDEN` if `payment.TenantId != currentUser.TenantId`). Concurrent or duplicate calls return `409 Conflict` (`PAYMENT_ALREADY_REFUNDED` or `INVALID_PAYMENT_STATE`).
- **Consultation Payments (`Consultant`, Policy: `ClinicalStaff`):**
  - `GET /api/consultations/payments?status=RefundPending|RequiresManualReview&pageNumber=1&pageSize=20` — Lists consultation payments owned by the logged-in `Consultant` (`ProviderUserId == currentUser.UserId`).
  - `POST /api/consultations/payments/{paymentId}/approve-refund` — Atomically claims into `Refunding` and refunds via `IPaymentGateway.RefundAsync(...)` with strict ownership enforcement (`403 FORBIDDEN` if `payment.ProviderUserId != currentUser.UserId`).

#### Unified Notifications (`/api/core/notifications` & SignalR `/hubs/notifications`)
- **SignalR Hub `/hubs/notifications`:** Authenticated clients automatically join `user:{userId}` and receive real-time `ReceiveNotification` events persisted in `core.notifications` (wrapping SignalR and push dispatch safely after database persistence).
- `GET /api/core/notifications?unreadOnly=false&pageNumber=1&pageSize=20` — Paginated inbox for the authenticated user.
- `GET /api/core/notifications/unread-count` — Returns `{ "unreadCount": 3 }`.
- `PATCH /api/core/notifications/{id}/read` — Marks a single notification read (`readAtUtc`).
- `PATCH /api/core/notifications/read-all` — Marks all unread notifications read for the current user.
- `DELETE /api/core/notifications/{id}` — Soft-deletes a notification owned by the current user (`404 NOTIFICATION_NOT_FOUND` for missing or cross-user targets).

#### Cancellations & Hospital Slot Holds
- `POST /api/consultations/{id}/cancel` (`Patient` owner, assigned `Consultant`/`Pharmacist`/`Doctor`, or `SuperAdmin`):
  - Body: `{ "cancellationReason": "..." }` (required).
  - Applies 24-hour refund cutoff for patient cancellations (`ScheduledStartUtc - UtcNow >= 24h` -> `RefundPending`; `< 24h` or unscheduled -> `Paid` retained with `NoRefundCancellation` audit log). Provider/admin cancellations are always refund-eligible.
  - Releases future `AvailabilitySlot` back to `Available`, writes `AuditLog`, and publishes `ConsultationCancelledIntegrationEvent` after commit.
- `POST /api/hospital-bookings/schedules/slots/{slotId}/hold` (`PatientOnly`):
  - Places a `PractitionerScheduleSlot` in `Held` state for `HospitalBookings:SlotHoldMinutes` (default `15` minutes) and creates a `PendingPayment` booking cleaned up automatically by `ExpiredHospitalSlotCleanupService` if unpaid on expiry.
- `POST /api/hospital-bookings/bookings/{id}/cancel` (`Patient` owner of online booking, same-tenant `Reception`/`TenantAdmin`, or `SuperAdmin`):
  - Body: `{ "cancellationReason": "..." }` (required; `reason` also accepted).
  - Applies 24-hour cutoff for patient cancellations; sets `BookingPaymentStatus` to `RefundPending` (online) or `RefundedAtDesk` (walk-in) when eligible, releases future `PractitionerScheduleSlot`, appends `BookingHistory`, writes `AuditLog`, and publishes `HospitalBookingCancelledIntegrationEvent` after commit (triggering unified `Core` notifications).

> [!IMPORTANT]
> **Subscription Guard (`403 SUBSCRIPTION_INACTIVE`)**: When a hospital (`Tenant`) or consultant (`ConsultantProfile`) has `subscriptionStatus != "Active"` or `subscriptionExpiresAtUtc <= UtcNow`, creating new bookings, holding slots, or publishing availability slots returns `403 Forbidden` with code `SUBSCRIPTION_INACTIVE`. Login, read-only history/dashboards, and completing already-paid/confirmed bookings remain permitted.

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
    "emergencyContactPhone": "+201000000003"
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
  "activeHerbalPrescriptionsJson": null
}
```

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
  "lastUpdatedAtUtc": "2026-10-20T10:05:00Z"
}
```

---

#### `GET /api/core/patients/{patientId}/clinical-summary`
Allows clinical staff (Pharmacist, Doctor) to inspect a patient's summary. Every read access logs an audit record with `AuditActionType.AccessClinicalSummary`.

- Headers: `Authorization: Bearer <Pharmacist_JWT>`
- Response `200 OK`: Matches `PatientClinicalSummaryDetailResponse`.

---

### 3.3 Payments Module (`/api/core/payments`)

#### `POST /api/core/payments/checkout` (or `/api/core/payments/mock-pay`)
Processes consultation fee payment. Verifies the consultation is in `AcceptedAwaitingPayment`, triggers `ConsultationPaidIntegrationEvent` to open the `ChatRoom`, and records the payment.

- Headers: `Authorization: Bearer <Patient_JWT>`
- Request Body:
```json
{
  "consultationId": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
  "amount": 150.00,
  "currency": "EGP"
}
```

- Response `200 OK`:
```json
{
  "paymentId": "50e4ca24-a714-4114-8f0a-7b3b4d4715f3",
  "status": "Paid",
  "gatewayTransactionId": "mock_tx_50e4ca24a71441148f0a7b3b4d4715f3"
}
```

- Error `409 Conflict` (If consultation not in `AcceptedAwaitingPayment`):
```json
{
  "message": "Consultation 8f81ef69-b5c5-497d-a193-4e4cf0424567 is not in the AcceptedAwaitingPayment state (current: Pending)."
}
```

---

### 3.4 Herbs Catalog Module (`/api/consultations/herbs`)

#### `GET /api/consultations/herbs`
Returns a paginated list of approved medicinal herbs.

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

---

### 3.5 Consultants & Calendar Module (`/api/consultations/consultants`)

#### `GET /api/consultations/consultants`
Returns paginated list of verified and available consultants for patient booking.

- Query Parameters: `pageNumber=1`, `pageSize=10`, `specialization=Orthopedics`
- Response `200 OK`:
```json
{
  "items": [
    {
      "id": "55555555-5555-5555-5555-555555555555",
      "userId": "22222222-2222-2222-2222-222222222222",
      "tenantId": "11111111-1111-1111-1111-111111111111",
      "syndicateLicenseNumber": "PHARM-EG-2026-9876",
      "licenseDocumentUrl": "https://storage.greenlife.local/licenses/pharm-9876.pdf",
      "verificationStatus": "Approved",
      "specialization": "HerbalAndComplementaryMedicine",
      "subscriptionStatus": "Active",
      "subscriptionExpiresAtUtc": "2027-12-05T00:00:00Z",
      "bio": "Licensed clinical pharmacist specializing in herbal pharmacology, natural remedies, and drug-herb interactions.",
      "consultationFee": 150.00,
      "isAvailableForRequests": true,
      "verifiedAtUtc": "2026-10-17T09:00:00Z",
      "fullName": "Dr. Sarah Ahmed, PharmD"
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
Retrieves or creates/updates the authenticated consultant's profile (`syndicateLicenseNumber`, `licenseDocumentUrl`, `specialization`, `bio`, `consultationFee`, `consultantType`). Also includes `POST /api/consultations/consultants/{id}/verify` (`{ "approve": true, "reason": null }`) to approve or reject consultant license verification.

---

### 3.6 Consultations Module (`/api/consultations`)

#### `POST /api/consultations`
Patient submits a consultation request to a specific consultant. When `availabilitySlotId` is provided, the slot is atomically marked `Held` and the consultation starts in `PendingApproval` with `scheduledStartUtc` and `scheduledEndUtc` (or returns `409 SLOT_UNAVAILABLE` if already taken).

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
  "consultantName": "Dr. Sarah Ahmed, PharmD",
  "consultantSpecialization": "HerbalAndComplementaryMedicine",
  "chatRoomId": null,
  "unreadMessageCount": 0,
  "lastMessageAtUtc": null,
  "availabilitySlotId": "a1b2c3d4-0001-4000-8000-000000000001",
  "scheduledStartUtc": "2026-12-10T09:00:00Z",
  "scheduledEndUtc": "2026-12-10T09:30:00Z"
}
```

> [!NOTE]
> Calendar Booking Flow: `Create` (`PendingApproval`, slot `Held`) -> Consultant `accept` (`AcceptedAwaitingPayment`, slot stays `Held`) -> Patient `POST /api/core/payments/checkout` (`Confirmed`, slot `Booked`, `ChatRoom` opened). If the consultant calls `reject` or the hold expires via `ExpiredSlotCleanupService`, the slot immediately returns to `Available`.

---

#### `GET /api/consultations`
Returns a paginated list of consultations for the authenticated patient or consultant, enriched with display metadata (`patientName`, `consultantName`, `consultantSpecialization`, `chatRoomId`, `unreadMessageCount`, `lastMessageAtUtc`).

- Headers: `Authorization: Bearer <JWT>`
- Query Parameters: `pageNumber=1`, `pageSize=20`, `status=Confirmed` (optional)
- Response `200 OK`: `PagedResult<ConsultationResponse>` (`items`, `pageNumber`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`).

---

#### `POST /api/consultations/{id}/accept`
Consultant accepts a pending request and locks in the agreed fee amount.

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Request Body:
```json
{
  "fee": 150.00
}
```

- Response `200 OK`: Returns `ConsultationResponse` with `status: "AcceptedAwaitingPayment"`.

---

#### `POST /api/consultations/{id}/reject` (`ClinicalStaff`)
Consultant rejects a `Pending` or `PendingApproval` consultation with a required `reason`, setting `status: "Rejected"` and releasing any held calendar `AvailabilitySlot` back to `Available`.

---

#### `GET /api/consultations/{id}`
Returns complete consultation details including associated `ChatRoom`, `VideoSession`, and issued `Prescription`.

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
    "consultantName": "Dr. Sarah Ahmed, PharmD",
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
Consultant triggers a video conference. Generates a video room, broadcasts the `VideoCallStarted` SignalR event, and transitions status to `InVideoCall`.

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Response `200 OK`:
```json
{
  "videoSessionId": "3b29c9fe-a9c5-4089-a548-8df0c3d9a9f2",
  "consultationId": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
  "provider": "Jitsi",
  "serverUrl": "https://meet.jit.si",
  "roomName": "consultation-8f81ef69b5c5497da1934e4cf0424567",
  "joinUrl": "https://meet.jit.si/consultation-8f81ef69b5c5497da1934e4cf0424567",
  "token": "jitsi_anon_9b3e1082c9...",
  "status": "Active",
  "startedAtUtc": "2026-10-20T10:20:00Z"
}
```

---

#### `POST /api/consultations/{id}/end-video`
Consultant terminates the active video session. Transitions status back to `ActiveChat` and broadcasts `VideoCallEnded`.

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
Unified prescription endpoint callable by any assigned consultant (`Pharmacist` or `Doctor`). Supports `Herb`, `Medication`, or mixed items, updates `PatientClinicalSummary` in `Core`, locks the chat room, and broadcasts `PrescriptionIssued`.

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

#### `POST /api/consultations/{id}/attachments`
Uploads a secure medical image (X-ray, rash photo) or lab PDF (`multipart/form-data`, field name `file`, max 5 MB, allowed MIME types: `image/jpeg`, `image/png`, `image/webp`, `application/pdf`). Restricted to the consultation's patient or assigned consultant.

- Headers: `Authorization: Bearer <JWT>`, `Content-Type: multipart/form-data`
- Response `200 OK`:
```json
{
  "attachmentUrl": "/api/consultations/8f81ef69-b5c5-497d-a193-4e4cf0424567/attachments/9c7b22c46b884d2eabaa889789b1f57e.jpg",
  "fileName": "knee-xray.jpg",
  "contentType": "image/jpeg",
  "sizeBytes": 245120
}
```

---

#### `GET /api/consultations/{id}/attachments/{storedFileName}`
Downloads a protected consultation attachment. Enforces strict participant authentication (`403 FORBIDDEN` for unrelated users).

- Headers: `Authorization: Bearer <JWT>`
- Response `200 OK`: Binary stream with matching `Content-Type`.

---

#### `GET /api/consultations/{id}/messages`
Retrieves chat history for the consultation.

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
Creates a new hospital or medical center.

#### `PUT /api/hospital-bookings/hospitals/{id}/settings` (`TenantAdmin` / `SuperAdmin`)
Configures reception permissions (`{ "allowReceptionRescheduleOrSwap": true }`).

#### `POST /api/hospital-bookings/hospitals/{id}/departments` (`TenantAdmin` / `SuperAdmin`)
Adds a department/clinic room (`{ "name": "Cardiology", "specialty": "Cardiology", "roomNumber": "C-101" }`).

#### `POST /api/hospital-bookings/schedules/slots` (`TenantAdmin` / `Reception` / `Doctor`)
Creates single or bulk schedule slots (`slotDurationMinutes`), rejecting overlaps with `409 SLOT_OVERLAP`.

#### `GET /api/hospital-bookings/schedules/slots`
Returns paginated `Available` future schedule slots filterable by `hospitalCenterId`, `departmentId`, `doctorUserId`, `specialty`, `from`, `to`.

#### `DELETE /api/hospital-bookings/schedules/slots/{slotId}` (`HospitalFrontDesk`)
Soft-deletes an unbooked schedule slot (`409 INVALID_STATUS_TRANSITION` if `Booked`).

#### `POST /api/hospital-bookings/bookings/online` (`Patient`)
Books an available slot with immediate online payment (`OnlineGateway`, `Paid`), protecting the slot from displacement (`409 ONLINE_PAID_SLOT_PROTECTED` against walk-ins).
```json
{
  "scheduleSlotId": "...",
  "priority": "Normal",
  "currency": "EGP",
  "referralSourceType": null,
  "referralReferenceId": null,
  "referralNotes": null
}
```

#### `POST /api/hospital-bookings/bookings/walk-in` (`TenantAdmin` / `Reception`)
Registers a manual walk-in patient arrival with immediate payment recording (`"Cash"`, `"Card"`, or `"POS"`). Can target an available `scheduleSlotId` or an open ad-hoc time window (`scheduledStartUtc` / `scheduledEndUtc`). Never displaces confirmed/paid online slots (`409 ONLINE_PAID_SLOT_PROTECTED`).

#### `GET /api/hospital-bookings/bookings` & `GET /api/hospital-bookings/bookings/{id}`
Lists paginated hospital bookings ordered by `scheduledStartUtc`, descending `priority`, and `bookedAtUtc` (`from`, `to`, `hospitalCenterId`, `doctorUserId`, `bookingType`, `status`; `Patient` sees own bookings only and `Doctor` defaults to own bookings). `GET .../bookings/{id}` returns `booking` details alongside its immutable `BookingHistory` audit trail.

#### `POST /api/hospital-bookings/bookings/{id}/reschedule` & `POST /api/hospital-bookings/bookings/swap` (`TenantAdmin` / `Reception`)
Reschedules a booking to `newScheduleSlotId` or swaps two bookings atomically inside a transaction, logs `BookingHistory`, and publishes integration events (delivered via unified `/api/core/notifications` and SignalR `/hubs/notifications`). Returns `403 RECEPTION_PERMISSION_DENIED` if called by `Reception` when `allowReceptionRescheduleOrSwap` is `false`.

#### `POST /api/hospital-bookings/bookings/{id}/check-in`, `/no-show`, `/cancel`
Updates booking status, releases slots on `NoShow`/`Cancelled`, and records audit history.

#### `GET /api/core/notifications` (`Authenticated`)
Replaced the legacy module-specific `/api/hospital-bookings/notifications/me` endpoint with unified platform inbox endpoints (`/api/core/notifications`, `/unread-count`, `/{id}/read`, `/read-all`, `/{id}`) and real-time SignalR delivery at `/hubs/notifications`.

#### `POST /api/hospital-bookings/bookings/{bookingId}/visit` (`Doctor` / `Admin`)
Completes the clinical visit with `diagnosis`, `clinicalNotes`, `vitalsJson`, and structured `prescriptionItems`, updating `PatientClinicalSummary` in `Core`.

#### `POST/PUT/DELETE /api/hospital-bookings/visits/{visitId}/prescription/items` (`Doctor` / `Admin`)
Adds, updates, or soft-deletes prescription items.

#### `GET /api/hospital-bookings/visits/{visitId}/print`
Returns structured print-ready payload (`hospitalName`, `hospitalAddress`, `departmentName`, `roomNumber`, `doctorName`, `specialty`, `patientName`, `visitDateUtc`, `diagnosis`, `clinicalNotes`, `prescriptionNumber`, `generalInstructions`, `prescriptionItems`).

#### `GET /api/hospital-bookings/patients/me/visits` (`Patient`) & `GET /api/hospital-bookings/patients/{patientId}/visits` (`HospitalStaff`)
Returns paged completed visit summaries with visit date/time, hospital/center, doctor & specialty, diagnosis, and prescription.

#### `GET /api/hospital-bookings/reports/visits` (`HospitalStaff`)
Filtered dashboard visit report (`from`, `to`, `hospitalCenterId`, `doctorUserId`, `specialty`, `bookingType`, `status`, `pageNumber`, `pageSize`).

#### `GET /api/hospital-bookings/analytics/research` (`SuperAdmin` / `TenantAdmin` / `Doctor`)
Returns aggregated, de-identified analytics (zero PII) for management and scientific research:
```json
{
  "fromUtc": null,
  "toUtc": null,
  "totalBookings": 3,
  "onlineBookingsCount": 1,
  "walkInBookingsCount": 2,
  "completedVisitsCount": 1,
  "cancelledCount": 1,
  "noShowCount": 0,
  "totalPaidRevenue": 750.00,
  "bySpecialty": [{ "specialty": "Cardiology", "bookingsCount": 3, "completedVisitsCount": 1, "onlineCount": 1, "walkInCount": 2 }],
  "byDiagnosis": [{ "diagnosis": "Essential Hypertension", "count": 1, "percentage": 100.00 }],
  "byStatus": [{ "status": "Confirmed", "count": 1 }],
  "dailyTrends": [{ "date": "2026-12-08", "bookingsCount": 3, "completedVisitsCount": 1, "onlineCount": 1, "walkInCount": 2 }]
}
```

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
    API-->>Pharm: 3. SignalR/Notification: New Pending Consultation
    Pharm->>API: 4. GET /api/core/patients/{id}/clinical-summary (Review allergies & meds)
    Pharm->>API: 5. POST /api/consultations/{id}/accept (Status: AcceptedAwaitingPayment)
    API-->>Patient: 6. Push/SignalR Notification: Request Accepted, Proceed to Payment
    Patient->>API: 7. POST /api/core/payments/checkout (Pay fee - Status: Confirmed & ChatRoom opened)
    Patient->>Hub: 8. Hub.JoinRoom(chatRoomId)
    Pharm->>Hub: 9. Hub.JoinRoom(chatRoomId)
    Patient->>Hub: 10. Hub.SendMessage(chatRoomId, "Hello doctor")
    Hub-->>Pharm: 11. Event: ReceiveMessage
    Pharm->>API: 12. POST /api/consultations/{id}/start-video (Status: InVideoCall)
    API-->>Hub: 13. Event: VideoCallStarted (Includes dynamic serverUrl and roomName)
    Hub-->>Patient: 14. Event: IncomingVideoCall (Enables 'Join Video' button)
    Patient->>API: 15. Connects to Jitsi using dynamic serverUrl + roomName
    Pharm->>API: 16. POST /api/consultations/{id}/end-video (Status: ActiveChat)
    API-->>Hub: 17. Event: VideoCallEnded
    Pharm->>API: 18. POST /api/consultations/{id}/prescriptions
    API-->>Hub: 19. Event: PrescriptionIssued (ChatRoom isReadOnly=true, Status: Completed)
    API->>API: 20. PrescriptionIssuedHandler updates PatientClinicalSummary in Core
```

---

## 5. SignalR Real-Time Hub Integration (`/hubs/consultation`)

### 5.1 Connection Contract

- Endpoint: `https://<api-domain>/hubs/consultation?access_token=<JWT>`
- Transports: WebSockets with Long Polling fallback.

### 5.2 Client-to-Server Methods

| Method | Parameters | Description |
|---|---|---|
| `JoinRoom` | `Guid chatRoomId` | Subscribes the socket connection to the chat room group and emits `JoinedRoom` to caller. |
| `LeaveRoom` | `Guid chatRoomId` | Unsubscribes from the chat room group. |
| `SendMessage` | `Guid chatRoomId`, `string? messageContent`, `string messageType`, `string? attachmentUrl` | Sends a chat message (`messageContent` or `attachmentUrl` required; room must not be read-only). `messageType` is `"Text"`, `"Image"`, `"File"`, or `"SystemNotice"`. |
| `MarkMessagesRead` | `Guid chatRoomId` | Marks unread messages from the other participant as read and broadcasts `MessagesRead` if any were updated. |

### 5.3 Server-to-Client Events

| Event Name | Payload Type | Description |
|---|---|---|
| `JoinedRoom` | `{ chatRoomId: string, isReadOnly: boolean }` | Emitted to caller confirming successful room subscription. |
| `ReceiveMessage` | `ChatMessageResponse` | Broadcast to all room participants when a new message is posted (`id`, `chatRoomId`, `senderUserId`, `senderRole`, `messageType`, `messageContent`, `attachmentUrl`, `isRead`, `sentAtUtc`). |
| `MessagesRead` | `{ chatRoomId: string, readByUserId: string, markedCount: number, readAtUtc: string }` | Broadcast to room when unread messages are marked as read via `MarkMessagesRead`. |
| `VideoCallStarted` | `StartVideoResponse` | Broadcast to room when pharmacist triggers video call (`videoSessionId`, `consultationId`, `provider`, `serverUrl`, `roomName`, `joinUrl`, `token`, `status`, `startedAtUtc`). |
| `IncomingVideoCall` | `StartVideoResponse` | Broadcast to room alongside `VideoCallStarted` to notify patient device of incoming call with room details. |
| `VideoCallEnded` | `EndVideoResponse` | Broadcast to room when pharmacist ends call (`consultationId`, `videoSessionId`, `status`, `endedAtUtc`, `durationSeconds`). |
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

    this.connection.on('VideoCallStarted', (callConfig) => {
      console.log('Video session opened:', callConfig.joinUrl);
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
      final serverUrl = callInfo['serverUrl'] as String;
      final roomName = callInfo['roomName'] as String;
      print('Incoming call: server=$serverUrl room=$roomName');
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

The backend provides dynamic video hosting configuration via `IVideoProvider`. Client applications MUST NEVER hardcode `https://meet.jit.si`. Instead, always read `serverUrl` and `roomName` from the API response (`StartVideoResponse` or `ConsultationDetailResponse.videoSession`).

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
  serverUrl: string; // Dynamic URL received from API (e.g. "https://meet.jit.si" or custom VPS)
  roomName: string;  // Dynamic RoomName received from API
  displayName: string;
  onCallEnded: () => void;
}

export const TeleConsultationVideoRoom: React.FC<VideoCallProps> = ({
  serverUrl,
  roomName,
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
    required String serverUrl, // Dynamic URL received from backend
    required String roomName,  // Dynamic RoomName from API
    required String userName,
    required String userEmail,
  }) async {
    final options = JitsiMeetConferenceOptions(
      serverURL: serverUrl,
      room: roomName,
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
| `VALIDATION_ERROR` | 400 / 422 | One or more validation errors occurred. | Business or input validation failure (e.g. empty required fields, invalid prescription duration). |
| `INVALID_DATA_FORMAT` | 400 | The submitted data format is invalid. | Malformed JSON in request payload or unparseable JSON fields. |
| `INVALID_FILE_TYPE` | 400 | Only JPEG, PNG, WEBP images and PDF files are allowed. | Attachment MIME type or extension is outside the permitted whitelist. |
| `FILE_TOO_LARGE` | 400 | Attachment size exceeds the 5 MB limit. | Uploaded attachment exceeds 5 MB. |
| `INVALID_AMOUNT` | 400 | Payment amount must be greater than zero. | Checkout or payment requested with non-positive amount. |
| `INVALID_PATIENT_IDENTITY` | 400 | Unable to determine patient identity. | Token lacks required patient identifier claim when initiating consultation. |
| `CONSULTANT_UNAVAILABLE` | 400 | This consultant is currently unavailable for new consultations. | Consultation requested with consultant who is unapproved or set to unavailable. |
| `CONSULTANT_NOT_APPROVED` | 400 | Only approved consultants can accept consultation requests. | Consultant attempts to set availability or manage slots before license verification is approved. |
| `INVALID_CREDENTIALS` | 401 | Invalid email or password. | Login attempt with invalid username/email or incorrect password. |
| `INVALID_REFRESH_TOKEN` | 401 | Refresh token is invalid or has expired. | Refresh attempt with a missing, malformed, expired, or revoked/reused refresh token. |
| `SESSION_EXPIRED` | 401 | Your session has expired. Please sign in again. | Missing, expired, or invalid Bearer JWT, or missing authentication claims. |
| `FORBIDDEN` | 403 | You do not have permission to perform this action. | Access control failure or IDOR violation (e.g. patient accessing another patient's record, TenantAdmin accessing another tenant). |
| `SUBSCRIPTION_INACTIVE` | 403 | Hospital or consultant subscription is inactive or expired. | Creating new bookings, holding slots, or publishing availability slots when `SubscriptionStatus != Active` or `SubscriptionExpiresAtUtc <= UtcNow`. |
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
| `BOOKING_NOT_FOUND` | 404 | Booking could not be found. | Hospital booking record does not exist for the given ID. |
| `VISIT_NOT_FOUND` | 404 | Clinical visit could not be found. | Clinical visit record does not exist for the given ID. |
| `CHAT_ROOM_NOT_FOUND` | 404 | Chat room could not be found for this consultation. | Consultation has no active or associated chat room. |
| `CONFLICT` | 409 | A conflict occurred with the current state of the resource. | Generic entity state conflict. |
| `EMAIL_ALREADY_EXISTS` | 409 | This email address is already registered. | Registration attempt with an email that is already registered. |
| `NATIONAL_ID_ALREADY_EXISTS` | 409 | This national ID is already registered. | Patient registration attempt with a duplicate National ID. |
| `LICENSE_ALREADY_EXISTS` | 409 | This syndicate license number is already registered. | Pharmacist registration attempt with a duplicate syndicate license number. |
| `INVALID_STATUS_TRANSITION` | 409 | This action cannot be completed in the current status. | Lifecycle state machine guard failure (e.g. accepting non-pending, video before active chat, paying unaccepted). |
| `ALREADY_CANCELLED` | 409 | This booking or consultation has already been cancelled. | Cancellation attempted on an already cancelled consultation or hospital booking. |
| `CANNOT_CANCEL_COMPLETED` | 409 | Completed bookings or consultations cannot be cancelled. | Cancellation attempted after completion. |
| `PAYMENT_ALREADY_REFUNDED` | 409 | This payment has already been refunded. | Duplicate `approve-refund` attempt on an already refunded payment. |
| `INVALID_PAYMENT_STATE` | 409 | Payment cannot be refunded from its current status. | `approve-refund` called on a payment not in `RefundPending` or `RequiresManualReview`. |
| `PAYMENT_REQUIRES_MANUAL_REVIEW` | 409 | Payment succeeded at gateway but booking/consultation confirmation failed. | Slot hold expired or concurrency conflict during confirmation; payment flagged in `RequiresManualReview` for SuperAdmin review. |
| `PAYMENT_NOT_FOUND` | 404 | Payment record could not be found. | Target payment ID does not exist. |
| `REFUND_GATEWAY_FAILED` | 409 | Payment gateway refund failed. | External payment gateway returned an unsuccessful refund response. |
| `CONSULTATION_EXPIRED` | 409 | This consultation request has expired. | Attempting to accept a consultation whose expiration window has passed. |
| `SLOT_OVERLAP` | 409 | One or more requested slots overlap with existing calendar slots. | Consultant creates calendar slots overlapping existing non-deleted slots. |
| `SLOT_UNAVAILABLE` | 409 | The selected calendar slot is no longer available. | Patient books a slot that is already booked, blocked, or in the past. |
| `ONLINE_PAID_SLOT_PROTECTED` | 409 | This slot is reserved by a confirmed and paid online booking and cannot be displaced. | Walk-in attempts to book or overlap a confirmed/paid online hospital booking slot. |
| `SLOT_NOT_FOUND` | 404 | Availability slot could not be found. | Target calendar slot does not exist. |
| `METHOD_NOT_ALLOWED` | 405 | The requested HTTP method is not allowed for this endpoint. | HTTP method is not supported by the requested endpoint route. |
| `UNSUPPORTED_MEDIA_TYPE` | 415 | The submitted media format is unsupported. Please use application/json. | Content-Type header is not `application/json`. |
| `TOO_MANY_REQUESTS` | 429 | Too many authentication requests. Please try again later. | Fixed-window rate limit (`10` req/min per IP) exceeded on `register`, `login`, or `refresh`. |
| `INTERNAL_ERROR` | 500 | Something went wrong on our end. Please try again later. | Unhandled server error (stack trace and sensitive details suppressed outside Development). |

