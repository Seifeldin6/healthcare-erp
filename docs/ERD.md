# Healthcare ERP - Database Schema (ERD)

```mermaid
erDiagram
    CORE_TENANTS ||--o{ CORE_USERS : "employs_optional"
    CORE_USERS ||--o{ CORE_REFRESH_TOKENS : "owns_tokens"
    CORE_USERS ||--o| CORE_PATIENTS : "has_patient_profile"
    CORE_PATIENTS ||--|| CORE_PATIENT_CLINICAL_SUMMARIES : "has_vital_summary"
    CORE_PATIENTS ||--o{ CORE_PAYMENTS : "makes_payment"
    CORE_USERS ||--o| CONSULTATIONS_CONSULTANT_PROFILES : "has_consultant_profile"
    CORE_TENANTS ||--o{ CONSULTATIONS_CONSULTANT_PROFILES : "affiliates_optional"

    CONSULTATIONS_CONSULTANT_PROFILES ||--o{ CONSULTATIONS_AVAILABILITY_SLOTS : "publishes_slots"
    CONSULTATIONS_AVAILABILITY_SLOTS ||--o| CONSULTATIONS_CONSULTATIONS : "reserves_slot"
    CORE_PATIENTS ||--o{ CONSULTATIONS_CONSULTATIONS : "requests"
    CONSULTATIONS_CONSULTANT_PROFILES ||--o{ CONSULTATIONS_CONSULTATIONS : "handles"
    CONSULTATIONS_CONSULTATIONS ||--o| CONSULTATIONS_CHAT_ROOMS : "opens_room"
    CONSULTATIONS_CHAT_ROOMS ||--o{ CONSULTATIONS_CHAT_MESSAGES : "contains"
    CORE_USERS ||--o{ CONSULTATIONS_CHAT_MESSAGES : "sends"
    CONSULTATIONS_CONSULTATIONS ||--o{ CONSULTATIONS_VIDEO_SESSIONS : "triggers_call"
    CONSULTATIONS_CONSULTATIONS ||--o| CONSULTATIONS_PRESCRIPTIONS : "produces_rx"
    CONSULTATIONS_PRESCRIPTIONS ||--|{ CONSULTATIONS_PRESCRIPTION_ITEMS : "contains_items"
    CONSULTATIONS_HERBS_CATALOG ||--o{ CONSULTATIONS_PRESCRIPTION_ITEMS : "referenced_when_herb"

    CONSULTATIONS_CONSULTATIONS ||..o| CORE_PAYMENTS : "polymorphic_payment_ref"
    CORE_USERS ||..o{ CORE_AUDIT_LOGS : "logged_in_audit"
    CORE_USERS ||--o{ CORE_NOTIFICATIONS : "receives"

    CORE_TENANTS {
        uuid Id PK
        varchar Name
        varchar TenantType "Hospital | Clinic | Pharmacy"
        varchar SubscriptionPlan "Basic | Pro | Enterprise"
        varchar SubscriptionStatus "Pending | Active | Suspended | Expired"
        jsonb EnabledModulesJson
        boolean IsActive
        boolean IsDeleted
        timestamptz SubscriptionExpiresAtUtc
        timestamptz CreatedAtUtc
    }

    CORE_USERS {
        uuid Id PK
        uuid TenantId FK "Nullable for Global Patients, SuperAdmins, and Freelance Consultants"
        varchar Email UK
        varchar PhoneNumber UK
        varchar PasswordHash
        varchar FullName
        varchar Role "SuperAdmin | TenantAdmin | Doctor | Pharmacist | Consultant | Nurse | Reception | Patient"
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
        uuid ProviderUserId FK "Nullable Consultant or Doctor UserId"
        uuid ReferenceEntityId "Loose Ref to ConsultationId or BookingId"
        varchar ReferenceModule "Consultations | HospitalBookings | Inpatient | Outpatient"
        decimal Amount
        varchar Currency "EGP | USD"
        varchar GatewayProvider "MockGateway | Paymob | Stripe"
        varchar GatewayTransactionId
        varchar Status "Pending | Paid | Completed | Failed | RefundPending | Refunding | Refunded | RequiresManualReview"
        varchar RefundReferenceId
        varchar RefundReason
        timestamptz RefundedAtUtc
        uuid RefundApprovedByUserId
        varchar ManualReviewReason
        uint xmin "PostgreSQL optimistic concurrency token"
        timestamptz CreatedAtUtc
        timestamptz PaidAtUtc
    }

    CORE_NOTIFICATIONS {
        uuid Id PK
        uuid RecipientUserId FK "References CORE_USERS"
        varchar Type "UPPER_SNAKE_CASE notification type"
        varchar Title
        varchar Message
        jsonb MetadataJson
        boolean IsRead
        timestamptz ReadAtUtc
        timestamptz CreatedAtUtc
        boolean IsDeleted
        timestamptz DeletedAt
    }

    CORE_AUDIT_LOGS {
        uuid Id PK
        uuid UserId "ActorUserId - Loose Reference to User or System"
        uuid TenantId "Nullable"
        varchar ModuleName
        varchar EntityName
        varchar EntityId "TargetEntityId"
        varchar ActionType "Create | Update | SoftDelete | AccessClinicalSummary | CreateSuperAdmin | UpdateSuperAdminStatus | CreateTenant | UpdateTenantSubscription | CreateUser | UpdateUserStatus | CreateConsultant | UpdateConsultantSubscription | UpdateHospitalSettings | CancelConsultation | CancelHospitalBooking | ApproveRefund | PaymentRequiresManualReview | NoRefundCancellation"
        varchar Reason "Nullable audit reason"
        jsonb OldValuesJson
        jsonb NewValuesJson
        timestamptz OccurredAtUtc
    }

    CONSULTATIONS_CONSULTANT_PROFILES {
        uuid Id PK
        uuid UserId FK "Unique Reference to CORE_USERS"
        uuid TenantId FK "Nullable for Independent Freelance Consultant"
        varchar SyndicateLicenseNumber UK
        varchar LicenseDocumentUrl
        varchar VerificationStatus "PendingReview | Approved | Rejected | Suspended"
        varchar Specialization "GeneralMedicine | Nutrition | Orthopedics | Cardiology | Pulmonology | Dermatology | Pediatrics | InternalMedicine | Neurology | Psychiatry | Gynecology | Ophthalmology | ENT | Urology | ClinicalPharmacy | HerbalAndComplementaryMedicine | HerbalMedicine | GeneralPractice"
        varchar SubscriptionStatus "Pending | Active | Suspended | Expired"
        timestamptz SubscriptionExpiresAtUtc
        varchar Bio
        decimal ConsultationFee
        boolean IsAvailableForRequests
        boolean IsDeleted
        timestamptz VerifiedAtUtc
    }

    CONSULTATIONS_AVAILABILITY_SLOTS {
        uuid Id PK
        uuid ConsultantProfileId FK "References CONSULTATIONS_CONSULTANT_PROFILES"
        timestamptz StartAtUtc
        timestamptz EndAtUtc
        varchar Status "Available | Held | Booked | Blocked"
        uuid ConsultationId "Indexed reference without circular FK"
        timestamptz HeldUntilUtc
        uint xmin "PostgreSQL optimistic concurrency token"
        boolean IsDeleted
    }

    CONSULTATIONS_HERBS_CATALOG {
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

    CONSULTATIONS_CONSULTATIONS {
        uuid Id PK
        uuid PatientId FK "References CORE_PATIENTS"
        uuid ConsultantProfileId FK "References CONSULTATIONS_CONSULTANT_PROFILES"
        uuid AvailabilitySlotId FK "Nullable FK to CONSULTATIONS_AVAILABILITY_SLOTS"
        uuid TenantId FK "Nullable if Freelance Consultant"
        decimal AgreedFeeAmount "Snapshot of fee at request time"
        text ChiefComplaintAndSymptoms
        boolean ClinicalSummaryConsentGranted
        varchar Status "Pending | PendingApproval | Rejected | Expired | AcceptedAwaitingPayment | Confirmed | ActiveChat | InVideoCall | Completed | Cancelled"
        text RejectionReason
        varchar CancellationReason
        timestamptz CancelledAtUtc
        uuid CancelledByUserId
        timestamptz ScheduledStartUtc
        timestamptz ScheduledEndUtc
        boolean IsDeleted
        timestamptz RequestedAtUtc
        timestamptz ExpiresAtUtc
        timestamptz AcceptedAtUtc
        timestamptz CompletedAtUtc
    }

    CONSULTATIONS_CHAT_ROOMS {
        uuid Id PK
        uuid ConsultationId FK "Unique Reference to CONSULTATIONS_CONSULTATIONS"
        boolean IsReadOnly "True immediately after Consultation is Completed"
        timestamptz OpenedAtUtc
        timestamptz ClosedAtUtc
    }

    CONSULTATIONS_CHAT_MESSAGES {
        uuid Id PK
        uuid ChatRoomId FK
        uuid SenderUserId FK
        varchar SenderRole "Patient | Pharmacist | Consultant | Doctor | System"
        varchar MessageType "Text | Image | File | SystemNotice"
        text MessageContent
        varchar AttachmentUrl
        boolean IsRead
        timestamptz SentAtUtc
    }

    CONSULTATIONS_VIDEO_SESSIONS {
        uuid Id PK
        uuid ConsultationId FK
        uuid TriggeredByConsultantUserId FK "Enforces Consultant-Only Trigger Rule"
        varchar ProviderType "Jitsi | Agora | CustomWebRtc"
        varchar ExternalRoomName
        varchar SessionStatus "Ringing | Active | Ended | Missed"
        timestamptz StartedAtUtc
        timestamptz EndedAtUtc
        int DurationSeconds
    }

    CONSULTATIONS_PRESCRIPTIONS {
        uuid Id PK
        uuid ConsultationId FK "Unique Reference to CONSULTATIONS_CONSULTATIONS"
        uuid PatientId FK
        uuid ConsultantProfileId FK
        varchar PrescriptionNumber UK
        text ClinicalDiagnosisSummary
        text InteractionWarnings
        text DietaryAndLifestyleInstructions
        integer DurationDays
        varchar PdfDocumentUrl
        boolean IsDeleted
        timestamptz IssuedAtUtc
    }

    CONSULTATIONS_PRESCRIPTION_ITEMS {
        uuid Id PK
        uuid PrescriptionId FK "References CONSULTATIONS_PRESCRIPTIONS"
        varchar ItemType "Herb | Medication"
        uuid HerbId FK "Nullable FK to CONSULTATIONS_HERBS_CATALOG when Herb"
        varchar Name
        varchar Dosage
        varchar Frequency
        varchar Duration
        text Instructions
        boolean IsDeleted
    }

    CORE_TENANTS ||--o{ HOSPITAL_BOOKINGS_CENTERS : "owns_optional"
    HOSPITAL_BOOKINGS_CENTERS ||--o{ HOSPITAL_BOOKINGS_DEPARTMENTS : "contains_departments"
    HOSPITAL_BOOKINGS_CENTERS ||--o{ HOSPITAL_BOOKINGS_SCHEDULE_SLOTS : "offers_slots"
    HOSPITAL_BOOKINGS_DEPARTMENTS ||--o{ HOSPITAL_BOOKINGS_SCHEDULE_SLOTS : "schedules"
    CORE_USERS ||--o{ HOSPITAL_BOOKINGS_SCHEDULE_SLOTS : "doctor_schedule"
    HOSPITAL_BOOKINGS_CENTERS ||--o{ HOSPITAL_BOOKINGS_BOOKINGS : "receives_bookings"
    HOSPITAL_BOOKINGS_DEPARTMENTS ||--o{ HOSPITAL_BOOKINGS_BOOKINGS : "departmental_booking"
    HOSPITAL_BOOKINGS_SCHEDULE_SLOTS ||--o| HOSPITAL_BOOKINGS_BOOKINGS : "reserves_slot"
    CORE_PATIENTS ||--o{ HOSPITAL_BOOKINGS_BOOKINGS : "books_appointment"
    HOSPITAL_BOOKINGS_BOOKINGS ||--o{ HOSPITAL_BOOKINGS_BOOKING_HISTORIES : "tracks_changes"
    HOSPITAL_BOOKINGS_BOOKINGS ||--o| HOSPITAL_BOOKINGS_CLINICAL_VISITS : "produces_visit"
    HOSPITAL_BOOKINGS_CLINICAL_VISITS ||--o| HOSPITAL_BOOKINGS_VISIT_PRESCRIPTIONS : "issues_rx"
    HOSPITAL_BOOKINGS_VISIT_PRESCRIPTIONS ||--|{ HOSPITAL_BOOKINGS_VISIT_PRESCRIPTION_ITEMS : "contains_items"
    HOSPITAL_BOOKINGS_BOOKINGS ||..o| CORE_PAYMENTS : "polymorphic_payment_ref"

    HOSPITAL_BOOKINGS_CENTERS {
        uuid Id PK
        uuid TenantId FK "Nullable"
        varchar Name
        varchar CenterType "Hospital | MedicalCenter | Clinic"
        varchar Address
        varchar Phone
        boolean AllowReceptionRescheduleOrSwap
        boolean IsActive
        boolean IsDeleted
        timestamptz CreatedAtUtc
    }

    HOSPITAL_BOOKINGS_DEPARTMENTS {
        uuid Id PK
        uuid HospitalCenterId FK
        varchar Name
        varchar Specialty
        varchar RoomNumber
        boolean IsActive
        boolean IsDeleted
    }

    HOSPITAL_BOOKINGS_SCHEDULE_SLOTS {
        uuid Id PK
        uuid HospitalCenterId FK
        uuid DepartmentId FK
        uuid DoctorUserId FK "References CORE_USERS"
        varchar DoctorName
        varchar Specialty
        timestamptz StartAtUtc
        timestamptz EndAtUtc
        decimal ConsultationFee
        varchar Status "Available | Held | Booked | Blocked"
        timestamptz HeldUntilUtc
        uuid HeldByPatientId
        uint xmin "PostgreSQL optimistic concurrency token"
        boolean IsDeleted
    }

    HOSPITAL_BOOKINGS_BOOKINGS {
        uuid Id PK
        varchar BookingNumber UK
        uuid HospitalCenterId FK
        uuid DepartmentId FK
        uuid ScheduleSlotId FK "Nullable FK to SCHEDULE_SLOTS"
        uuid PatientId FK "References CORE_PATIENTS"
        uuid DoctorUserId FK "References CORE_USERS"
        varchar DoctorName
        varchar Specialty
        varchar BookingType "Online | WalkIn"
        varchar Priority "Normal | Urgent | Emergency"
        varchar Status "PendingPayment | Confirmed | CheckedIn | InProgress | Completed | Cancelled | NoShow"
        varchar PaymentMethod "OnlineGateway | Cash | Card | POS"
        varchar PaymentStatus "Paid | Pending | RefundPending | Refunded | RefundedAtDesk"
        decimal PaidAmount
        varchar Currency
        timestamptz PaidAtUtc
        varchar CancellationReason
        timestamptz CancelledAtUtc
        uuid CancelledByUserId
        timestamptz ScheduledStartUtc
        timestamptz ScheduledEndUtc
        timestamptz BookedAtUtc
        timestamptz ArrivedAtUtc
        integer QueueNumber
        varchar ReferralSourceType "Nullable for future clinic referrals"
        uuid ReferralReferenceId "Nullable"
        text ReferralNotes
        uint xmin "PostgreSQL optimistic concurrency token"
        boolean IsDeleted
    }

    HOSPITAL_BOOKINGS_BOOKING_HISTORIES {
        uuid Id PK
        uuid BookingId FK
        varchar ActionType "Created | Rescheduled | Swapped | CheckedIn | Started | Completed | Cancelled | NoShow"
        uuid PerformedByUserId
        varchar PerformedByRole
        uuid PreviousSlotId
        uuid NewSlotId
        timestamptz PreviousStartUtc
        timestamptz NewStartUtc
        uuid SwappedWithBookingId
        text Notes
        timestamptz OccurredAtUtc
    }

    HOSPITAL_BOOKINGS_CLINICAL_VISITS {
        uuid Id PK
        uuid BookingId FK "Unique Reference to HOSPITAL_BOOKINGS_BOOKINGS"
        uuid HospitalCenterId FK
        uuid DepartmentId FK
        uuid PatientId FK
        uuid DoctorUserId FK
        varchar DoctorName
        varchar Specialty
        text ChiefComplaint
        text Diagnosis
        text ClinicalNotes
        jsonb VitalsJson
        timestamptz VisitedAtUtc
        timestamptz CompletedAtUtc
        boolean IsCompleted
        boolean IsDeleted
    }

    HOSPITAL_BOOKINGS_VISIT_PRESCRIPTIONS {
        uuid Id PK
        uuid ClinicalVisitId FK "Unique Reference to CLINICAL_VISITS"
        uuid PatientId FK
        uuid DoctorUserId FK
        varchar PrescriptionNumber UK
        text DiagnosisSummary
        text GeneralInstructions
        timestamptz FollowUpDateUtc
        timestamptz IssuedAtUtc
        boolean IsDeleted
    }

    HOSPITAL_BOOKINGS_VISIT_PRESCRIPTION_ITEMS {
        uuid Id PK
        uuid VisitPrescriptionId FK
        varchar MedicationName
        varchar Dosage
        varchar Frequency
        varchar Duration
        text Instructions
        boolean IsDeleted
    }
```
