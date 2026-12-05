# Healthcare ERP - System Architecture & Workflows

## 1. High-Level System & Modular Monolith Architecture

```mermaid
graph TB
    subgraph Clients ["Client Applications"]
        MobileApp["Flutter Mobile App<br/>(Unified Patient Application)"]
        WebApp["React Web Portal<br/>(Consultant & Hospital SaaS Portal)"]
    end

    subgraph Backend [".NET 9 Backend (Modular Monolith)"]
        APIGateway["API Layer & SignalR Hubs<br/>(Minimal APIs + JWT Auth + Real-Time)"]

        subgraph Shared ["Shared Kernel"]
            EventBus["In-Memory Event Bus (MediatR)"]
            Interceptors["Audit Trail & Multi-Tenant Filters"]
            Interfaces["Adapters Interfaces<br/>(IVideoProvider, IPaymentGateway, IFileStorageService)"]
        end

        subgraph ActiveModules ["Active Modules (MVP Phase 1 & 2)"]
            CoreMod["Core Module<br/>(IAM, Tenants/SaaS, Global Patient EHR)"]
            ConsultMod["Consultations Module<br/>(Multi-Specialty Consultants, Calendar Slots, Chat, Video, Prescriptions)"]
            HospMod["HospitalBookings Module<br/>(Online & Walk-In Booking, Queue, Swaps, Visits, Print, Research Analytics)"]
        end

        subgraph FutureModules ["Future Modules (Phase 2 & 3 - Plug & Play)"]
            InpatientMod["Inpatient & Nursing Module<br/>(Beds/ADT, Vitals, eMAR, Handover)"]
            InventoryMod["Pharmacy & Inventory Module<br/>(Stock, Waste, Drug Schedules)"]
            FinanceHRMod["HR & Billing Module<br/>(Shifts, Invoices, Insurance)"]
        end
    end

    subgraph ExternalAdapters ["External Providers (Pluggable)"]
        VideoSDK["Video Provider<br/>(Agora / Jitsi now -> WebRTC later)"]
        PaymentGW["Payment Provider<br/>(Mock Gateway now -> Paymob later)"]
        EDA["Regulatory System<br/>(EDA Integration - Future Adapter)"]
    end

    subgraph Database ["PostgreSQL Database (Single DB, Isolated Schemas)"]
        CoreSchema[("Schema: core<br/>Users, Tenants, Patients")]
        ConsultSchema[("Schema: consultations<br/>Consultants, Slots, Chats, Prescriptions")]
        HospSchema[("Schema: hospital_bookings<br/>Centers, Schedules, Bookings, Visits")]
        InpatientSchema[("Schema: inpatient<br/>Rooms, Vitals, eMAR")]
        InventorySchema[("Schema: inventory<br/>Drugs, Batches")]
    end

    MobileApp <==>|"REST API + SignalR"| APIGateway
    WebApp <==>|"REST API + SignalR"| APIGateway
    APIGateway --> CoreMod
    APIGateway --> ConsultMod
    APIGateway --> HospMod
    CoreMod <--> EventBus
    ConsultMod <--> EventBus
    HospMod <--> EventBus
    ConsultMod --> Interfaces
    Interfaces --> VideoSDK
    Interfaces --> PaymentGW
    CoreMod ==> CoreSchema
    ConsultMod ==> ConsultSchema
    HospMod ==> HospSchema
```

## 2. Consultations End-to-End Sequence Flow

```mermaid
sequenceDiagram
    autonumber
    actor Patient as Patient (Flutter)
    participant API as .NET Backend & SignalR
    participant DB as PostgreSQL
    actor Consultant as Consultant (React Web)

    Patient->>API: GET /api/consultations/consultants (Available & Licensed)
    API-->>Patient: Return approved consultants list
    Patient->>API: GET /api/consultations/consultants/{id}/slots
    API-->>Patient: Return available calendar slots
    Patient->>API: POST /api/consultations (Slot + Symptoms + Clinical Summary Consent)
    API->>DB: Hold slot atomically + Save request (PendingApproval)

    Consultant->>API: GET /api/core/patients/{id}/clinical-summary (Read Allergies & Chronic Meds)
    Consultant->>API: POST /api/consultations/{id}/accept (Accept Request)
    API->>DB: Update status to (AcceptedAwaitingPayment)
    Patient->>API: POST /api/core/payments/checkout (Payment Confirmation)
    API->>DB: Record Transaction + Book slot + Update status to (Confirmed) + Create ChatRoom

    Patient->>API: SignalR: SendMessage (Text / Image / File)
    API-->>Consultant: SignalR: ReceiveMessage

    Consultant->>API: POST /api/consultations/{id}/start-video (Consultant Only)
    API->>API: Generate RoomId & Token via IVideoProvider
    API->>DB: Update status to (InVideoCall)
    API-->>Consultant: Return Room Config & Open Web Video
    API-->>Patient: SignalR Event: IncomingVideoCall

    Consultant->>API: POST /api/consultations/{id}/prescriptions
    API->>DB: Save Unified Prescription + Update Patient EHR + Set status to (Completed / Read-Only)
    API-->>Patient: SignalR Notification (Prescription Issued & Chat set to Read-Only)
```

## 3. Consultation State Machine

```mermaid
stateDiagram-v2
    [*] --> PendingApproval : Patient books calendar slot (Slot Held)
    [*] --> Pending : Patient submits ad-hoc request
    PendingApproval --> Rejected : Consultant rejects (Slot Released)
    Pending --> Rejected : Consultant rejects
    PendingApproval --> Expired : Hold timeout (Slot Released)
    Pending --> Expired : Timeout without response
    PendingApproval --> AcceptedAwaitingPayment : Consultant accepts
    Pending --> AcceptedAwaitingPayment : Consultant accepts
    AcceptedAwaitingPayment --> Confirmed : Slot booking paid (Slot Booked, Chat opens)
    AcceptedAwaitingPayment --> ActiveChat : Ad-hoc booking paid (Chat opens)
    Confirmed --> InVideoCall : Consultant starts video
    ActiveChat --> InVideoCall : Consultant starts video
    InVideoCall --> ActiveChat : Video call ends
    Confirmed --> Completed : Consultant issues Prescription
    ActiveChat --> Completed : Consultant issues Prescription
    Rejected --> [*]
    Expired --> [*]
    Completed --> [*] : Chat Read-Only & Prescription saved to EHR
```

## 4. Data Privacy & Multi-Tenancy Access Rules

```mermaid
graph LR
    subgraph GlobalData ["Global Patient Data (Core Schema)"]
        MasterProfile["Unified Patient Profile"]
        VitalHistory["Clinical Summary (Allergies, Chronic Conditions, Active Meds, Active Herbal Rx)"]
    end
    subgraph HospitalA ["Hospital A Data (Tenant A)"]
        EncA["Local Encounters & Billing"]
    end
    subgraph FreelanceConsult ["Independent Consultant (Consultations)"]
        ConsultSession["Chat Logs, Video Logs & Prescriptions"]
    end
    PatientApp["Patient App (Flutter)"] ==>|Full Read Access| GlobalData
    PatientApp ==>|Reads History| HospitalA
    PatientApp ==>|Reads Consultations| FreelanceConsult
    HospAPortal["Hospital A Web Portal"] -->|Read & Write| HospitalA
    HospAPortal -.->|Read-Only| VitalHistory
    ConsultPortal["Consultant Web Portal"] -->|Read & Write| FreelanceConsult
    ConsultPortal -.->|Read-Only| VitalHistory
    ConsultPortal x--x|Access Denied| HospitalA
```
