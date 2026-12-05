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
| Pharmacist | `pharmacist@erp.local` | `Password123!` | UserId: `22222222-2222-2222-2222-222222222222`<br/>ProfileId: `55555555-5555-5555-5555-555555555555`<br/>TenantId: `11111111-1111-1111-1111-111111111111`<br/>Specialization: `HerbalAndComplementaryMedicine`<br/>Fee: `150.00 EGP`<br/>Status: `Approved`, `Available` |
| Patient | `patient@erp.local` | `Password123!` | UserId: `33333333-3333-3333-3333-333333333333`<br/>PatientId: `44444444-4444-4444-4444-444444444444`<br/>NationalId: `29001011234567`<br/>Gender: `Male`, BloodType: `APositive` |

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
| `PharmacistSpecialization` | `"ClinicalPharmacy"`, `"HerbalAndComplementaryMedicine"`, `"HerbalMedicine"`, `"Orthopedics"`, `"InternalMedicine"`, `"Dermatology"`, `"Nutrition"`, `"GeneralPractice"` | Consultant clinical domain |
| `ConsultantType` | `"Pharmacist"`, `"Doctor"`, `"Specialist"` | Consultant practitioner category |
| `SlotStatus` | `"Available"`, `"Held"`, `"Booked"`, `"Blocked"` | Calendar slot reservation status |
| `VerificationStatus` | `"PendingReview"`, `"Approved"`, `"Rejected"`, `"Suspended"` | Consultant license status |
| `ConsultationStatus` | `"Pending"`, `"PendingApproval"`, `"Rejected"`, `"Expired"`, `"AcceptedAwaitingPayment"`, `"Confirmed"`, `"ActiveChat"`, `"InVideoCall"`, `"Completed"` | Consultation state machine lifecycle |
| `ChatSenderRole` | `"Patient"`, `"Pharmacist"`, `"Doctor"`, `"System"` | Identity role of chat message sender |
| `ChatMessageType` | `"Text"`, `"Image"`, `"File"`, `"ImageAttachment"`, `"LabReportPdf"`, `"SystemNotice"` | Chat message category |
| `PrescriptionItemType` | `"Herb"`, `"Medication"` | Unified prescription item category |
| `VideoProviderType` | `"Jitsi"`, `"Agora"`, `"CustomWebRtc"` | WebRTC infrastructure provider |
| `VideoSessionStatus` | `"Ringing"`, `"Active"`, `"Ended"`, `"Missed"` | Video call state |
| `UserRole` | `"SuperAdmin"`, `"TenantAdmin"`, `"Doctor"`, `"Pharmacist"`, `"Nurse"`, `"Patient"` | IAM role |
| `PaymentStatus` | `"Pending"`, `"Paid"`, `"Failed"`, `"Refunded"` | Financial transaction status |

---

## 3. REST API Reference

### 3.1 Authentication Module (`/api/core/auth`)

> [!NOTE]
> `register-patient`, `register-pharmacist`, `login`, and `refresh` are protected by a fixed-window rate limiter (`10` requests per minute per client IP). Exceeding the limit returns `429 Too Many Requests` with error code `TOO_MANY_REQUESTS`.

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
  "message": "Email already registered."
}
```

---

#### `POST /api/core/auth/register-pharmacist`
Registers a new pharmacist user account.

- Request Body:
```json
{
  "email": "dr.kareem@example.com",
  "phoneNumber": "+201098765432",
  "password": "Password123!",
  "fullName": "Dr. Kareem Tarek",
  "tenantId": null
}
```

- Response `200 OK`:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "userId": "283f5860-26cd-4d80-8777-a8a439366d48",
  "role": "Pharmacist",
  "tenantId": null
}
```

---

#### `POST /api/core/auth/register-consultant`
Registers a new multi-specialty consultant (`Pharmacist`, `Doctor`, or `Specialist` mapped to `Doctor`) and returns `accessToken` + `refreshToken`.

- Request Body:
```json
{
  "email": "dr.omar@example.com",
  "phoneNumber": "+201055551234",
  "password": "Password123!",
  "fullName": "Dr. Omar Khaled",
  "role": "Doctor",
  "consultantType": "Doctor",
  "tenantId": null
}
```

- Response `200 OK`:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refreshToken": "c2VjdXJlLXJhbmRvbS1yZWZyZXNoLXRva2Vu",
  "userId": "443f5860-26cd-4d80-8777-a8a439366d48",
  "role": "Doctor",
  "tenantId": null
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

### 3.2 Patient & Clinical Summary Module (`/api/core/patients`)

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

### 3.4 Herbs Catalog Module (`/api/telepharmacy/herbs`)

#### `GET /api/telepharmacy/herbs`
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

### 3.5 Consultants & Calendar Module (`/api/telepharmacy/consultants` and `/api/telepharmacy/pharmacists`)

> [!NOTE]
> Both `/api/telepharmacy/consultants` and `/api/telepharmacy/pharmacists` resolve to the same consultant directory, profile, availability, and calendar slot endpoints.

#### `GET /api/telepharmacy/consultants`
Returns paginated list of verified and available consultants for patient booking.

- Query Parameters: `pageNumber=1`, `pageSize=10`, `consultantType=Doctor`, `specialization=Orthopedics`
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
      "bio": "Licensed clinical pharmacist specializing in herbal pharmacology, natural remedies, and drug-herb interactions.",
      "consultationFee": 150.00,
      "isAvailableForRequests": true,
      "verifiedAtUtc": "2026-10-17T09:00:00Z",
      "fullName": "Dr. Sarah Ahmed, PharmD",
      "consultantType": "Pharmacist"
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

#### `POST /api/telepharmacy/consultants/me/slots`
Creates a single calendar availability slot or bulk-generates slots over a UTC date range when `slotDurationMinutes` is supplied. Returns `409 SLOT_OVERLAP` if any requested slot overlaps an existing slot.

- Headers: `Authorization: Bearer <Consultant_JWT>` (`Pharmacist` or `Doctor`)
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

#### `DELETE /api/telepharmacy/consultants/me/slots/{slotId}`
Removes an unbooked/unheld availability slot. Returns `409 INVALID_STATUS_TRANSITION` if the slot is currently `Held` or `Booked`.

- Headers: `Authorization: Bearer <Consultant_JWT>`
- Response `200 OK`: `{ "id": "...", "deleted": true }`

---

#### `GET /api/telepharmacy/consultants/{consultantProfileId}/slots`
Returns future `Available` calendar slots for a consultant within optional `from` and `to` UTC bounds.

- Headers: `Authorization: Bearer <JWT>`
- Query Parameters: `pageNumber=1`, `pageSize=50`, `from=2026-12-10T00:00:00Z`, `to=2026-12-17T00:00:00Z`
- Response `200 OK`: `PagedResult<AvailabilitySlotResponse>`

---

#### `PUT /api/telepharmacy/pharmacists/me/availability`
Toggles pharmacist online availability for incoming requests.

- Headers: `Authorization: Bearer <Pharmacist_JWT>`
- Request Body:
```json
{
  "isAvailable": true
}
```

- Response `200 OK`:
```json
{
  "pharmacistProfileId": "55555555-5555-5555-5555-555555555555",
  "isAvailableForRequests": true,
  "verificationStatus": "Approved"
}
```

---

### 3.6 Consultations Module (`/api/telepharmacy/consultations`)

#### `POST /api/telepharmacy/consultations`
Patient submits a consultation request to a specific consultant. When `availabilitySlotId` is provided, the slot is atomically marked `Held` and the consultation starts in `PendingApproval` with `scheduledStartUtc` and `scheduledEndUtc` (or returns `409 SLOT_UNAVAILABLE` if already taken).

- Headers: `Authorization: Bearer <Patient_JWT>`
- Request Body:
```json
{
  "pharmacistProfileId": "55555555-5555-5555-5555-555555555555",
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
  "pharmacistProfileId": "55555555-5555-5555-5555-555555555555",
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
  "pharmacistName": "Dr. Sarah Ahmed, PharmD",
  "pharmacistSpecialization": "HerbalAndComplementaryMedicine",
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

#### `GET /api/telepharmacy/consultations`
Returns a paginated list of consultations for the authenticated patient or pharmacist, enriched with display metadata (`patientName`, `pharmacistName`, `pharmacistSpecialization`, `chatRoomId`, `unreadMessageCount`, `lastMessageAtUtc`).

- Headers: `Authorization: Bearer <JWT>`
- Query Parameters: `pageNumber=1`, `pageSize=20`, `status=ActiveChat` (optional)
- Response `200 OK`: `PagedResult<ConsultationResponse>` (`items`, `pageNumber`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`).

---

#### `POST /api/telepharmacy/consultations/{id}/accept`
Pharmacist accepts a pending request and locks in the agreed fee amount.

- Headers: `Authorization: Bearer <Pharmacist_JWT>`
- Request Body:
```json
{
  "fee": 150.00
}
```

- Response `200 OK`: Returns `ConsultationResponse` with `status: "AcceptedAwaitingPayment"`.

---

#### `GET /api/telepharmacy/consultations/{id}`
Returns complete consultation details including associated `ChatRoom`, `VideoSession`, and issued `Prescription`.

- Headers: `Authorization: Bearer <JWT>`
- Response `200 OK`:
```json
{
  "consultation": {
    "id": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
    "patientId": "44444444-4444-4444-4444-444444444444",
    "pharmacistProfileId": "55555555-5555-5555-5555-555555555555",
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
    "pharmacistName": "Dr. Sarah Ahmed, PharmD",
    "pharmacistSpecialization": "HerbalAndComplementaryMedicine",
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

#### `POST /api/telepharmacy/consultations/{id}/start-video`
Pharmacist triggers a video conference. Generates a video room, broadcasts the `VideoCallStarted` SignalR event, and transitions status to `InVideoCall`.

- Headers: `Authorization: Bearer <Pharmacist_JWT>`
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

#### `POST /api/telepharmacy/consultations/{id}/end-video`
Pharmacist terminates the active video session. Transitions status back to `ActiveChat` and broadcasts `VideoCallEnded`.

- Headers: `Authorization: Bearer <Pharmacist_JWT>`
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

#### `POST /api/telepharmacy/consultations/{id}/prescriptions`
Unified prescription endpoint callable by any assigned consultant (`Pharmacist` or `Doctor`). Supports `Herb`, `Medication`, or mixed items, updates `PatientClinicalSummary` in `Core`, locks the chat room, and broadcasts `PrescriptionIssued`.

- Headers: `Authorization: Bearer <Consultant_JWT>` (`Pharmacist` or `Doctor`)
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
  "pharmacistProfileId": "55555555-5555-5555-5555-555555555555",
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

#### `POST /api/telepharmacy/consultations/{id}/attachments`
Uploads a secure medical image (X-ray, rash photo) or lab PDF (`multipart/form-data`, field name `file`, max 5 MB, allowed MIME types: `image/jpeg`, `image/png`, `image/webp`, `application/pdf`). Restricted to the consultation's patient or assigned consultant.

- Headers: `Authorization: Bearer <JWT>`, `Content-Type: multipart/form-data`
- Response `200 OK`:
```json
{
  "attachmentUrl": "/api/telepharmacy/consultations/8f81ef69-b5c5-497d-a193-4e4cf0424567/attachments/9c7b22c46b884d2eabaa889789b1f57e.jpg",
  "fileName": "knee-xray.jpg",
  "contentType": "image/jpeg",
  "sizeBytes": 245120
}
```

---

#### `GET /api/telepharmacy/consultations/{id}/attachments/{storedFileName}`
Downloads a protected consultation attachment. Enforces strict participant authentication (`403 FORBIDDEN` for unrelated users).

- Headers: `Authorization: Bearer <JWT>`
- Response `200 OK`: Binary stream with matching `Content-Type`.

---

#### `POST /api/telepharmacy/consultations/{id}/herbal-prescription`
Pharmacist issues the final prescription. Transitions consultation to `Completed`, locks the chat room (`isReadOnly = true`), and persists the prescribed regimen to `PatientClinicalSummary.ActiveHerbalPrescriptionsJson` in Core.

- Headers: `Authorization: Bearer <Pharmacist_JWT>`
- Request Body:
```json
{
  "clinicalDiagnosisSummary": "Tension headaches with sleep disturbance",
  "herbs": [
    {
      "herbId": "51703e83-3e19-48c6-bf10-863a34a17721",
      "herbName": "Matricaria chamomilla",
      "dosage": "2g dried flower infusion",
      "preparationInstructions": "Steep in 200ml boiling water covered for 10 minutes, drink before sleep",
      "frequency": "Once daily at night",
      "durationDays": 14
    }
  ],
  "drugHerbInteractionWarnings": "No contraindications identified with patient's Amlodipine regimen.",
  "dietaryAndLifestyleInstructions": "Avoid caffeine after 4 PM and maintain hydration.",
  "durationDays": 14,
  "pdfDocumentUrl": "https://storage.greenlife.local/rx/rx-20261020-001.pdf"
}
```

- Response `200 OK`:
```json
{
  "prescriptionId": "fa94de65-dbd1-4475-b605-89d6b2cbbab7",
  "prescriptionNumber": "RX-20261020-9B2F10A4",
  "consultationId": "8f81ef69-b5c5-497d-a193-4e4cf0424567",
  "patientId": "44444444-4444-4444-4444-444444444444",
  "pharmacistProfileId": "55555555-5555-5555-5555-555555555555",
  "clinicalDiagnosisSummary": "Tension headaches with sleep disturbance",
  "prescribedHerbsJson": "[{\"herbId\":\"51703e83-3e19-48c6-bf10-863a34a17721\",\"herbName\":\"Matricaria chamomilla\",\"dosage\":\"2g dried flower infusion\",\"preparationInstructions\":\"Steep in 200ml boiling water covered for 10 minutes, drink before sleep\",\"frequency\":\"Once daily at night\",\"durationDays\":14}]",
  "drugHerbInteractionWarnings": "No contraindications identified with patient's Amlodipine regimen.",
  "dietaryAndLifestyleInstructions": "Avoid caffeine after 4 PM and maintain hydration.",
  "durationDays": 14,
  "pdfDocumentUrl": "https://storage.greenlife.local/rx/rx-20261020-001.pdf",
  "issuedAtUtc": "2026-10-20T10:40:00Z",
  "consultationStatus": "Completed",
  "chatRoomClosed": true
}
```

---

#### `GET /api/telepharmacy/consultations/{id}/messages`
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

## 4. End-to-End Business Workflow Sequence

```mermaid
sequenceDiagram
    autonumber
    actor Patient as Patient (Flutter App)
    participant API as .NET 9 Backend
    participant Hub as SignalR ConsultationHub
    actor Pharm as Pharmacist (React Web)

    Patient->>API: 1. GET /api/telepharmacy/pharmacists (List approved & available)
    Patient->>API: 2. POST /api/telepharmacy/consultations (Create request - Status: Pending)
    API-->>Pharm: 3. SignalR/Notification: New Pending Consultation
    Pharm->>API: 4. GET /api/core/patients/{id}/clinical-summary (Review allergies & meds)
    Pharm->>API: 5. POST /api/telepharmacy/consultations/{id}/accept (Status: AcceptedAwaitingPayment)
    API-->>Patient: 6. Push/SignalR Notification: Request Accepted, Proceed to Payment
    Patient->>API: 7. POST /api/core/payments/checkout (Pay fee - Status: ActiveChat & ChatRoom opened)
    Patient->>Hub: 8. Hub.JoinRoom(chatRoomId)
    Pharm->>Hub: 9. Hub.JoinRoom(chatRoomId)
    Patient->>Hub: 10. Hub.SendMessage(chatRoomId, "Hello doctor")
    Hub-->>Pharm: 11. Event: ReceiveMessage
    Pharm->>API: 12. POST /api/telepharmacy/consultations/{id}/start-video (Status: InVideoCall)
    API-->>Hub: 13. Event: VideoCallStarted (Includes dynamic serverUrl and roomName)
    Hub-->>Patient: 14. Event: IncomingVideoCall (Enables 'Join Video' button)
    Patient->>API: 15. Connects to Jitsi using dynamic serverUrl + roomName
    Pharm->>API: 16. POST /api/telepharmacy/consultations/{id}/end-video (Status: ActiveChat)
    API-->>Hub: 17. Event: VideoCallEnded
    Pharm->>API: 18. POST /api/telepharmacy/consultations/{id}/herbal-prescription
    API-->>Hub: 19. Event: PrescriptionIssued (ChatRoom isReadOnly=true, Status: Completed)
    API->>API: 20. HerbalPrescriptionIssuedHandler updates PatientClinicalSummary in Core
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
| `SendMessage` | `Guid chatRoomId`, `string? messageContent`, `string messageType`, `string? attachmentUrl` | Sends a chat message (`messageContent` or `attachmentUrl` required; room must not be read-only). `messageType` is `"Text"`, `"Image"`, `"File"`, `"ImageAttachment"`, `"LabReportPdf"`, or `"SystemNotice"`. |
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
        'subject': 'Tele-Pharmacy Consultation',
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
| `PHARMACIST_UNAVAILABLE` | 400 | This pharmacist is currently unavailable for new consultations. | Consultation requested with pharmacist who is unapproved or set to unavailable. |
| `PHARMACIST_NOT_APPROVED` | 400 | Only approved pharmacists can accept consultation requests. | Pharmacist attempts to set availability before license verification is approved. |
| `INVALID_CREDENTIALS` | 401 | Invalid email or password. | Login attempt with invalid username/email or incorrect password. |
| `INVALID_REFRESH_TOKEN` | 401 | Refresh token is invalid or has expired. | Refresh attempt with a missing, malformed, expired, or revoked/reused refresh token. |
| `SESSION_EXPIRED` | 401 | Your session has expired. Please sign in again. | Missing, expired, or invalid Bearer JWT, or missing authentication claims. |
| `FORBIDDEN` | 403 | You do not have permission to perform this action. | Access control failure or IDOR violation (e.g. patient accessing another patient's record). |
| `ACCOUNT_DEACTIVATED` | 403 | Your account has been deactivated. Please contact support. | Login attempt by a user whose account is inactive (`IsActive = false`). |
| `RESOURCE_NOT_FOUND` | 404 | The requested resource was not found. | General resource lookup failure or unmatched endpoint route. |
| `PATIENT_NOT_FOUND` | 404 | Patient profile could not be found. | Patient record does not exist for the specified identifier. |
| `CLINICAL_SUMMARY_NOT_FOUND` | 404 | Clinical summary could not be found. | Patient clinical summary record does not exist. |
| `PHARMACIST_NOT_FOUND` | 404 | Pharmacist profile could not be found. | Pharmacist profile record does not exist for the specified identifier. |
| `HERB_NOT_FOUND` | 404 | The requested herb could not be found. | Herb catalog entry does not exist for the given ID. |
| `CONSULTATION_NOT_FOUND` | 404 | The requested consultation could not be found. | Consultation record does not exist for the given ID. |
| `CHAT_ROOM_NOT_FOUND` | 404 | Chat room could not be found for this consultation. | Consultation has no active or associated chat room. |
| `CONFLICT` | 409 | A conflict occurred with the current state of the resource. | Generic entity state conflict. |
| `EMAIL_ALREADY_EXISTS` | 409 | This email address is already registered. | Registration attempt with an email that is already registered. |
| `NATIONAL_ID_ALREADY_EXISTS` | 409 | This national ID is already registered. | Patient registration attempt with a duplicate National ID. |
| `LICENSE_ALREADY_EXISTS` | 409 | This syndicate license number is already registered. | Pharmacist registration attempt with a duplicate syndicate license number. |
| `INVALID_STATUS_TRANSITION` | 409 | This action cannot be completed in the current status. | Lifecycle state machine guard failure (e.g. accepting non-pending, video before active chat, paying unaccepted). |
| `CONSULTATION_EXPIRED` | 409 | This consultation request has expired. | Attempting to accept a consultation whose expiration window has passed. |
| `SLOT_OVERLAP` | 409 | One or more requested slots overlap with existing calendar slots. | Consultant creates calendar slots overlapping existing non-deleted slots. |
| `SLOT_UNAVAILABLE` | 409 | The selected calendar slot is no longer available. | Patient books a slot that is already held, booked, blocked, or in the past. |
| `SLOT_NOT_FOUND` | 404 | Availability slot could not be found. | Target calendar slot does not exist. |
| `METHOD_NOT_ALLOWED` | 405 | The requested HTTP method is not allowed for this endpoint. | HTTP method is not supported by the requested endpoint route. |
| `UNSUPPORTED_MEDIA_TYPE` | 415 | The submitted media format is unsupported. Please use application/json. | Content-Type header is not `application/json`. |
| `TOO_MANY_REQUESTS` | 429 | Too many authentication requests. Please try again later. | Fixed-window rate limit (`10` req/min per IP) exceeded on `register`, `login`, or `refresh`. |
| `INTERNAL_ERROR` | 500 | Something went wrong on our end. Please try again later. | Unhandled server error (stack trace and sensitive details suppressed outside Development). |

