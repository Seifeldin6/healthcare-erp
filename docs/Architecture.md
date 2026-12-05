# Healthcare ERP - System Architecture & Workflows

## 1. High-Level System & Modular Monolith Architecture

```mermaid
graph TB
    subgraph Clients ["Client Applications"]
        MobileApp["Flutter Mobile App<br/>(Unified Patient Application)"]
        WebApp["React Web Portal<br/>(Consultant, Reception, Doctor, TenantAdmin & SuperAdmin Portal)"]
    end

    subgraph Backend [".NET 9 Backend (Erp.Api Modular Monolith)"]
        APIGateway["Minimal APIs, JWT Auth & Policies, Rate Limiter<br/>+ SignalR Hubs (/hubs/consultation, /hubs/notifications)"]

        subgraph Shared ["Erp.SharedKernel"]
            EventBus["In-Memory Event Bus (MediatR)"]
            Contracts["Integration Events (13 Cross-Module Contracts)"]
            Interfaces["Contracts & Adapters<br/>(IAuditLogService, ISubscriptionStatusChecker, IUserProvisioningService,<br/>IConsultantMetricsReader, IPushNotificationSender, IVideoProvider,<br/>IPaymentGateway, IFileStorageService, IUserLookupService, ICurrentUserService,<br/>IPasswordHasher, IRegulatoryService)"]
        end

        subgraph ActiveModules ["Active Modules"]
            CoreMod["Erp.Modules.Core<br/>(IAM, Refresh Tokens, Tenants & Subscriptions, Dashboard,<br/>Patient EHR, Payments & Atomic Refunds, Unified Notifications, AuditLog)"]
            ConsultMod["Erp.Modules.Consultations<br/>(ConsultationSpecialization Profiles, Subscriptions, Slots,<br/>Cleanup Service, Chat, Video, Unified Rx)"]
            HospMod["Erp.Modules.HospitalBookings<br/>(Centers, Departments, Schedules & Hold Cleanup, Online/Walk-In Bookings,<br/>Swaps, Cancellations, Visits, Print, Research Analytics)"]
        end

        subgraph FutureModules ["Planned Extension Modules (Plug & Play)"]
            ClinicMod["Clinic Referrals<br/>(Via HospitalBooking.Referral* Hooks)"]
            InpatientMod["Inpatient & Nursing<br/>(Beds/ADT, Vitals, eMAR)"]
            InventoryMod["Pharmacy & Inventory<br/>(Stock, Drug Schedules)"]
        end
    end

    subgraph Adapters ["Infrastructure & External Adapters"]
        VideoSDK["JitsiVideoProvider<br/>(Public Meet / Self-Hosted Jitsi)"]
        PaymentGW["MockPaymentGateway<br/>(Extensible Charge & RefundAsync Adapter)"]
        FileStore["LocalFileStorageService<br/>(Private App_Data/uploads outside wwwroot)"]
        PushAdapter["NoOpPushNotificationSender<br/>(Extensible to FCM / APNs)"]
    end

    subgraph Database ["PostgreSQL (Single Instance, Isolated Schemas)"]
        CoreSchema[("Schema: core<br/>users, refresh_tokens, tenants, patients,<br/>patient_clinical_summaries, payments, notifications, audit_logs")]
        ConsultSchema[("Schema: consultations<br/>consultant_profiles, availability_slots, consultations,<br/>chat_rooms, chat_messages, video_sessions,<br/>prescriptions, prescription_items, herbs_catalog")]
        HospSchema[("Schema: hospital_bookings<br/>hospital_centers, departments, schedule_slots, bookings,<br/>booking_histories, clinical_visits, visit_prescriptions,<br/>visit_prescription_items")]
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
    Interfaces --> PushAdapter
    CoreMod ==> CoreSchema
    ConsultMod ==> ConsultSchema
    HospMod ==> HospSchema
```

### 1.1 Active Modules & Schema Isolation

| Module Assembly | PostgreSQL Schema | Migrations History Table | Primary Responsibilities |
|---|---|---|---|
| `Erp.Modules.Core` | `core` | `core.__EFMigrationsHistory` | Authentication (`Patient` public registration, internal staff/admin provisioning), JWT & SHA-256 refresh token rotation, tenant lifecycle & manual subscriptions, SuperAdmin platform overview dashboard (`GET /api/admin/dashboard`), global `Patient` & `PatientClinicalSummary`, `Payment` ledger & atomic `Refunding` claim workflow, unified `Notification` inbox + SignalR dispatch (`core.notifications`), `AuditLog`, cross-module Core services |
| `Erp.Modules.Consultations` | `consultations` | `consultations.__EFMigrationsHistory` | Unified `ConsultationSpecialization` consultant onboarding & manual subscriptions, calendar `AvailabilitySlot` management + `ExpiredSlotCleanupService`, approval-then-payment consultations, cancellation & slot release, `IConsultantMetricsReader`, SignalR `ConsultationHub` (`/hubs/consultation`), private chat attachments, video sessions, unified herbal + medication prescriptions |
| `Erp.Modules.HospitalBookings` | `hospital_bookings` | `hospital_bookings.__EFMigrationsHistory` | Hospitals/centers provisioned on `TenantProvisionedIntegrationEvent`, departments, practitioner schedule slots, configurable slot holds (`HospitalBookings:SlotHoldMinutes`) + `ExpiredHospitalSlotCleanupService`, online paid & walk-in bookings, priority & online-slot protection, configurable reschedule/swap permissions, cancellations with 24h cutoff, clinical visits, prescription CRUD, print payloads, patient summaries, dashboards, de-identified research analytics |

> [!IMPORTANT]
> Cross-module database joins are prohibited. Each module owns an independent `DbContext` (`CoreDbContext`, `ConsultationsDbContext`, `HospitalBookingsDbContext`) with `Guid` (`uuid`) primary keys and UTC `DateTimeOffset` (`timestamptz`) timestamps. Inter-module communication occurs strictly via `Erp.SharedKernel` integration events and interfaces.

---

## 2. Roles, Governance & Authorization Policies

Authentication endpoints (`/api/core/auth/register-patient`, `register-staff`, `login`, `refresh`, `logout`) are guarded by the fixed-window `"auth"` rate limiter (`10` requests / `60` seconds per IP, returning `429 TOO_MANY_REQUESTS`). JWT Bearer tokens include SignalR query-string support (`?access_token=...` under `/hubs`).

Public self-registration (`POST /api/core/auth/register-patient`) is restricted strictly to `Patient` accounts. All `SuperAdmin`, `TenantAdmin`, `Doctor`, `Reception`, `Nurse`, and `Consultant` accounts are provisioned internally through authorized endpoints (`IUserProvisioningService`). Legacy public self-registration endpoints for consultants/pharmacists are disabled and removed.

### 2.1 Roles & Governance Split (`UserRole`)

| Role | Governance Scope & Core Capabilities |
|---|---|
| `SuperAdmin` | Platform-level governance across multi-`SuperAdmin` accounts (`/api/admin/superadmins`, guarded by `CANNOT_DEACTIVATE_SELF` and `LAST_SUPERADMIN_PROTECTED`; initial account seeded via `SUPERADMIN_EMAIL` / `SUPERADMIN_PASSWORD` with Development fallback). Provisions tenants + initial `TenantAdmin` (`/api/admin/tenants`), global staff users (`/api/admin/users`), and consultants (`/api/admin/consultants`); manages manual hospital and consultant subscriptions (`PATCH .../subscription` with mandatory `Reason`); views aggregated platform overview metrics (`GET /api/admin/dashboard`); and holds strictly **read-only** oversight over platform payments (`GET /api/admin/payments`). Does not execute operational refunds. |
| `TenantAdmin` | Hospital/tenant administrator strictly scoped to `currentUser.TenantId`. Provisions and manages tenant staff (`Doctor`, `Reception`, `Nurse` via `/api/tenant/staff`), configures hospital settings (`PATCH /api/tenant/settings`, `PUT /api/hospital-bookings/hospitals/{id}/settings`), manages hospital centers/departments/schedules, is always permitted to reschedule/swap bookings, and lists/approves refunds exclusively for their own tenant's hospital payments (`/api/tenant/payments`, `POST /api/tenant/payments/{paymentId}/approve-refund`) with strict tenant IDOR protection. |
| `Consultant` | Independently subscribed telehealth/consultation specialist unified under `ConsultationSpecialization`. Manages own profile, availability, and calendar slots; accepts, rejects, cancels, and conducts consultations (chat/video/unified prescriptions); and lists/approves refunds exclusively for their own consultation payments (`/api/consultations/payments`, `POST /api/consultations/payments/{paymentId}/approve-refund`) with strict `ProviderUserId` ownership enforcement. |
| `Doctor` | Serves as a `ClinicalStaff` specialist in `Consultations` and/or an attending tenant hospital physician in `HospitalBookings` (completes `ClinicalVisit`, manages `VisitPrescription` items, views filtered visit dashboards & de-identified research analytics). |
| `Pharmacist` | Supported in `UserRole` alongside `Consultant` and included in `ClinicalStaff` and `PharmacistOnly` policies for specialized consultation workflows. |
| `Reception` | Tenant-scoped hospital front-desk staff; registers walk-in bookings (`Cash`, `Card`, `POS`), manages schedules, check-ins, no-shows, and cancellations, and conditionally reschedules/swaps when `HospitalCenter.AllowReceptionRescheduleOrSwap` is enabled. |
| `Nurse` | Tenant-scoped hospital clinical support role (`HospitalStaff` policy); read access to hospital bookings, patient visit summaries, printable visit records, and filtered visit reports. |
| `Patient` | Global patient identity (`patientId` claim); books telehealth consultations and online hospital slots (including temporary slot holds), completes payments, cancels bookings, manages own clinical summary, joins chat/video, views completed visit summaries, and manages own unified notification inbox (`/api/core/notifications`). |

### 2.2 Authorization Policies (`Erp.Api/Program.cs`)

| Policy Name | Permitted Roles | Enforced Endpoints |
|---|---|---|
| `PatientOnly` | `Patient` | Patient clinical summary (`/me/clinical-summary`), payment checkout (`/api/core/payments/checkout`, `/mock-pay`), creating consultations, slot holds (`/schedules/slots/{slotId}/hold`), online hospital bookings (`/bookings/online`), `/patients/me/visits` |
| `PharmacistOnly` | `Pharmacist` | Reserved for pharmacist-exclusive endpoints |
| `ClinicalStaff` | `Consultant`, `Pharmacist`, `Doctor` | Reading patient clinical summary by `patientId`, consultant profile/availability/slot management (`/api/consultations/consultants/me*`), accepting/rejecting consultations, start/end video, issuing prescriptions, consultation refund inbox & approvals (`/api/consultations/payments*`) |
| `SuperAdmin` | `SuperAdmin` | Multi-SuperAdmin governance (`/api/admin/superadmins`), tenant & subscription provisioning (`/api/admin/tenants*`), global user management (`/api/admin/users*`), consultant provisioning & subscriptions (`/api/admin/consultants*`), consultant verification (`POST .../consultants/{id}/verify`), platform dashboard (`GET /api/admin/dashboard`), read-only payment overview (`GET /api/admin/payments`) |
| `TenantAdmin` | `TenantAdmin` | Tenant staff provisioning & status management (`/api/tenant/staff*`), tenant hospital settings (`PATCH /api/tenant/settings`), tenant refund queue & approvals (`/api/tenant/payments*`) |
| `HospitalAdmin` | `SuperAdmin`, `TenantAdmin` | Legacy staff provisioning (`/api/core/auth/register-staff`), creating hospital centers, updating hospital settings (`PUT /api/hospital-bookings/hospitals/{id}/settings`), adding departments |
| `HospitalFrontDesk` | `SuperAdmin`, `TenantAdmin`, `Reception` | Walk-in bookings (`/bookings/walk-in`), deleting unbooked schedule slots, check-in, mark no-show, reschedule & swap bookings |
| `HospitalDoctor` | `SuperAdmin`, `TenantAdmin`, `Doctor` | Completing clinical visits (`/bookings/{bookingId}/visit`), adding/updating/removing visit prescription items |
| `HospitalStaff` | `SuperAdmin`, `TenantAdmin`, `Reception`, `Doctor`, `Nurse` | Viewing any patient's hospital visit history (`/patients/{patientId}/visits`) and filtered visit dashboard reports (`/reports/visits`) |

> [!NOTE]
> Additional endpoint authorization checks cover shared/participant endpoints: `POST /api/consultations/{id}/cancel` (`Patient`, `Consultant`, `Pharmacist`, `Doctor`, `SuperAdmin`), `POST /api/hospital-bookings/bookings/{id}/cancel` (`Patient`, `Reception`, `TenantAdmin`, `SuperAdmin`), `POST /api/hospital-bookings/schedules/slots` (`SuperAdmin`, `TenantAdmin`, `Reception`, `Doctor`), `GET /api/hospital-bookings/analytics/research` (`SuperAdmin`, `TenantAdmin`, `Doctor`), `GET /api/consultations` (`Patient`, `Consultant`, `Pharmacist`, `Doctor`, `SuperAdmin`), and authenticated user inbox endpoints (`/api/core/notifications*`). Handlers additionally enforce strict tenant isolation and resource-level IDOR checks.

---

## 3. SharedKernel Contracts & Integration Events

### 3.1 Cross-Module Interfaces (`Erp.SharedKernel/Interfaces`)

| Contract | Purpose | Implementation |
|---|---|---|
| `IAuditLogService` | Appends structured `AuditLog` rows into `core.audit_logs` for clinical summary access and governance actions | `Core` (`AuditLogService`) |
| `ISubscriptionStatusChecker` | Checks whether a `Tenant` is active, has `SubscriptionStatus.Active`, and is not past `SubscriptionExpiresAtUtc` | `Core` (`SubscriptionStatusChecker`) |
| `IUserProvisioningService` | Atomically creates internal user accounts (and syncs/checks uniqueness) across module provisioning flows | `Core` (`UserProvisioningService`) |
| `IConsultantMetricsReader` | Exposes grouped consultant subscription metrics to `Core` (`GET /api/admin/dashboard`) and resolves consultation payment ownership (`ConsultantUserId`, `TenantId`) during checkout without cross-schema DB joins | `Consultations` (`ConsultantMetricsReader`) |
| `IPushNotificationSender` | Out-of-band mobile/browser push notification delivery hook invoked safely after persisting `core.notifications` | `Erp.Api` (`NoOpPushNotificationSender`) |
| `IUserLookupService` | Resolves user, patient, and basic profile metadata across schemas without DB joins | `Core` (`UserLookupService`) |
| `ICurrentUserService` | Exposes authenticated `UserId`, `TenantId`, `PatientId`, `Role`, and `IsAuthenticated` from JWT claims | `Erp.Api` (`CurrentUserService`) |
| `IPaymentGateway` | Payment intent creation, confirmation, and `RefundAsync(...) -> RefundResult` execution | `Core` (`MockPaymentGateway`) |
| `IVideoProvider` | Creates Jitsi rooms and participant tokens for consultation video sessions | `Erp.Api` (`JitsiVideoProvider`) |
| `IFileStorageService` | Stores and retrieves private attachment streams outside `wwwroot` | `Erp.Api` (`LocalFileStorageService`) |
| `IPasswordHasher` | Password hashing and verification for IAM | `Core` (`PasswordHasher`) |
| `IRegulatoryService` | Pluggable regulatory verification interface for healthcare credentials | `Consultations` / `Erp.Api` |

### 3.2 Integration Events (`Erp.SharedKernel/Events`)

```mermaid
flowchart LR
    CoreAdmin["Core: AdminEndpoints / Consultations: AdminConsultantEndpoints"] -->|"TenantProvisionedIntegrationEvent<br/>SubscriptionStatusChangedIntegrationEvent"| SubConsumers["HospitalBookings: TenantProvisionedHandler<br/>Core: NotificationEventHandlers"]
    CorePay["Core: PaymentEndpoints"] -->|"ConsultationPaidIntegrationEvent"| ConsultHandler["Consultations: ConsultationPaidHandler"]
    ConsultHandler -->|"ConsultationConfirmedIntegrationEvent<br/>PaymentConfirmationFailedIntegrationEvent"| CoreHandlers["Core: NotificationEventHandlers /<br/>CancellationAndConsistencyHandlers"]
    ConsultRx["Consultations: ConsultationEndpoints"] -->|"PrescriptionIssuedIntegrationEvent<br/>ConsultationCancelledIntegrationEvent"| CoreRxCancel["Core: PrescriptionIssuedHandler /<br/>CancellationAndConsistencyHandlers /<br/>NotificationEventHandlers"]
    HospPay["HospitalBookings: BookingEndpoints"] -->|"HospitalBookingPaidIntegrationEvent<br/>BookingRescheduledIntegrationEvent<br/>BookingsSwappedIntegrationEvent<br/>HospitalBookingCancelledIntegrationEvent<br/>PaymentConfirmationFailedIntegrationEvent"| CoreHospHandlers["Core: HospitalBookingPaidHandler /<br/>CancellationAndConsistencyHandlers /<br/>NotificationEventHandlers"]
    HospVisit["HospitalBookings: VisitAndAnalyticsEndpoints"] -->|"HospitalVisitCompletedIntegrationEvent"| CoreVisitHandler["Core: HospitalVisitCompletedHandler"]
    CoreRefund["Core: RefundEndpoints"] -->|"PaymentRefundedIntegrationEvent"| SyncHandlers["HospitalBookings: PaymentRefundedHandler<br/>Core: NotificationEventHandlers"]
```

| Event (`Erp.SharedKernel.Events`) | Publisher | Consumers & Effect |
|---|---|---|
| `TenantProvisionedIntegrationEvent` | `Core` (`AdminEndpoints.CreateTenant` after `CommitAsync`) | `HospitalBookings` (`TenantProvisionedHandler`): idempotently seeds default `HospitalCenter` when `TenantType == Hospital` |
| `SubscriptionStatusChangedIntegrationEvent` | `Core` (`AdminEndpoints.UpdateTenantSubscription`) & `Consultations` (`AdminConsultantEndpoints.UpdateConsultantSubscription`) | `Core` (`NotificationEventHandlers`): dispatches `SUBSCRIPTION_UPDATED` notification to active `TenantAdmin`(s) or owning `Consultant` |
| `ConsultationPaidIntegrationEvent` | `Core` (`PaymentEndpoints`) | `Consultations` (`ConsultationPaidHandler`): transitions `AcceptedAwaitingPayment` consultation to `Confirmed`/`ActiveChat` and books held slot, or publishes `PaymentConfirmationFailedIntegrationEvent` on slot race failure |
| `ConsultationConfirmedIntegrationEvent` | `Consultations` (`ConsultationPaidHandler` after `SaveChangesAsync`) | `Core` (`NotificationEventHandlers`): dispatches `CONSULTATION_CONFIRMED` notifications to patient and provider |
| `ConsultationCancelledIntegrationEvent` | `Consultations` (`ConsultationEndpoints` after commit) | `Core` (`CancellationAndConsistencyHandlers` & `NotificationEventHandlers`): marks eligible payments `RefundPending` (or audits `NoRefundCancellation`), notifies patient & consultant (`CONSULTATION_CANCELLED` / `REFUND_PENDING`) |
| `PrescriptionIssuedIntegrationEvent` | `Consultations` (`ConsultationEndpoints`) | `Core` (`PrescriptionIssuedHandler`): appends herbs and medications to `PatientClinicalSummary` |
| `HospitalBookingPaidIntegrationEvent` | `HospitalBookings` (`BookingEndpoints.CreateOnlineBooking` after commit or rollback) | `Core` (`HospitalBookingPaidHandler` & `NotificationEventHandlers`): idempotently records `Paid` payment (with `TenantId` and `ProviderUserId`), dispatches `BOOKING_CONFIRMED` when `IsConfirmed == true` |
| `BookingRescheduledIntegrationEvent` | `HospitalBookings` (`BookingEndpoints` after commit) | `Core` (`NotificationEventHandlers`): dispatches `BOOKING_RESCHEDULED` notification to patient |
| `BookingsSwappedIntegrationEvent` | `HospitalBookings` (`BookingEndpoints` after commit) | `Core` (`NotificationEventHandlers`): dispatches `BOOKINGS_SWAPPED` notifications to both affected patients |
| `HospitalBookingCancelledIntegrationEvent` | `HospitalBookings` (`BookingEndpoints` after commit) | `Core` (`CancellationAndConsistencyHandlers` & `NotificationEventHandlers`): transitions online refundable payment to `RefundPending` (or audits `NoRefundCancellation`), dispatches `BOOKING_CANCELLED` to patient & doctor |
| `HospitalVisitCompletedIntegrationEvent` | `HospitalBookings` (`VisitAndAnalyticsEndpoints`) | `Core` (`HospitalVisitCompletedHandler`): appends visit & medication summary into `PatientClinicalSummary.ActiveMedicationsJson` |
| `PaymentConfirmationFailedIntegrationEvent` | `Consultations` (`ConsultationPaidHandler`) & `HospitalBookings` (`BookingEndpoints`) | `Core` (`CancellationAndConsistencyHandlers` & `NotificationEventHandlers`): transitions payment to `RequiresManualReview`, audits `PaymentRequiresManualReview`, and notifies operational owner (`PAYMENT_REQUIRES_MANUAL_REVIEW`) |
| `PaymentRefundedIntegrationEvent` | `Core` (`RefundEndpoints` after atomic refund completion) | `HospitalBookings` (`PaymentRefundedHandler`): marks booking `PaymentStatus = Refunded`; `Core` (`NotificationEventHandlers`): notifies patient (`REFUND_APPROVED`) |

---

## 4. Subscriptions, Cancellations, Refunds & Consistency

### 4.1 Manual Subscriptions & `ISubscriptionStatusChecker` Guard
- Both `Tenant` (`Core`) and `ConsultantProfile` (`Consultations`) carry `SubscriptionStatus` (`Pending`, `Active`, `Suspended`, `Expired`) and `SubscriptionExpiresAtUtc` (`DateTimeOffset?`).
- Subscriptions are managed manually by `SuperAdmin` (`PATCH /api/admin/tenants/{tenantId}/subscription` and `PATCH /api/admin/consultants/{consultantId}/subscription`) with a mandatory `Reason` stored in `AuditLog` and published via `SubscriptionStatusChangedIntegrationEvent`.
- **Subscription Guard (`403 SUBSCRIPTION_INACTIVE`)**:
  - `HospitalBookings` injects `ISubscriptionStatusChecker` to verify the tenant has `IsActive == true`, `SubscriptionStatus == Active`, and `SubscriptionExpiresAtUtc` not expired before creating schedule slots, holding slots, or creating online/walk-in bookings.
  - `Consultations` enforces `ConsultantProfile.HasActiveSubscription(utcNow)` before publishing availability slots or accepting new consultation bookings.
  - Read-only history, login, dashboards, and completing already-paid/confirmed appointments remain permitted when a subscription expires or is suspended.

### 4.2 Cancellations, Refunds & Payment Consistency Guarantees

```mermaid
flowchart TD
    CancelReq["Cancel Request<br/>(Consultation / Hospital Booking)"] --> StateCheck{"Already Completed<br/>or Cancelled?"}
    StateCheck -->|Yes| ConflictState["409 CANNOT_CANCEL_COMPLETED /<br/>ALREADY_CANCELLED"]
    StateCheck -->|No| RoleCheck{"Caller is Staff,<br/>Provider or Admin?"}
    RoleCheck -->|Yes| Eligible["IsRefundEligible = true"]
    RoleCheck -->|No: Patient| CutoffCheck{"ScheduledStartUtc - UtcNow<br/>>= 24 hours?"}
    CutoffCheck -->|Yes| Eligible
    CutoffCheck -->|No or Unscheduled| NoRefund["IsRefundEligible = false<br/>(Retain Paid + Audit NoRefundCancellation)"]
    Eligible --> Channel{"Payment Channel"}
    Channel -->|Walk-In| Desk["HospitalBooking PaymentStatus -> RefundedAtDesk"]
    Channel -->|Online| CorePending["Core Payment.Status -> RefundPending"]
    CorePending --> OwnerClaim["TenantAdmin (/api/tenant/payments)<br/>or Consultant (/api/consultations/payments)<br/>Atomic ExecuteUpdateAsync: Status -> Refunding"]
    OwnerClaim -->|"affected == 0"| DoubleGuard["409 PAYMENT_ALREADY_REFUNDED"]
    OwnerClaim -->|"claimed == 1"| GW["IPaymentGateway.RefundAsync(...)"]
    GW -->|Fail / Exception| Revert["Revert Status -> Prior State<br/>409 REFUND_GATEWAY_FAILED"]
    GW -->|Success| Refunded["Status -> Refunded + AuditLog<br/>+ PaymentRefundedIntegrationEvent"]
```

- **24-Hour Patient Refund Cutoff**: Patient cancellations at least 24 hours prior to `ScheduledStartUtc` qualify for full refund (`RefundPending` for online payments; `RefundedAtDesk` for walk-in `Cash`/`Card`/`POS` bookings). Cancellations inside 24 hours retain `Paid` status and append `AuditActionType.NoRefundCancellation`. Staff, provider, and admin cancellations (`Consultant`, `Pharmacist`, `Doctor`, `Reception`, `TenantAdmin`, `SuperAdmin`) are always refund-eligible. Future slots are released atomically inside the database transaction.
- **Atomic `Refunding` Claim & Ownership Split**: Refund approvals are delegated from `SuperAdmin` to operational owners (`TenantAdmin` via `/api/tenant/payments` for hospital bookings; `Consultant`/`ClinicalStaff` via `/api/consultations/payments` for consultations). Before invoking `IPaymentGateway.RefundAsync(...)`, `RefundEndpoints` executes a conditional `ExecuteUpdateAsync` claiming `RefundPending | RequiresManualReview` into `PaymentStatus.Refunding`. Concurrent duplicate requests affect 0 rows and return `409 PAYMENT_ALREADY_REFUNDED` without invoking the gateway. Gateway failures revert `Refunding` back to the prior status and return `409 REFUND_GATEWAY_FAILED`.
- **Payment Confirmation Consistency (`RequiresManualReview`)**: In `BookingEndpoints.CreateOnlineBooking` and `ConsultationPaidHandler`, if slot confirmation fails after payment succeeds, `PaymentConfirmationFailedIntegrationEvent` transitions the ledger payment to `RequiresManualReview` and notifies the operational owner (`PAYMENT_REQUIRES_MANUAL_REVIEW`) so a manual refund can be approved.
- **Configurable Hospital Slot Hold & Cleanup (`ExpiredHospitalSlotCleanupService`)**: Patients hold a slot via `POST /api/hospital-bookings/schedules/slots/{slotId}/hold` (`Held` for `HospitalBookings:SlotHoldMinutes`, default `15` minutes) creating a `PendingPayment` booking. `ExpiredHospitalSlotCleanupService` runs every minute via `PeriodicTimer` to atomically release expired holds back to `Available` and cancel unpaid `PendingPayment` bookings.

---

## 5. Multi-Specialty Consultations Architecture (`Erp.Modules.Consultations`)

### 5.1 Key Capabilities & Concurrency Guarantees
- **Unified `ConsultationSpecialization` Model**: `ConsultantProfile` classifies practitioners directly using the single `ConsultationSpecialization` enum (`GeneralMedicine`, `Nutrition`, `Orthopedics`, `Cardiology`, `Pulmonology`, `Dermatology`, `Pediatrics`, `InternalMedicine`, `Neurology`, `Psychiatry`, `Gynecology`, `Ophthalmology`, `ENT`, `Urology`, `ClinicalPharmacy`, `HerbalAndComplementaryMedicine`, `HerbalMedicine`, `GeneralPractice`) and filters public listings by `specialization` and active subscription status.
- **Calendar Slot Concurrency (`AvailabilitySlot`)**:
  - Slot creation validates overlaps (`409 SLOT_OVERLAP`), verifies active consultant subscription (`403 SUBSCRIPTION_INACTIVE`), and supports bulk generation up to 200 slots per request.
  - Uses PostgreSQL `xmin` optimistic concurrency tokens and atomic `ExecuteUpdateAsync` (`Status == Available -> Held` for 30 min) on consultation creation.
- **Automatic Hold Cleanup (`ExpiredSlotCleanupService`)**: Background worker running every minute to release expired `Held` slots and mark matching awaiting-payment consultations `Expired`.
- **Private Attachment Storage (`LocalFileStorageService`)**: Stores attachments under GUID filenames inside `FileStorage:RootPath` (`App_Data/uploads`, outside `wwwroot`) and streams them strictly to authenticated session participants.
- **Unified Prescriptions**: Supports both `Herb` (optionally linked to `herbs_catalog`) and `Medication` items; issuing a prescription marks the consultation `Completed`, locks `ChatRoom.IsReadOnly = true`, broadcasts `PrescriptionIssued` over `/hubs/consultation`, and publishes `PrescriptionIssuedIntegrationEvent`.

### 5.2 Consultations End-to-End Sequence Flow

```mermaid
sequenceDiagram
    autonumber
    actor Patient as Patient (Flutter)
    participant API as .NET 9 Backend & SignalR
    participant DB as PostgreSQL (consultations / core)
    actor Consultant as Consultant

    Patient->>API: GET /api/consultations/consultants?specialization=...
    API-->>Patient: Approved, active-subscription & available consultants
    Patient->>API: GET /api/consultations/consultants/{id}/slots
    API-->>Patient: Available future UTC calendar slots
    Patient->>API: POST /api/consultations (availabilitySlotId, symptoms, consent)
    API->>DB: Tx: atomic ExecuteUpdateAsync slot -> Held (30m) + insert Consultation (PendingApproval)

    Consultant->>API: GET /api/core/patients/{id}/clinical-summary (AuditActionType.AccessClinicalSummary logged)
    Consultant->>API: POST /api/consultations/{id}/accept
    API->>DB: Status -> AcceptedAwaitingPayment (slot stays Held)
    Patient->>API: POST /api/core/payments/checkout
    API->>DB: Record Core Payment (ProviderUserId + TenantId) + publish ConsultationPaidIntegrationEvent -> slot Booked, Status Confirmed, ConsultationConfirmedIntegrationEvent

    Patient->>API: POST /api/consultations/{id}/attachments (Private App_Data/uploads)
    Patient->>API: SignalR (/hubs/consultation): SendMessage
    API-->>Consultant: SignalR: ReceiveMessage

    Consultant->>API: POST /api/consultations/{id}/start-video
    API->>API: IVideoProvider (Jitsi room & token)
    API->>DB: Status -> InVideoCall
    API-->>Patient: SignalR: VideoCallStarted & IncomingVideoCall

    Consultant->>API: POST /api/consultations/{id}/prescriptions (Herbs + Medications)
    API->>DB: Save Prescription + Status Completed + ChatRoom Read-Only + publish PrescriptionIssuedIntegrationEvent
    API-->>Patient: SignalR: PrescriptionIssued (Chat locked, Core ClinicalSummary updated)
```

---

## 6. Hospital Bookings Architecture (`Erp.Modules.HospitalBookings`)

### 6.1 Online Bookings vs. Manual Walk-In & Priority Protection
- **Online Paid Bookings (`POST /api/hospital-bookings/bookings/online`)**: `PatientOnly` books an `Available` slot or converts own active `Held` slot (`HeldByPatientId == patientId && HeldUntilUtc > now`) transactionally using `ExecuteUpdateAsync` and PostgreSQL `xmin` concurrency tokens. Records `BookingHistory` and publishes `HospitalBookingPaidIntegrationEvent` strictly after transaction commit (or compensation + `PaymentConfirmationFailedIntegrationEvent` on rollback).
- **Manual Walk-In Bookings (`POST /api/hospital-bookings/bookings/walk-in`)**: `HospitalFrontDesk` records immediate arrival with `Cash`, `Card`, or `POS` payment on an open slot or ad-hoc window.
- **Online Paid Slot Protection (`ONLINE_PAID_SLOT_PROTECTED`)**: Rejects any walk-in attempting to displace an active `Online` + `Paid` slot or overlapping window (`409 ONLINE_PAID_SLOT_PROTECTED`).

### 6.2 Reschedule, Swap, Reception Permission & Audit Trail
- **Configurable Center Permission**: `HospitalCenter.AllowReceptionRescheduleOrSwap` (`PATCH /api/tenant/settings` or `PUT /api/hospital-bookings/hospitals/{id}/settings`) governs whether `Reception` may call `.../reschedule` or `.../swap`; `403 RECEPTION_PERMISSION_DENIED` is returned when disabled.
- **Atomic Mutation & Unified Event Emission**: Both reschedule and swap run in a single DB transaction (`Confirmed` or `CheckedIn`), updating slots via `ExecuteUpdateAsync`, recording immutable `BookingHistory`, and publishing `BookingRescheduledIntegrationEvent` / `BookingsSwappedIntegrationEvent` after commit so `Core` delivers unified patient notifications.

### 6.3 Clinical Visits, Prescriptions, Print, Dashboards & Research Analytics
- `POST /api/hospital-bookings/bookings/{bookingId}/visit` (`HospitalDoctor`, with doctor assignment verification) creates `ClinicalVisit` + `VisitPrescription` (`RXH-...`), marks the booking `Completed`, appends `BookingHistory`, and publishes `HospitalVisitCompletedIntegrationEvent`.
- Post-visit item CRUD via `/api/hospital-bookings/visits/{visitId}/prescription/items`; print-ready payloads via `/api/hospital-bookings/visits/{visitId}/print`; patient history via `/patients/me/visits` and `/patients/{patientId}/visits`.
- Operational visit dashboards (`/reports/visits`) and de-identified research analytics (`/analytics/research`, zero PII).
- Future `Clinic` referral hooks (`ReferralSourceType`, `ReferralReferenceId`, `ReferralNotes`) remain embedded on `HospitalBooking`.

---

## 7. Unified Notifications Architecture (`Core` + SignalR + Push)

All platform notifications live in **`core.notifications`** (`Notification` entity in `CoreDbContext`), serving as the single source of truth across hospital bookings, consultations, refunds, and subscription alerts:

- **Schema & Query Optimization**: Indexed via filtered descending composite index `(RecipientUserId, IsRead, CreatedAtUtc DESC) WHERE "IsDeleted" = false` for fast unread counts and paginated inbox queries.
- **Dispatch Pipeline (`NotificationDispatcher`)**:
  1. Persists the `Notification` row in `core.notifications` first (guaranteed durable inbox state).
  2. Broadcasts `"ReceiveNotification"` over SignalR `NotificationHub` at `/hubs/notifications` to group `user:{recipientUserId}` inside an isolated `try/catch`.
  3. Invokes `IPushNotificationSender` (`NoOpPushNotificationSender` by default, ready for FCM/APNs swap) inside an isolated `try/catch` so transient push/WebSocket errors are logged cleanly and never roll back business workflows.
- **Supported Event Types (`NotificationEventHandlers`)**: `BOOKING_CONFIRMED`, `BOOKING_RESCHEDULED`, `BOOKINGS_SWAPPED`, `BOOKING_CANCELLED`, `CONSULTATION_CONFIRMED`, `CONSULTATION_CANCELLED`, `REFUND_PENDING`, `PAYMENT_REQUIRES_MANUAL_REVIEW`, `REFUND_APPROVED`, and `SUBSCRIPTION_UPDATED`.
- **Inbox REST API (`/api/core/notifications`)**: Authenticated inbox supporting `GET /` (`unreadOnly` filter + pagination), `GET /unread-count`, `PATCH /{id}/read`, `PATCH /read-all`, and `DELETE /{id}` (soft-delete with cross-user IDOR returning `404 NOTIFICATION_NOT_FOUND`).

---

## 8. Data Privacy & Multi-Tenancy Access Rules

```mermaid
graph LR
    subgraph GlobalData ["Global Core Data (core schema)"]
        MasterProfile["Patient Identity & Profile"]
        VitalHistory["PatientClinicalSummary<br/>(Allergies, Conditions, Active Meds & Herbal Rx)"]
        UnifiedInbox["Unified Notifications (core.notifications)<br/>& AuditLogs"]
        PlatformMetrics["Platform Dashboard & Read-Only Payment Ledger"]
    end
    subgraph HospitalData ["Hospital Bookings & Clinical Visits (hospital_bookings schema)"]
        HospOps["Bookings, Holds, Queues, History"]
        HospVisits["ClinicalVisits, VisitPrescriptions"]
        ResearchAgg["De-Identified Research Analytics (Zero PII)"]
    end
    subgraph ConsultData ["Consultations (consultations schema)"]
        ConsultSession["Slots, Chat Rooms & Private Attachments,<br/>Video Sessions, Unified Prescriptions"]
    end

    PatientApp["Patient App (Flutter)"] ==>|Own Summary & Notification Inbox| GlobalData
    PatientApp ==>|Holds, Online Bookings, Visits & Print| HospitalData
    PatientApp ==>|Book Slots, Chat, Attachments, Video, Rx| ConsultData

    HospPortal["Hospital Portal (TenantAdmin / Reception / Doctor / Nurse)"] -->|Tenant-Scoped Within Policy| HospOps
    HospPortal -->|TenantAdmin Own-Tenant Refund Approval & Inbox| UnifiedInbox
    HospPortal -->|Doctor Visits, Rx & Dashboards| HospVisits
    HospPortal -->|TenantAdmin / Doctor Only, Zero PII| ResearchAgg
    HospPortal -.->|Doctor Audit-Logged Read| VitalHistory

    ConsultPortal["Consultant Portal (Consultant / Pharmacist / Doctor)"] -->|Participant-Only Read & Write| ConsultData
    ConsultPortal -->|Own Consultation Refund Approval & Inbox| UnifiedInbox
    ConsultPortal -.->|ClinicalStaff Audit-Logged Read| VitalHistory
    ConsultPortal x--x|Access Denied Across Unrelated Tenants/Patients| HospOps

    SuperAdminPortal["SuperAdmin Portal"] -->|Governance, Subscriptions, Dashboard & Read-Only Ledger| PlatformMetrics
```
