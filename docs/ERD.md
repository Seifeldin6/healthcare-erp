# Healthcare ERP - Database Schema (ERD)

```mermaid
erDiagram
    CORE_TENANTS ||--o{ CORE_USERS : "employs_optional"
    CORE_USERS ||--o{ CORE_REFRESH_TOKENS : "owns_tokens"
    CORE_USERS ||--o| CORE_PATIENTS : "has_patient_profile"
    CORE_PATIENTS ||--|| CORE_PATIENT_CLINICAL_SUMMARIES : "has_vital_summary"
    CORE_PATIENTS ||--o{ CORE_PAYMENTS : "makes_payment"
    CORE_USERS ||--o| TELEPHARMACY_PHARMACIST_PROFILES : "has_consultant_profile"
    CORE_TENANTS ||--o{ TELEPHARMACY_PHARMACIST_PROFILES : "affiliates_optional"

    TELEPHARMACY_PHARMACIST_PROFILES ||--o{ TELEPHARMACY_AVAILABILITY_SLOTS : "publishes_slots"
    TELEPHARMACY_AVAILABILITY_SLOTS ||--o| TELEPHARMACY_CONSULTATIONS : "reserves_slot"
    CORE_PATIENTS ||--o{ TELEPHARMACY_CONSULTATIONS : "requests"
    TELEPHARMACY_PHARMACIST_PROFILES ||--o{ TELEPHARMACY_CONSULTATIONS : "handles"
    TELEPHARMACY_CONSULTATIONS ||--o| TELEPHARMACY_CHAT_ROOMS : "opens_room"
    TELEPHARMACY_CHAT_ROOMS ||--o{ TELEPHARMACY_CHAT_MESSAGES : "contains"
    CORE_USERS ||--o{ TELEPHARMACY_CHAT_MESSAGES : "sends"
    TELEPHARMACY_CONSULTATIONS ||--o{ TELEPHARMACY_VIDEO_SESSIONS : "triggers_call"
    TELEPHARMACY_CONSULTATIONS ||--o| TELEPHARMACY_PRESCRIPTIONS : "produces_rx"
    TELEPHARMACY_PRESCRIPTIONS ||--|{ TELEPHARMACY_PRESCRIPTION_ITEMS : "contains_items"
    TELEPHARMACY_HERBS_CATALOG ||--o{ TELEPHARMACY_PRESCRIPTION_ITEMS : "referenced_when_herb"

    TELEPHARMACY_CONSULTATIONS ||..o| CORE_PAYMENTS : "polymorphic_payment_ref"
    CORE_USERS ||..o{ CORE_AUDIT_LOGS : "logged_in_audit"

    CORE_TENANTS {
        uuid Id PK
        varchar Name
        varchar TenantType "Hospital | Clinic | Pharmacy"
        varchar SubscriptionPlan "Basic | Pro | Enterprise"
        jsonb EnabledModulesJson
        boolean IsActive
        boolean IsDeleted
        timestamptz SubscriptionEndsAtUtc
        timestamptz CreatedAtUtc
    }

    CORE_USERS {
        uuid Id PK
        uuid TenantId FK "Nullable for Global Patients and Freelance Consultants"
        varchar Email UK
        varchar PhoneNumber UK
        varchar PasswordHash
        varchar FullName
        varchar Role "SuperAdmin | TenantAdmin | Doctor | Pharmacist | Nurse | Patient"
        boolean IsActive
        boolean IsDeleted
        timestamptz CreatedAtUtc
    }

    CORE_REFRESH_TOKENS {
        uuid Id PK
        uuid UserId FK "References CORE_USERS"
        varchar TokenHash UK "SHA-256 hex digest"
        timestamptz ExpiresAtUtc
        timestamptz RevokedAtUtc
        timestamptz CreatedAtUtc
        boolean IsDeleted
    }

    CORE_PATIENTS {
        uuid Id PK
        uuid UserId FK "Unique Reference to CORE_USERS"
        varchar NationalId UK
        date DateOfBirth
        varchar Gender "Male | Female"
        varchar BloodType "APositive | ANegative | BPositive | BNegative | ABPositive | ABNegative | OPositive | ONegative | Unknown"
        decimal WeightKg
        decimal HeightCm
        varchar EmergencyContactName
        varchar EmergencyContactPhone
        boolean IsDeleted
        timestamptz CreatedAtUtc
    }

    CORE_PATIENT_CLINICAL_SUMMARIES {
        uuid Id PK
        uuid PatientId FK "Unique Reference to CORE_PATIENTS"
        jsonb AllergiesJson "Array of drug, food, and herb allergies"
        jsonb ChronicConditionsJson "Array of chronic diseases"
        jsonb ActiveMedicationsJson "Array of current ongoing medications"
        jsonb ActiveHerbalPrescriptionsJson "Array of active herbal treatments"
        jsonb MajorSurgeriesJson "Array of past major surgeries"
        timestamptz LastUpdatedAtUtc
    }

    CORE_PAYMENTS {
        uuid Id PK
        uuid PatientId FK "References CORE_PATIENTS"
        uuid TenantId FK "Nullable if Freelance Consultant"
        uuid ReferenceEntityId "Loose Ref to ConsultationId or Future InvoiceId"
        varchar ReferenceModule "TelePharmacy | Inpatient | Outpatient"
        decimal Amount
        varchar Currency "EGP | USD"
        varchar GatewayProvider "MockGateway | Paymob | Stripe"
        varchar GatewayTransactionId
        varchar Status "Pending | Paid | Failed | Refunded"
        timestamptz CreatedAtUtc
        timestamptz PaidAtUtc
    }

    CORE_AUDIT_LOGS {
        uuid Id PK
        uuid UserId "Loose Reference to User or System"
        uuid TenantId "Nullable"
        varchar ModuleName
        varchar EntityName
        varchar EntityId
        varchar ActionType "Create | Update | SoftDelete | AccessClinicalSummary"
        jsonb OldValuesJson
        jsonb NewValuesJson
        timestamptz OccurredAtUtc
    }

    TELEPHARMACY_PHARMACIST_PROFILES {
        uuid Id PK
        uuid UserId FK "Unique Reference to CORE_USERS"
        uuid TenantId FK "Nullable for Independent Freelance Consultant"
        varchar ConsultantType "Pharmacist | Doctor | Specialist"
        varchar SyndicateLicenseNumber UK
        varchar LicenseDocumentUrl
        varchar VerificationStatus "PendingReview | Approved | Rejected | Suspended"
        varchar Specialization "ClinicalPharmacy | HerbalAndComplementaryMedicine | HerbalMedicine | Orthopedics | InternalMedicine | Dermatology | Nutrition | GeneralPractice"
        varchar Bio
        decimal ConsultationFee
        boolean IsAvailableForRequests
        boolean IsDeleted
        timestamptz VerifiedAtUtc
    }

    TELEPHARMACY_AVAILABILITY_SLOTS {
        uuid Id PK
        uuid ConsultantProfileId FK "References TELEPHARMACY_PHARMACIST_PROFILES"
        timestamptz StartAtUtc
        timestamptz EndAtUtc
        varchar Status "Available | Held | Booked | Blocked"
        uuid ConsultationId "Indexed reference without circular FK"
        timestamptz HeldUntilUtc
        uint xmin "PostgreSQL optimistic concurrency token"
        boolean IsDeleted
    }

    TELEPHARMACY_HERBS_CATALOG {
        uuid Id PK
        varchar ScientificName UK
        varchar ArabicCommonName
        varchar EnglishCommonName
        varchar ActiveIngredients
        jsonb ContraindicationsJson "Drug and disease interactions warnings"
        varchar StandardPreparationForms "Infusion | Decoction | Tincture | Capsule | Topical"
        boolean IsApprovedForPrescription
        boolean IsDeleted
    }

    TELEPHARMACY_CONSULTATIONS {
        uuid Id PK
        uuid PatientId FK "References CORE_PATIENTS"
        uuid PharmacistProfileId FK "References TELEPHARMACY_PHARMACIST_PROFILES"
        uuid AvailabilitySlotId FK "Nullable FK to TELEPHARMACY_AVAILABILITY_SLOTS"
        uuid TenantId FK "Nullable if Freelance Consultant"
        decimal AgreedFeeAmount "Snapshot of fee at request time"
        text ChiefComplaintAndSymptoms
        boolean ClinicalSummaryConsentGranted
        varchar Status "Pending | PendingApproval | Rejected | Expired | AcceptedAwaitingPayment | Confirmed | ActiveChat | InVideoCall | Completed"
        text RejectionReason
        timestamptz ScheduledStartUtc
        timestamptz ScheduledEndUtc
        boolean IsDeleted
        timestamptz RequestedAtUtc
        timestamptz ExpiresAtUtc
        timestamptz AcceptedAtUtc
        timestamptz CompletedAtUtc
    }

    TELEPHARMACY_CHAT_ROOMS {
        uuid Id PK
        uuid ConsultationId FK "Unique Reference to TELEPHARMACY_CONSULTATIONS"
        boolean IsReadOnly "True immediately after Consultation is Completed"
        timestamptz OpenedAtUtc
        timestamptz ClosedAtUtc
    }

    TELEPHARMACY_CHAT_MESSAGES {
        uuid Id PK
        uuid ChatRoomId FK
        uuid SenderUserId FK
        varchar SenderRole "Patient | Pharmacist | Doctor | System"
        varchar MessageType "Text | Image | File | ImageAttachment | LabReportPdf | SystemNotice"
        text MessageContent
        varchar AttachmentUrl
        boolean IsRead
        timestamptz SentAtUtc
    }

    TELEPHARMACY_VIDEO_SESSIONS {
        uuid Id PK
        uuid ConsultationId FK
        uuid TriggeredByPharmacistUserId FK "Enforces Consultant-Only Trigger Rule"
        varchar ProviderType "Jitsi | Agora | CustomWebRtc"
        varchar ExternalRoomName
        varchar SessionStatus "Ringing | Active | Ended | Missed"
        timestamptz StartedAtUtc
        timestamptz EndedAtUtc
        int DurationSeconds
    }

    TELEPHARMACY_PRESCRIPTIONS {
        uuid Id PK
        uuid ConsultationId FK "Unique Reference to TELEPHARMACY_CONSULTATIONS"
        uuid PatientId FK
        uuid PharmacistProfileId FK
        varchar PrescriptionNumber UK
        text ClinicalDiagnosisSummary
        text InteractionWarnings
        text DietaryAndLifestyleInstructions
        integer DurationDays
        varchar PdfDocumentUrl
        boolean IsDeleted
        timestamptz IssuedAtUtc
    }

    TELEPHARMACY_PRESCRIPTION_ITEMS {
        uuid Id PK
        uuid PrescriptionId FK "References TELEPHARMACY_PRESCRIPTIONS"
        varchar ItemType "Herb | Medication"
        uuid HerbId FK "Nullable FK to TELEPHARMACY_HERBS_CATALOG when Herb"
        varchar Name
        varchar Dosage
        varchar Frequency
        varchar Duration
        text Instructions
        boolean IsDeleted
    }
```
