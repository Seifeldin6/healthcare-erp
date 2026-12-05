# Healthcare ERP - System Architecture & Workflows

## 1. High-Level System & Modular Monolith Architecture

```mermaid
graph TB
    subgraph Clients ["Client Applications"]
        MobileApp["Flutter Mobile App<br/>(Unified Patient Application)"]
        WebApp["React Web Portal<br/>(Consultant, Reception, Doctor & Admin Portal)"]
    end

    subgraph Backend [".NET 9 Backend (Erp.Api Modular Monolith)"]
        APIGateway["Minimal APIs, JWT Auth & Policies, Rate Limiter<br/>+ SignalR Hub (/hubs/consultation)"]

        subgraph Shared ["Erp.SharedKernel"]
            EventBus["In-Memory Event Bus (MediatR)"]
            Contracts["Integration Events (6 Cross-Module Contracts)"]
            Interfaces["Adapter & Service Interfaces<br/>(IVideoProvider, IPaymentGateway, IFileStorageService, IUserLookupService, ICurrentUserService, IPasswordHasher)"]
        end

        subgraph ActiveModules ["Active Modules"]
            CoreMod["Erp.Modules.Core<br/>(IAM, Refresh Tokens, Tenants, Global Patient EHR, Payments, AuditLog)"]
            ConsultMod["Erp.Modules.Consultations<br/>(Multi-Specialty Consultants, Slots, Cleanup Service, Chat, Video, Unified Rx)"]
            HospMod["Erp.Modules.HospitalBookings<br/>(Centers, Schedules, Online/Walk-In Bookings, Swaps, Visits, Print, Research Analytics)"]
        end

        subgraph FutureModules ["Planned Extension Modules (Plug & Play)"]
            ClinicMod["Clinic Referrals<br/>(Via HospitalBooking.Referral* Hooks)"]
            InpatientMod["Inpatient & Nursing<br/>(Beds/ADT, Vitals, eMAR)"]
            InventoryMod["Pharmacy & Inventory<br/>(Stock, Drug Schedules)"]
        end
    end

    subgraph Adapters ["Infrastructure & External Adapters"]
        VideoSDK["JitsiVideoProvider<br/>(Public Meet / Self-Hosted Jitsi)"]
        PaymentGW["MockPaymentGateway<br/>(Extensible to Paymob / Stripe)"]
        FileStore["LocalFileStorageService<br/>(Private App_Data/uploads outside wwwroot)"]
    end

    subgraph Database ["PostgreSQL (Single Instance, Isolated Schemas)"]
        CoreSchema[("Schema: core<br/>users, refresh_tokens, tenants, patients,<br/>patient_clinical_summaries, payments, audit_logs")]
        ConsultSchema[("Schema: consultations<br/>consultant_profiles, availability_slots, consultations,<br/>chat_rooms, chat_messages, video_sessions,<br/>prescriptions, prescription_items, herbs_catalog")]
        HospSchema[("Schema: hospital_bookings<br/>hospital_centers, departments, schedule_slots, bookings,<br/>booking_histories, booking_notifications,<br/>clinical_visits, visit_prescriptions, visit_prescription_items")]
    end

    MobileApp <==>|"REST + SignalR"| APIGateway
    WebApp <==>|"REST + SignalR"| APIGateway
    APIGateway --> CoreMod
    APIGateway --> ConsultMod
    APIGateway --> HospMod
    CoreMod <--> EventBus
    ConsultMod <--> EventBus
    HospMod <--> EventBus
    EventBus --- Contracts
    CoreMod --> Interfaces
    ConsultMod --> Interfaces
    HospMod --> Interfaces
    Interfaces --> VideoSDK
    Interfaces --> PaymentGW
    Interfaces --> FileStore
    CoreMod ==> CoreSchema
    ConsultMod ==> ConsultSchema
    HospMod ==> HospSchema
```

### 1.1 Active Modules & Schema Isolation

| Module Assembly | PostgreSQL Schema | Migrations History Table | Primary Responsibilities |
|---|---|---|---|
| `Erp.Modules.Core` | `core` | `core.__EFMigrationsHistory` | Authentication, JWT & SHA-256 refresh token rotation, tenant subscriptions, global `Patient` & `PatientClinicalSummary`, payment ledger (`Payments`), `AuditLogs`, `IUserLookupService` |
| `Erp.Modules.Consultations` | `consultations` | `consultations.__EFMigrationsHistory` | Multi-specialty consultant onboarding, calendar `AvailabilitySlot` management + `ExpiredSlotCleanupService`, approval-then-payment consultations, SignalR `ConsultationHub`, private attachments, video sessions, unified herbal + medication prescriptions |
| `Erp.Modules.HospitalBookings` | `hospital_bookings` | `hospital_bookings.__EFMigrationsHistory` | Hospitals/centers, departments, practitioner schedules, online paid & walk-in bookings, priority & online-slot protection, configurable reschedule/swap permissions, clinical visits, prescription CRUD, print payloads, patient summaries, dashboards, de-identified research analytics |

> [!IMPORTANT]
> Cross-module database joins are prohibited. Each module owns an independent `DbContext` (`CoreDbContext`, `ConsultationsDbContext`, `HospitalBookingsDbContext`) with `Guid` (`uuid`) primary keys and UTC `DateTimeOffset` (`timestamptz`) timestamps. Inter-module communication occurs strictly via `Erp.SharedKernel` integration events and interfaces (`IUserLookupService`, `IPaymentGateway`, `IFileStorageService`).

---

## 2. Identity, Roles & Authorization Policies

Authentication endpoints (`/api/core/auth/register-patient`, `register-pharmacist`, `register-consultant`, `login`, `refresh`) are guarded by the fixed-window `"auth"` rate limiter (`10` requests / `60` seconds per IP, returning `429 TOO_MANY_REQUESTS`). JWT Bearer tokens include SignalR query-string support (`?access_token=...` under `/hubs`).

### 2.1 Roles (`UserRole`)

| Role | Scope & Purpose |
|---|---|
| `Patient` | Global patient identity (`patientId` claim); books telehealth consultations and online hospital slots, manages clinical summary, joins chat/video, views visit summaries & notifications |
| `Reception` | Hospital front-desk staff (tenant-scoped, provisioned via `POST /api/core/auth/register-staff`); registers walk-in bookings (`Cash`/`Card`/`POS`), manages schedules, check-ins, no-shows, and conditionally reschedules/swaps |
| `Pharmacist` | Consultation specialist (`ClinicalPharmacy`, `HerbalAndComplementaryMedicine`, `HerbalMedicine`); accepts consultations, triggers video calls, issues unified prescriptions |
| `Doctor` | Serves as a multi-specialty consultant in `Consultations` and as an attending hospital physician in `HospitalBookings` (completes `ClinicalVisit`, manages `VisitPrescription` items, views filtered visit dashboards & de-identified research analytics) |
| `Nurse` | Hospital clinical support role (`HospitalStaff` policy); read access to hospital bookings, visit summaries, printable records, and visit dashboards |
| `TenantAdmin` | Hospital/organization administrator; registers staff (`TenantAdmin`, `Reception`, `Doctor`, `Nurse`), configures hospital centers/departments and `AllowReceptionRescheduleOrSwap`, always permitted to reschedule/swap and view analytics |
| `SuperAdmin` | Platform-level administrator with elevated access across administrative and clinical governance endpoints |

### 2.2 Authorization Policies (`Erp.Api/Program.cs`)

| Policy Name | Permitted Roles | Enforced Endpoints |
|---|---|---|
| `PatientOnly` | `Patient` | Patient clinical summary (`/me/clinical-summary`), payment checkout, creating consultations, online hospital bookings (`/bookings/online`), `/notifications/me`, `/patients/me/visits` |
| `PharmacistOnly` | `Pharmacist` | Reserved for pharmacist-exclusive endpoints |
| `ClinicalStaff` | `Pharmacist`, `Doctor` | Reading patient clinical summary by `patientId`, consultant profile/availability/slot management, accepting/rejecting consultations, start/end video, issuing consultation prescriptions |
| `HospitalAdmin` | `SuperAdmin`, `TenantAdmin` | Provisioning staff (`/api/core/auth/register-staff`), creating hospital centers, updating hospital settings (`AllowReceptionRescheduleOrSwap`), adding departments |
| `HospitalFrontDesk` | `SuperAdmin`, `TenantAdmin`, `Reception` | Walk-in bookings (`/bookings/walk-in`), deleting unbooked schedule slots, check-in, mark no-show, reschedule & swap bookings |
| `HospitalDoctor` | `SuperAdmin`, `TenantAdmin`, `Doctor` | Completing clinical visits (`/bookings/{bookingId}/visit`), adding/updating/removing visit prescription items |
| `HospitalStaff` | `SuperAdmin`, `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | Viewing any patient's hospital visit history (`/patients/{patientId}/visits`) and filtered visit dashboard reports (`/reports/visits`) |

> [!NOTE]
> Additional inline role policies in endpoint definitions cover multi-role combinations: `POST /api/hospital-bookings/schedules/slots` (`SuperAdmin`, `TenantAdmin`, `Reception`, `Doctor`), `GET /api/hospital-bookings/analytics/research` (`SuperAdmin`, `TenantAdmin`, `Doctor`), and `GET /api/consultations` (`Patient`, `Pharmacist`, `SuperAdmin`, `Doctor`). Ownership/IDOR checks additionally verify participant identity inside handlers (e.g., `Doctor` ownership of a booking/visit, consultation participant verification, patient ownership on notifications/bookings/attachments).

---

## 3. Cross-Module Integration Events (`Erp.SharedKernel/Events`)

```mermaid
flowchart LR
    CorePay["Core: PaymentEndpoints"] -->|"ConsultationPaidIntegrationEvent"| ConsultHandler["Consultations: ConsultationPaidHandler<br/>(Books Held Slot, Confirms Consultation, Opens ChatRoom)"]
    ConsultRx["Consultations: ConsultationEndpoints"] -->|"PrescriptionIssuedIntegrationEvent"| CoreRxHandler["Core: PrescriptionIssuedHandler<br/>(Appends Herbs & Meds to PatientClinicalSummary)"]
    HospPay["HospitalBookings: BookingEndpoints"] -->|"HospitalBookingPaidIntegrationEvent"| CorePayLedger["Core: HospitalBookingPaidHandler<br/>(Idempotently Records Paid Payment Ledger)"]
    HospVisit["HospitalBookings: VisitAndAnalyticsEndpoints"] -->|"HospitalVisitCompletedIntegrationEvent"| CoreVisitHandler["Core: HospitalVisitCompletedHandler<br/>(Appends Visit & Rx to ActiveMedicationsJson)"]
    HospBooking["HospitalBookings: BookingEndpoints"] -->|"BookingRescheduledIntegrationEvent<br/>BookingsSwappedIntegrationEvent"| Consumers["In-Memory MediatR Bus<br/>(Audit / Future Push Adapters)"]
```

| Event (`Erp.SharedKernel.Events`) | Publisher | Handler & Schema Effect |
|---|---|---|
| `ConsultationPaidIntegrationEvent` | `Core` (`PaymentEndpoints`) | `ConsultationPaidHandler` (`Consultations`): verifies consultation is `AcceptedAwaitingPayment` and patient matches; books held `AvailabilitySlot` (transitions to `Confirmed`) or opens ad-hoc chat (`ActiveChat`), and creates `ChatRoom` |
| `PrescriptionIssuedIntegrationEvent` | `Consultations` (`ConsultationEndpoints`) | `PrescriptionIssuedHandler` (`Core`): appends herbal items to `PatientClinicalSummary.ActiveHerbalPrescriptionsJson` and medication items to `ActiveMedicationsJson` |
| `HospitalBookingPaidIntegrationEvent` | `HospitalBookings` (`BookingEndpoints`) | `HospitalBookingPaidHandler` (`Core`): idempotently creates a `Paid` `Payment` record in `core.payments` (`ReferenceModule = "HospitalBookings"`) for online hospital bookings |
| `BookingRescheduledIntegrationEvent` | `HospitalBookings` (`BookingEndpoints`) | Published after transactional slot swap (`PreviousStartUtc` -> `NewStartUtc` with `Reason`) for downstream notification/audit consumers |
| `BookingsSwappedIntegrationEvent` | `HospitalBookings` (`BookingEndpoints`) | Published after atomic two-booking swap with both `BookingId` and `PatientId` pairs and `Reason` |
| `HospitalVisitCompletedIntegrationEvent` | `HospitalBookings` (`VisitAndAnalyticsEndpoints`) | `HospitalVisitCompletedHandler` (`Core`): appends completed hospital visit summary (hospital name, doctor, specialty, visit timestamp, diagnosis, prescription number, medications) into `PatientClinicalSummary.ActiveMedicationsJson` |

---

## 4. Multi-Specialty Consultations Architecture (`Erp.Modules.Consultations`)

### 4.1 Key Capabilities & Concurrency Guarantees
- **Multi-Specialty Support**: `ConsultantProfile` separates `ConsultantType` (`Pharmacist`, `Doctor`, `Specialist`) from `ConsultationSpecialization` (`ClinicalPharmacy`, `HerbalAndComplementaryMedicine`, `HerbalMedicine`, `Orthopedics`, `InternalMedicine`, `Dermatology`, `Nutrition`, `GeneralPractice`) and filters public listings by both dimensions.
- **Calendar Slot Concurrency (`AvailabilitySlot`)**:
  - Slot creation validates against overlaps (`409 SLOT_OVERLAP`) and supports bulk generation up to 200 slots per request.
  - Configured with PostgreSQL `xmin` optimistic concurrency token (`IsRowVersion()`).
  - Booking a slot in `POST /api/consultations` executes inside a DB transaction using an atomic conditional `ExecuteUpdateAsync` (`Status == Available && StartAtUtc > now`) to transition the slot to `Held` (`HeldUntilUtc = now + 30 min`) before inserting the `Consultation` (`PendingApproval`), preventing double-booking under race conditions.
- **Automatic Hold Cleanup (`ExpiredSlotCleanupService`)**:
  - Hosted `BackgroundService` running every 1 minute (`PeriodicTimer`).
  - Scans `availability_slots` where `Status == Held && HeldUntilUtc <= now`, transitions matching `PendingApproval` / `AcceptedAwaitingPayment` consultations to `Expired`, and calls `slot.Release()` so timed-out holds return cleanly to `Available`.
- **Private Attachment Storage (`LocalFileStorageService`)**:
  - Stores consultation chat attachments (images: `image/jpeg`, `image/png`, `image/webp`; documents: `application/pdf`; max `5 MB`) via `IFileStorageService` inside `App_Data/uploads` (or `FileStorage:RootPath`), strictly outside `wwwroot`.
  - Saves files with generated GUID filenames (`Guid.NewGuid():N + extension`), validates canonical base-path boundaries to block directory traversal, and streams files exclusively through `GET /api/consultations/{id}/attachments/{storedFileName}` after verifying caller participation (`403 FORBIDDEN` for non-participants).
- **Unified Prescriptions**:
  - `Prescription` contains `PrescriptionItem` entries typed as either `Herb` (optionally linked to `herbs_catalog`) or `Medication`.
  - Issuing a prescription completes the consultation, locks `ChatRoom.IsReadOnly = true`, broadcasts `PrescriptionIssued` to the SignalR room, and publishes `PrescriptionIssuedIntegrationEvent`.

### 4.2 Consultations End-to-End Sequence Flow

```mermaid
sequenceDiagram
    autonumber
    actor Patient as Patient (Flutter)
    participant API as .NET 9 Backend & SignalR
    participant DB as PostgreSQL (consultations / core)
    actor Consultant as Consultant (Pharmacist / Doctor)

    Patient->>API: GET /api/consultations/consultants?consultantType=...&specialization=...
    API-->>Patient: Approved & available consultants
    Patient->>API: GET /api/consultations/consultants/{id}/slots
    API-->>Patient: Available future UTC calendar slots
    Patient->>API: POST /api/consultations (availabilitySlotId, symptoms, consent)
    API->>DB: Tx: atomic ExecuteUpdateAsync slot -> Held (30m) + insert Consultation (PendingApproval)

    Consultant->>API: GET /api/core/patients/{id}/clinical-summary (AuditActionType.AccessClinicalSummary logged)
    Consultant->>API: POST /api/consultations/{id}/accept
    API->>DB: Status -> AcceptedAwaitingPayment (slot stays Held)
    Patient->>API: POST /api/core/payments/checkout
    API->>DB: Record Core Payment + publish ConsultationPaidIntegrationEvent -> slot Booked, Status Confirmed, open ChatRoom

    Patient->>API: POST /api/consultations/{id}/attachments (Private App_Data/uploads)
    Patient->>API: SignalR: SendMessage (Text / Image / File)
    API-->>Consultant: SignalR: ReceiveMessage

    Consultant->>API: POST /api/consultations/{id}/start-video
    API->>API: IVideoProvider (Jitsi room & token)
    API->>DB: Status -> InVideoCall
    API-->>Patient: SignalR: VideoCallStarted & IncomingVideoCall

    Consultant->>API: POST /api/consultations/{id}/prescriptions (Herbs + Medications)
    API->>DB: Save Prescription + Status Completed + ChatRoom Read-Only + publish PrescriptionIssuedIntegrationEvent
    API-->>Patient: SignalR: PrescriptionIssued (Chat locked, Core ClinicalSummary updated)
```

### 4.3 Consultation State Machine

```mermaid
stateDiagram-v2
    [*] --> PendingApproval : Patient books calendar slot (Slot Held)
    [*] --> Pending : Patient submits ad-hoc request
    PendingApproval --> Rejected : Consultant rejects (Slot Released)
    Pending --> Rejected : Consultant rejects
    PendingApproval --> Expired : Hold timeout via ExpiredSlotCleanupService (Slot Released)
    Pending --> Expired : Timeout without response
    PendingApproval --> AcceptedAwaitingPayment : Consultant accepts
    Pending --> AcceptedAwaitingPayment : Consultant accepts
    AcceptedAwaitingPayment --> Expired : Payment timeout (Slot Released)
    AcceptedAwaitingPayment --> Confirmed : Slot booking paid (Slot Booked, Chat opens)
    AcceptedAwaitingPayment --> ActiveChat : Ad-hoc booking paid (Chat opens)
    Confirmed --> InVideoCall : Consultant starts video
    ActiveChat --> InVideoCall : Consultant starts video
    InVideoCall --> ActiveChat : Video call ends
    Confirmed --> Completed : Consultant issues Prescription
    ActiveChat --> Completed : Consultant issues Prescription
    Rejected --> [*]
    Expired --> [*]
    Completed --> [*] : Chat Read-Only & ClinicalSummary updated
```

---

## 5. Hospital Bookings Architecture & Guarantees (`Erp.Modules.HospitalBookings`)

### 5.1 Online Bookings vs. Manual Walk-In & Priority Protection
- **Online Paid Bookings (`POST /api/hospital-bookings/bookings/online`)**:
  - `PatientOnly` books an available future `PractitionerScheduleSlot` (`OnlineGateway`, `Paid`), claiming the slot transactionally with atomic `ExecuteUpdateAsync` (`Status == Available -> Booked`) and PostgreSQL `xmin` concurrency protection on both `PractitionerScheduleSlot` and `HospitalBooking`.
  - Records `BookingHistory` (`Created`) and publishes `HospitalBookingPaidIntegrationEvent` so `Core` persists an idempotent `Payment` record.
- **Manual Walk-In Bookings (`POST /api/hospital-bookings/bookings/walk-in`)**:
  - `HospitalFrontDesk` (`SuperAdmin`, `TenantAdmin`, `Reception`) records immediate reception arrival with payment method restricted to `Cash`, `Card`, or `POS`.
  - Supports either claiming a published `ScheduleSlotId` or creating an ad-hoc window (`ScheduledStartUtc` / `ScheduledEndUtc`).
- **Online Paid Slot Protection (`ONLINE_PAID_SLOT_PROTECTED`)**:
  - Before accepting any walk-in (slot-based or time-window-based), the handler checks for active (`Status != Cancelled && Status != NoShow`) `BookingType.Online` + `BookingPaymentStatus.Paid` bookings on the slot or overlapping `[ScheduledStartUtc, ScheduledEndUtc)`. Any collision returns `409 ONLINE_PAID_SLOT_PROTECTED`.
  - Queue ordering (`GET /api/hospital-bookings/bookings`) preserves appointment time (`ScheduledStartUtc`), urgency (`Priority` descending: `Emergency` > `Urgent` > `Normal`), and first-booked-first-served baseline (`BookedAtUtc` ascending).

### 5.2 Reschedule, Swap, Reception Permission & Audit/Notifications
- **Configurable Center Permission**: `HospitalCenter.AllowReceptionRescheduleOrSwap` (`PUT /api/hospital-bookings/hospitals/{id}/settings` by `HospitalAdmin`) controls whether `Reception` can call `POST .../reschedule` or `POST .../swap`. When `false`, requests by `Reception` return `403 RECEPTION_PERMISSION_DENIED`; `TenantAdmin` and `SuperAdmin` remain authorized.
- **Atomic Mutation & Traceability**: Both reschedule and swap execute inside a single DB transaction (`Confirmed` or `CheckedIn` bookings only), updating slot statuses via `ExecuteUpdateAsync`, mutating bookings, appending immutable `BookingHistory` rows (`PreviousSlotId`, `NewSlotId`, `PreviousStartUtc`, `NewStartUtc`, `SwappedWithBookingId`, `PerformedByUserId`, `PerformedByRole`, `Notes`), inserting patient-facing `BookingNotification` entries (`GET /api/hospital-bookings/notifications/me`), and publishing `BookingRescheduledIntegrationEvent` / `BookingsSwappedIntegrationEvent`.

```mermaid
flowchart TD
    Req["Reschedule or Swap Request<br/>(HospitalFrontDesk)"] --> RoleCheck{"Caller Role == Reception?"}
    RoleCheck -->|No: Admin / SuperAdmin| ValidState
    RoleCheck -->|Yes| PermCheck{"HospitalCenter.<br/>AllowReceptionRescheduleOrSwap?"}
    PermCheck -->|false| Deny["403 RECEPTION_PERMISSION_DENIED"]
    PermCheck -->|true| ValidState{"Booking Status is<br/>Confirmed or CheckedIn?"}
    ValidState -->|No| Conflict["409 INVALID_STATUS_TRANSITION"]
    ValidState -->|Yes| Tx["Begin DB Transaction:<br/>Atomic Slot Update + Booking Update<br/>+ Immutable BookingHistory<br/>+ Patient BookingNotification"]
    Tx --> Pub["Publish Integration Event<br/>(BookingRescheduled / BookingsSwapped)"]
```

### 5.3 Clinical Visits, Prescriptions, Print, Dashboards & Research Analytics
- **Clinical Visit & Prescription CRUD**:
  - `POST /api/hospital-bookings/bookings/{bookingId}/visit` (`HospitalDoctor`, enforcing doctor assignment check) records `ClinicalVisit` (complaint, diagnosis, notes, `VitalsJson`), generates `VisitPrescription` (`RXH-...`) with structured `VisitPrescriptionItem` rows, marks the booking `Completed`, appends `BookingHistory`, and publishes `HospitalVisitCompletedIntegrationEvent`.
  - Post-visit prescription adjustments remain clean via `POST`, `PUT`, and `DELETE` on `/api/hospital-bookings/visits/{visitId}/prescription/items` (using soft deletion on item removal).
- **Print-Ready Payload & Patient Summaries**:
  - `GET /api/hospital-bookings/visits/{visitId}/print` returns a single print-ready document (`hospitalName`, `hospitalAddress`, `hospitalPhone`, `departmentName`, `roomNumber`, `doctorName`, `specialty`, `patientName`, `visitDateUtc`, `diagnosis`, `clinicalNotes`, `vitalsJson`, `prescriptionNumber`, `generalInstructions`, `followUpDateUtc`, `prescriptionItems`) accessible to hospital staff and the owning patient.
  - `GET /api/hospital-bookings/patients/me/visits` (and `/patients/{patientId}/visits` for staff) serves paginated completed visit summaries alongside automatic updates synced to `Core.PatientClinicalSummary`.
- **Filtered Dashboards & De-Identified Research Analytics**:
  - `GET /api/hospital-bookings/reports/visits` (`HospitalStaff`, automatically scoped to the calling `Doctor` unless `doctorUserId` is queried by privileged roles) provides paged operational reports filtered by `from`, `to`, `hospitalCenterId`, `doctorUserId`, `specialty`, `bookingType`, and `status`.
  - `GET /api/hospital-bookings/analytics/research` (`SuperAdmin`, `TenantAdmin`, `Doctor`) returns **aggregated, de-identified** management and clinical research metrics (counts by channel, completed/cancelled/no-show totals, paid revenue, `bySpecialty`, top 25 `byDiagnosis` with percentages, `byStatus`, `dailyTrends`) with **zero raw PII** (no `PatientId`, names, national IDs, emails, or phone numbers).

### 5.4 Future Clinic Referral Extension Hooks
- `HospitalBooking` includes nullable `ReferralSourceType` (`varchar(64)`), `ReferralReferenceId` (`uuid`), and `ReferralNotes` (`varchar(1024)`) columns accepted in both online and walk-in booking contracts, allowing future `Clinic` or `Consultations` referral workflows to link directly to hospital appointments without schema refactoring.

---

## 6. Data Privacy & Multi-Tenancy Access Rules

```mermaid
graph LR
    subgraph GlobalData ["Global Patient Data (core schema)"]
        MasterProfile["Patient Identity & Profile"]
        VitalHistory["PatientClinicalSummary<br/>(Allergies, Conditions, Active Meds & Herbal Rx)"]
    end
    subgraph HospitalData ["Hospital Bookings & Clinical Visits (hospital_bookings schema)"]
        HospOps["Bookings, Queues, History, Notifications"]
        HospVisits["ClinicalVisits, VisitPrescriptions"]
        ResearchAgg["De-Identified Research Analytics (Zero PII)"]
    end
    subgraph ConsultData ["Consultations (consultations schema)"]
        ConsultSession["Slots, Chat Rooms & Private Attachments,<br/>Video Sessions, Unified Prescriptions"]
    end

    PatientApp["Patient App (Flutter)"] ==>|Read / Update Own Summary| GlobalData
    PatientApp ==>|Book Online, Notifications, Visits & Print| HospitalData
    PatientApp ==>|Book Slots, Chat, Attachments, Video, Rx| ConsultData

    HospPortal["Hospital Portal (Admin / Reception / Doctor / Nurse)"] -->|Manage & Print Within Policy| HospOps
    HospPortal -->|Doctor Visits, Rx & Dashboards| HospVisits
    HospPortal -->|Admin / Doctor Only, Zero PII| ResearchAgg
    HospPortal -.->|Doctor Audit-Logged Read| VitalHistory

    ConsultPortal["Consultant Portal (Pharmacist / Doctor)"] -->|Participant-Only Read & Write| ConsultData
    ConsultPortal -.->|ClinicalStaff Audit-Logged Read| VitalHistory
    ConsultPortal x--x|Access Denied Across Unrelated Patients| HospOps
```
