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
    CORE_TENANTS ||--|| CORE_TENANT_SUBSCRIPTIONS : "subscribes"
    CORE_TENANT_PLANS ||--o{ CORE_TENANT_SUBSCRIPTIONS : "plan"
    CORE_TENANT_SUBSCRIPTIONS ||--o{ CORE_TENANT_SUBSCRIPTION_MODULES : "modules"
    CORE_TENANTS ||--o{ CORE_SUBSCRIPTION_PAYMENTS : "pays"
    CORE_SUBSCRIPTION_PAYMENTS ||--|{ CORE_SUBSCRIPTION_PAYMENT_LINES : "lines"
    CORE_TENANTS ||--o{ CORE_TENANT_CONTACTS : "contacts"
    CORE_TENANTS ||--o{ CORE_TENANT_USAGE_DAILY : "usage"
    CORE_USERS ||--o{ CORE_SUBSCRIBER_NOTES : "authors"
    CORE_USERS ||--o{ CORE_CONSULTANT_COMMISSION_RATES : "rate_history"
    CORE_USERS ||--o{ CORE_CONSULTANT_LEDGER_ENTRIES : "ledger"
    CORE_PAYMENTS ||--o{ CORE_CONSULTANT_LEDGER_ENTRIES : "mirrors"
    CORE_CONSULTANT_PAYOUTS ||--o{ CORE_CONSULTANT_LEDGER_ENTRIES : "settles"
    CORE_USERS ||--o| CORE_CONSULTANT_PAYOUT_ACCOUNTS : "payout_account"
    CORE_USERS ||--o{ CORE_CONSULTANT_PAYOUT_HOLDS : "payout_holds"
    CORE_USERS ||--o{ CORE_CONSULTANT_PAYOUTS : "paid"
    CORE_USERS ||--o{ CORE_CONSULTANT_STATEMENTS : "statements"
    CORE_CONSULTANT_PAYOUTS ||--o| CORE_CONSULTANT_STATEMENTS : "statement"

    CONSULTATIONS_CONSULTANT_PROFILES ||--o{ CONSULTATIONS_AVAILABILITY_SLOTS : "publishes_slots"
    CONSULTATIONS_AVAILABILITY_SLOTS ||--o| CONSULTATIONS_CONSULTATIONS : "reserves_slot"
    CORE_PATIENTS ||--o{ CONSULTATIONS_CONSULTATIONS : "requests"
    CONSULTATIONS_CONSULTANT_PROFILES ||--o{ CONSULTATIONS_CONSULTATIONS : "handles"
    CONSULTATIONS_CONSULTATIONS ||--o| CONSULTATIONS_CHAT_ROOMS : "opens_room"
    CONSULTATIONS_CHAT_ROOMS ||--o{ CONSULTATIONS_CHAT_MESSAGES : "contains"
    CORE_USERS ||--o{ CONSULTATIONS_CHAT_MESSAGES : "sends"
    CORE_STORED_FILES ||..o| CONSULTATIONS_CHAT_MESSAGES : "attached_once_loose_ref"
    CORE_PATIENTS ||--o{ CORE_PATIENT_DOCUMENTS : "owns_documents"
    CORE_PATIENT_DOCUMENTS ||--|| CORE_STORED_FILES : "file"
    CORE_LEGAL_DOCUMENTS ||--o{ CORE_LEGAL_DOCUMENT_VERSIONS : "versions"
    CORE_LEGAL_DOCUMENT_VERSIONS ||--o{ CORE_LEGAL_ACCEPTANCES : "accepted_as"
    CORE_USERS ||--o{ CORE_LEGAL_ACCEPTANCES : "accepts"
    CORE_PATIENTS ||--o{ CORE_PATIENT_CONSENTS : "grants"
    CORE_LEGAL_DOCUMENT_VERSIONS ||--o{ CORE_PATIENT_CONSENTS : "consent_text"
    CORE_STORED_FILES ||..o| CORE_PATIENT_CONSENTS : "signed_form_scan_loose_ref"
    CONSULTATIONS_CONSULTATIONS ||--o{ CONSULTATIONS_VIDEO_SESSIONS : "triggers_call"
    CONSULTATIONS_CONSULTATIONS ||--o| CONSULTATIONS_PRESCRIPTIONS : "produces_rx"
    CONSULTATIONS_PRESCRIPTIONS ||--|{ CONSULTATIONS_PRESCRIPTION_ITEMS : "contains_items"
    CONSULTATIONS_HERBS_CATALOG ||--o{ CONSULTATIONS_PRESCRIPTION_ITEMS : "referenced_when_herb"

    CONSULTATIONS_CONSULTATIONS ||..o| CORE_PAYMENTS : "polymorphic_payment_ref"
    CORE_USERS ||..o{ CORE_AUDIT_LOGS : "logged_in_audit"
    CORE_USERS ||--o{ CORE_NOTIFICATIONS : "receives"
    CORE_PAYMENTS ||--o{ CORE_REFUND_APPROVAL_CODES : "approved_with_code"
    CORE_USERS ||--o{ CORE_REFUND_APPROVAL_CODES : "issues_code"

    CORE_TENANTS {
        uuid Id PK
        varchar Name
        varchar TenantType "Hospital | Clinic | Pharmacy"
        boolean IsActive "false: all sessions of the tenant's users end; set by SuperAdmin"
        varchar RefundApprovalMode "AdminOnly (default) | ReceptionAllowed | ReceptionWithApprovalCode"
        boolean IsDeleted
        timestamptz CreatedAtUtc
    }

    CORE_MODULE_PRICES {
        uuid Id PK
        varchar ModuleName "ModuleCatalog name; Core is never priced"
        varchar BillingPeriod "Monthly | Yearly"
        numeric Amount "Payments:Currency; yearly lower than 12 x monthly"
        timestamptz EffectiveFromUtc
        timestamptz EffectiveToUtc "Null for the current price; rows are closed, never edited"
        uuid SetByUserId "SuperAdmin"
        index UX_module_prices_current "UNIQUE (ModuleName, BillingPeriod) WHERE EffectiveToUtc IS NULL"
    }

    CORE_TENANT_PLANS {
        uuid Id PK "Seeded Basic, Pro, Enterprise have fixed ids"
        varchar Code UK "Seeded Basic | Pro | Enterprise from the old SubscriptionPlan"
        varchar Name
        bigint StorageQuotaBytes "Tenant partition quota; null uses Media:PartitionQuotaBytes"
        int UploadsPerMinutePerTenant "Null uses Media:UploadRequestsPerMinutePerPartition"
        int UploadsPerMinutePerUser "Null uses Media:UploadRequestsPerMinutePerUser"
        int MaxBranches "Reserved, not enforced"
        int MaxActiveStaff "Reserved, not enforced"
        int MaxBeds "Reserved, not enforced"
        boolean IsDefault "UNIQUE WHERE IsDefault"
    }

    CORE_TENANT_SUBSCRIPTIONS {
        uuid Id PK
        uuid TenantId FK "Unique"
        uuid PlanId FK
        boolean IsSuspended
        timestamptz SuspendedAtUtc
        xid xmin "Concurrency token; touched by every change"
    }

    CORE_TENANT_SUBSCRIPTION_MODULES {
        uuid Id PK
        uuid TenantSubscriptionId FK "Unique with ModuleName; cascade"
        varchar ModuleName
        varchar BillingPeriod "Monthly | Yearly; null for migrated rows"
        numeric ListPrice "Per period, at the last payment"
        numeric AgreedPrice "Per period; null for migrated rows"
        varchar State "Pending | Active | PastDue | Expired | Suspended | Removed"
        timestamptz PaidThroughUtc
        timestamptz ManualPaidThroughUtc "Migrated expiry or deprecated-adapter date; baseline when a payment is voided"
        boolean IsLegacyOpenEnded "Migrated or adapter row without an end date"
        timestamptz ActivatedAtUtc "Null while never activated (Pending)"
        timestamptz RemovedAtUtc
        int LastReminderStage "30 | 7 | 1 days, reset by every payment"
        index IX_tenant_subscription_modules_State_PaidThroughUtc "Lifecycle job and reports"
    }

    CORE_SUBSCRIPTION_PAYMENTS {
        uuid Id PK "Client-generated allowed"
        uuid TenantId FK
        numeric AmountReceived "Equals the sum of line AgreedAmount"
        varchar Method "Cash | BankTransfer | Cheque | Other"
        timestamptz ReceivedAtUtc "Not in the future; revenue month"
        varchar Reference
        varchar Notes "Owner's internal remarks; not shown to the tenant"
        uuid RecordedByUserId "SuperAdmin"
        varchar Status "Recorded | Voided; never edited or deleted"
        varchar VoidReason
        timestamptz VoidedAtUtc
        uuid VoidedByUserId
    }

    CORE_SUBSCRIPTION_PAYMENT_LINES {
        uuid Id PK
        uuid SubscriptionPaymentId FK "Unique with ModuleName"
        varchar ModuleName
        varchar BillingPeriod
        int PeriodsCount "1 to 36"
        numeric ListAmount "Current price x periods"
        numeric DiscountAmount "ListAmount - AgreedAmount (negative above list)"
        numeric AgreedAmount
        timestamptz CoversFromUtc "Continues the current end inside the paid or grace period, else the recording time"
        timestamptz CoversToUtc
    }

    CORE_TENANT_CONTACTS {
        uuid Id PK
        uuid TenantId FK "Index; partial unique index UX_tenant_contacts_one_primary (IsPrimary AND NOT IsDeleted)"
        varchar Name "Max 200; business contact, never a patient"
        varchar Title "Max 100"
        varchar Phone "Max 32"
        varchar Email "Max 320"
        boolean IsPrimary
        boolean IsDeleted "Soft delete, audited"
    }

    CORE_TENANT_USAGE_DAILY {
        uuid TenantId PK "With UsageDate; FK core.tenants (cascade)"
        date UsageDate PK "UTC day; index"
        int ActiveStaffUsers "Staff who signed in or refreshed that day"
        int SignIns "New refresh-token families of staff"
        int BookingsCreated "From HospitalBookings"
        int VisitsCompleted "From HospitalBookings"
        int ConsultationsCompleted "From Consultations (tenant-affiliated consultants)"
        bigint StorageBytes "Tenant storage partition when the snapshot ran"
        timestamptz ComputedAtUtc
    }

    CORE_CONSULTANT_COMMISSION_RATES {
        uuid Id PK
        uuid ConsultantUserId FK "core.users (cascade); unique with EffectiveFromUtc"
        numeric Percent "0 to 100, two decimals"
        timestamptz EffectiveFromUtc "Never in the past when written"
        uuid SetByUserId
        varchar Reason "Max 1000"
    }

    CORE_CONSULTANT_LEDGER_ENTRIES {
        uuid Id PK
        uuid ConsultantUserId FK "Indexes (ConsultantUserId, State) and (ConsultantUserId, CreatedAt)"
        varchar EntryType "Earning | Commission | RefundReversal | CommissionReversal | Payout | PayoutReturned | Adjustment"
        numeric Amount "Signed, Payments:Currency"
        numeric CommissionPercent "Snapshot on payment entries"
        uuid PaymentId FK "core.payments; unique with EntryType when set"
        uuid ConsultationId "consultations.consultations id (no FK across schemas)"
        uuid PayoutId FK "core.consultant_payouts; unique with EntryType when set"
        varchar State "Pending | Available; index (State, AvailableAtUtc)"
        timestamptz AvailableAtUtc "Release time; null until the consultation reaches a final state"
        uuid CreatedByUserId "Adjustment only"
        varchar Reason "Adjustment only"
    }

    CORE_CONSULTANT_PAYOUT_HOLDS {
        uuid Id PK
        uuid ConsultantUserId FK "Partial unique while ReleasedAtUtc IS NULL"
        varchar Reason
        uuid PlacedByUserId
        timestamptz PlacedAtUtc
        timestamptz ReleasedAtUtc
        uuid ReleasedByUserId
        varchar ReleaseReason
    }

    CORE_CONSULTANT_PAYOUT_ACCOUNTS {
        uuid Id PK
        uuid ConsultantUserId FK "Unique"
        varchar Method "BankAccount | MobileWallet"
        varchar HolderName "Max 200"
        varchar BankName "Max 200"
        bytea EncryptedDetails "AES-256-GCM nonce, tag and ciphertext (IFieldEncryptor)"
        varchar KeyId "Encryption key id, for rotation"
        varchar MaskedSuffix "Last 4 characters"
        timestamptz ChangedAtUtc "Payouts wait Payouts:AccountChangeHoldHours after a change"
    }

    CORE_CONSULTANT_PAYOUTS {
        uuid Id PK "Also the gateway idempotency key"
        uuid ConsultantUserId FK "Unique with PeriodStartUtc"
        timestamptz PeriodStartUtc "Start of the Cairo local week"
        timestamptz PeriodEndUtc
        numeric Amount
        varchar Currency
        varchar Status "Pending | Processing | Paid | Failed | RequiresManualReview; index (Status, CreatedAt)"
        varchar Method "Account method at the claim"
        varchar AccountMaskedSuffix
        varchar GatewayProvider
        varchar GatewayPayoutId
        varchar FailureCode "Code only, never raw provider text"
        timestamptz ProcessingStartedAtUtc
        timestamptz PaidAtUtc
        timestamptz FailedAtUtc
        uuid ResolvedByUserId "Manual review"
        varchar ResolutionReason
        xid xmin "Concurrency token"
    }

    CORE_CONSULTANT_STATEMENTS {
        uuid Id PK
        uuid ConsultantUserId FK "Unique with WeekStartUtc"
        timestamptz WeekStartUtc
        timestamptz WeekEndUtc
        int ConsultationsPaid
        numeric Gross
        numeric Commission "Net of commission reversals"
        numeric Refunds
        numeric Adjustments
        numeric Net
        varchar Currency
        uuid PayoutId FK "The week's payout, when claimed by the run that wrote the statement"
    }

    CORE_CONSULTANT_PAYOUT_RUNS {
        timestamptz PeriodStartUtc PK "A completed weekly run"
        timestamptz PeriodEndUtc
        timestamptz CompletedAtUtc
        boolean PayoutsEnabled
        int StatementsCreated
        int PayoutsCreated
    }

    CORE_SUBSCRIBER_NOTES {
        uuid Id PK
        varchar SubscriberType "Tenant | Consultant | Pharmacy; index with SubscriberId, CreatedAt"
        uuid SubscriberId "Tenant id or consultant user id"
        uuid AuthorUserId FK "SuperAdmin"
        varchar Body "1 to 4000; no patient data"
        timestamptz CreatedAt "Append-only: a trigger refuses UPDATE and DELETE"
    }

    CORE_USERS {
        uuid Id PK
        uuid TenantId FK "Nullable for Global Patients, SuperAdmins, and Freelance Consultants"
        varchar Email "As entered (trimmed)"
        varchar NormalizedEmail UK "Trimmed lower-case Email; unique, used by every lookup and login"
        varchar PhoneNumber UK
        varchar PasswordHash
        varchar FullName
        varchar Role "SuperAdmin | TenantAdmin | Doctor | Pharmacist | Consultant | Nurse | Reception | Patient"
        boolean IsActive
        boolean CanIssueRefundApprovalCodes "Granted by TenantAdmin to Doctor or Nurse; default false"
        varchar SecurityStamp "Max 64; carried as the sstamp claim; replaced on deactivation, deletion, role, tenant or password change"
        timestamptz LastSignInAtUtc "Set by sign-in and session refresh; index with TenantId"
        boolean IsDeleted
        timestamptz CreatedAtUtc
    }

    CORE_REFRESH_TOKENS {
        uuid Id PK
        uuid UserId FK "References CORE_USERS"
        varchar TokenHash UK "SHA-256 hex digest"
        timestamptz ExpiresAtUtc
        timestamptz RevokedAtUtc
        uuid FamilyId "Indexed; shared by all tokens rotated from one login"
        uuid ReplacedByTokenId "Set when rotated; presenting a rotated token revokes the family"
        timestamptz CreatedAtUtc
        boolean IsDeleted
    }

    CORE_PATIENTS {
        uuid Id PK
        uuid UserId FK "Unique Reference to CORE_USERS"
        varchar NationalId "legacy plaintext, emptied by the task 15b backfill; nullable"
        bytea NationalIdCiphertext "AES-256-GCM (task 15b)"
        varchar NationalIdKeyId
        bytea NationalIdHash UK "HMAC-SHA256, unique where not null"
        varchar NationalIdLast4
        varchar Nationality "ISO alpha-2 of the passport"
        bytea PassportNumberCiphertext
        varchar PassportNumberKeyId
        bytea PassportNumberHash UK "HMAC-SHA256 of nationality and number, unique where not null"
        varchar PassportNumberLast4
        date DateOfBirth
        varchar Gender "Male | Female"
        varchar BloodType "APositive | ANegative | BPositive | BNegative | ABPositive | ABNegative | OPositive | ONegative | Unknown"
        decimal WeightKg
        decimal HeightCm
        timestamptz WeightRecordedAtUtc "Set when a guardian recorded the weight on a consultation request (task 26b)"
        uuid WeightRecordedByUserId "The guardian's user (task 26b)"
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
        jsonb ActiveMedicationsJson "Patient-entered items, hospital visit entries (VisitId, SourceTenantId) and consultation entries (PrescriptionId)"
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
        varchar Currency "Payments:Currency (default EGP)"
        varchar GatewayProvider "IPaymentGateway.ProviderName (MockGateway in Development)"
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
        index UX_payments_active_reference "UNIQUE (ReferenceModule, ReferenceEntityId) WHERE Status <> Failed AND NOT IsDeleted"
        index UX_payments_gateway_transaction "UNIQUE (GatewayProvider, GatewayTransactionId) WHERE GatewayTransactionId IS NOT NULL"
    }

    CORE_REFUND_APPROVAL_CODES {
        uuid Id PK
        uuid TenantId "Issuer and payment tenant"
        uuid PaymentId FK "Loose reference to CORE_PAYMENTS; code is valid for this payment only"
        varchar CodeHash "PBKDF2 hash of the 6-digit code; the code itself is never stored"
        uuid IssuedByUserId FK "TenantAdmin or authorized Doctor/Nurse"
        timestamptz ExpiresAtUtc "Issued + 5 minutes"
        timestamptz UsedAtUtc "Single use"
        uuid UsedByUserId
        timestamptz RevokedAtUtc "New code for the same payment, or issuer permission revoked"
        integer FailedAttempts "Locked at 5"
        boolean IsDeleted
        index IX_refund_approval_codes_PaymentId_ExpiresAtUtc "(PaymentId, ExpiresAtUtc)"
    }

    CORE_IDEMPOTENCY_RECORDS {
        uuid Id PK
        uuid UserId "Key scope: the signed-in user (loose reference to CORE_USERS)"
        varchar Key "Idempotency-Key header, 8-128 chars"
        varchar RequestFingerprint "SHA-256 hex of method, path, query and body"
        varchar Method
        varchar Path
        varchar Status "InProgress | Completed"
        integer ResponseStatusCode
        varchar ResponseContentType
        varchar ResponseLocation
        bytea ResponseBody "Stored response, at most Idempotency:MaxStoredResponseBytes"
        timestamptz CreatedAtUtc
        timestamptz LockedUntilUtc "An InProgress claim older than this may be taken over"
        timestamptz CompletedAtUtc
        timestamptz ExpiresAtUtc "Created + Idempotency:RetentionHours; purged after"
        index UX_idempotency_records_UserId_Key "UNIQUE (UserId, Key)"
        index IX_idempotency_records_ExpiresAtUtc "(ExpiresAtUtc)"
    }

    CORE_STORED_FILES {
        uuid Id PK "Client-generated or server id"
        varchar PartitionKind "Tenant | Consultant | Patient (storage prefix, quota, rate, fair queue)"
        uuid PartitionId
        varchar ScopeType "Consultation | PatientDocuments"
        uuid ScopeId "Consultation id or patient id (loose reference)"
        uuid UploadedByUserId
        varchar Kind "Image | Video | Pdf | VoiceNote"
        varchar OriginalFileName "Sanitized, max 255"
        varchar DeclaredContentType
        bigint DeclaredSizeBytes "Reserves quota until the real size is known"
        integer DeclaredDurationSeconds
        varchar ContentType "Clean type (HEIC becomes image/jpeg)"
        bigint SizeBytes
        varchar Status "PendingUpload | Queued | Processing | Ready | Rejected | Failed | Expired | Purged"
        varchar QuarantineKey "quarantine/<partition>/<fileId>"
        varchar ObjectKey "files/<partition>/<fileId>/original.<ext>"
        varchar ThumbnailKey
        varchar PreviewKey
        integer DurationSeconds
        integer Width
        integer Height
        varchar Sha256 "Of the clean object"
        varchar RejectionCode "INVALID_FILE_TYPE | FILE_TOO_LARGE | MEDIA_DURATION_TOO_LONG | MALWARE_DETECTED | MEDIA_UNREADABLE | UPLOAD_NOT_RECEIVED"
        varchar LastError "Internal, never returned"
        integer Attempts
        timestamptz UploadExpiresAtUtc
        timestamptz ConfirmedAtUtc
        timestamptz QueuedAtUtc
        timestamptz NextAttemptAtUtc "Retry backoff"
        timestamptz LeaseUntilUtc "Worker lease; expired leases are claimed again"
        timestamptz ReadyAtUtc
        timestamptz CompletedAtUtc
        uuid SourceFileId "Set on server-side copies"
        timestamptz HiddenAtUtc "Patient document hidden by the patient; never set on chat files"
        timestamptz PurgedAtUtc "Objects deleted after Media:HiddenDocumentRetentionDays (Status Purged, keys cleared)"
        xid xmin "Concurrency token"
        index IX_stored_files_HiddenAtUtc "WHERE HiddenAtUtc IS NOT NULL AND PurgedAtUtc IS NULL (purge job)"
        index IX_stored_files_Status_PartitionId_QueuedAtUtc "Media worker queue"
        index IX_stored_files_ScopeType_ScopeId_CreatedAt
        index IX_stored_files_PartitionId_CreatedAt "Quota and rate"
        index IX_stored_files_UploadedByUserId_CreatedAt "Per-user rate"
    }

    CORE_PATIENT_DOCUMENTS {
        uuid Id PK "Client-generated or server id"
        uuid PatientId FK
        uuid StoredFileId UK "File in the patient's PatientDocuments scope"
        varchar Title
        varchar Source "Upload | ConsultationChat"
        uuid SourceConsultationId
        uuid CreatedByUserId
        boolean IsDeleted "Hidden by the patient (soft delete, audited HidePatientDocument)"
    }

    CORE_LEGAL_DOCUMENTS {
        uuid Id PK
        varchar DocumentType "TermsOfUse | PrivacyPolicy | CookiePolicy | HealthDataConsent | HistorySharingConsent | TelemedicineConsent | CancellationRefundPolicy | PharmacyOrderingTerms | TenantSubscriptionAgreement | ConsultantAgreement | PharmacyPartnerAgreement | AcceptableUsePolicy"
        varchar Audience "Patient | Tenant | Staff | Consultant | Pharmacy | Website; unique with DocumentType"
    }

    CORE_LEGAL_DOCUMENT_VERSIONS {
        uuid Id PK
        uuid LegalDocumentId FK
        int VersionNumber "Unique per document"
        varchar Status "Draft | Published | Retired; partial unique index: one Published per document"
        varchar TitleAr
        varchar TitleEn
        text BodyAr "Markdown"
        text BodyEn "Markdown"
        varchar ContentSha256
        boolean IsPlaceholder "Seeded draft text to be replaced by a lawyer"
        boolean RequiresReacceptance "false only for editorial fixes, set at publication"
        timestamptz EffectiveAtUtc "Future value = notice period"
        timestamptz PublishedAtUtc
        uuid PublishedByUserId
        varchar PublicationReason
        timestamptz RetiredAtUtc
        xid xmin "Row version"
    }

    CORE_LEGAL_ACCEPTANCES {
        uuid Id PK
        uuid UserId FK "Unique with DocumentVersionId; append-only"
        uuid DocumentVersionId FK
        timestamptz AcceptedAtUtc
        varchar Channel "PatientApp | WebPortal | StaffDesk"
        varchar ClientInfo "App version or user agent, max 200"
        varchar IpAddress
        varchar Locale "ar | en"
    }

    CORE_PATIENT_CONSENTS {
        uuid Id PK "Client-generated allowed (offline desk)"
        uuid PatientId FK
        varchar ConsentType "HealthDataProcessing | HistorySharing | Telemedicine; partial unique: one active (WithdrawnAtUtc IS NULL) per patient and type"
        uuid DocumentVersionId FK "Consent text accepted"
        varchar Method "PatientApp | StaffRecordedSigned | GuardianApp"
        uuid RecordedByUserId "Staff-recorded only"
        uuid RecordedAtTenantId "Staff-recorded only"
        uuid SignedFormFileId "Optional scan in core.stored_files (tenant partition)"
        varchar PaperReference "Optional, max 100"
        timestamptz GrantedAtUtc
        timestamptz WithdrawnAtUtc
        uuid WithdrawnByUserId
        varchar WithdrawalMethod
        xid xmin "Row version"
    }

    MODULE_OUTBOX_MESSAGES {
        uuid Id PK "= IntegrationEvent.EventId; one table per schema: core, consultations, hospital_bookings"
        bigint Sequence UK "Identity; delivery order within the module"
        varchar EventType "Max 300; CLR type name of the event"
        jsonb Payload
        timestamptz OccurredAtUtc
        varchar Status "Pending | Processing | Processed | DeadLettered"
        integer Attempts
        timestamptz NextAttemptAtUtc "Indexed with Status"
        timestamptz LockedUntilUtc "Lease while Processing"
        timestamptz ProcessedAtUtc
        timestamptz DeadLetteredAtUtc
        varchar LastError "Max 2000; internal only"
    }

    MODULE_INBOX_MESSAGES {
        uuid EventId PK "One table per schema"
        varchar Handler PK "Max 200; handler class that processed the event"
        timestamptz ProcessedAtUtc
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
        varchar ActionType "Create | Update | SoftDelete | AccessClinicalSummary | CreateSuperAdmin | UpdateSuperAdminStatus | CreateTenant | UpdateTenantSubscription | CreateUser | UpdateUserStatus | CreateConsultant | UpdateConsultantSubscription | UpdateHospitalSettings | CancelConsultation | CancelHospitalBooking | ApproveRefund | PaymentRequiresManualReview | NoRefundCancellation | CompleteClinicalVisit | AddPrescriptionItem | UpdatePrescriptionItem | RemovePrescriptionItem | ReadClinicalHistory | PrintClinicalVisit | VerifyConsultant | UpdateRefundApprovalMode | UpdateRefundCodePermission | IssueRefundApprovalCode | UseRefundApprovalCode | FailedRefundApprovalCode | ConsultationFeeOverride | ApproveConsultationFee | WalkInFeeOverride | MarkNoShow | UpdateTenantStatus | RefreshTokenReuseDetected | ReprovisionTenant | RequeueOutboxMessage | CreateDepartment | CreateScheduleSlots | DeleteScheduleSlot | CheckInHospitalBooking | RescheduleHospitalBooking | SwapHospitalBookings | ReadVisitReportDiagnoses | ApproveDeskRefund | RejectConsultation | IssueConsultationPrescription | CreateHerb"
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
        varchar AccountStatus "Active | Suspended; index (task 12; replaced SubscriptionStatus and SubscriptionExpiresAtUtc)"
        varchar StatusReason "Max 1000"
        timestamptz StatusChangedAtUtc
        uuid StatusChangedByUserId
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
        varchar Status "Available | Held | Booked"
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
        decimal AgreedFeeAmount "Fee to pay; set on accept"
        decimal RequestedFeeAmount "Consultant's listed fee at request time"
        timestamptz FeeApprovedAtUtc "Patient approval of a changed fee"
        text ChiefComplaintAndSymptoms
        boolean ClinicalSummaryConsentGranted
        varchar Status "Pending | PendingApproval | Rejected | Expired | AcceptedAwaitingPayment | AwaitingFeeApproval | Confirmed | ActiveChat | InVideoCall | Completed | Cancelled"
        text RejectionReason
        timestamptz RejectedAtUtc "Start of the 30-day consultant brief window after a rejection (task 26)"
        uuid ActingGuardianPatientId "Guardian who requested for a dependent child; PatientId is then the child (task 26b, indexed)"
        uuid ActingGuardianUserId "The acting guardian's user (task 26b)"
        numeric DependentWeightKg "numeric(5,2), the child's weight given with the request (task 26b)"
        timestamptz DependentWeightRecordedAtUtc "When the weight was given (task 26b)"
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
        timestamptz RefundedAtUtc "Set from PaymentRefundedIntegrationEvent"
        varchar RefundReferenceId "Max 64"
        uint xmin "PostgreSQL optimistic concurrency token"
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
        varchar MessageType "Text | Image | File | SystemNotice | Video | VoiceNote"
        text MessageContent "Never changed after sending"
        varchar AttachmentUrl "Canonical /api/v1/consultations/{id}/attachments/{fileId}"
        uuid AttachmentFileId "Loose reference to CORE_STORED_FILES (scope Consultation); unique when set"
        boolean IsRead
        timestamptz SentAtUtc
        timestamptz DeliveredAtUtc "Receipt of the other participant"
        timestamptz ReadAtUtc "Receipt of the other participant"
        index IX_chat_messages_ChatRoomId_SentAtUtc_Id "History keyset paging"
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

    CORE_TENANTS ||--o{ HOSPITAL_BOOKINGS_CENTERS : "owns"
    HOSPITAL_BOOKINGS_CENTERS ||--o{ HOSPITAL_BOOKINGS_DEPARTMENTS : "contains_departments"
    HOSPITAL_BOOKINGS_CENTERS ||--o{ HOSPITAL_BOOKINGS_SCHEDULE_SLOTS : "offers_slots"
    HOSPITAL_BOOKINGS_DEPARTMENTS ||--o{ HOSPITAL_BOOKINGS_SCHEDULE_SLOTS : "schedules"
    CORE_USERS ||--o{ HOSPITAL_BOOKINGS_SCHEDULE_SLOTS : "doctor_schedule"
    HOSPITAL_BOOKINGS_CENTERS ||--o{ HOSPITAL_BOOKINGS_BOOKINGS : "receives_bookings"
    HOSPITAL_BOOKINGS_DEPARTMENTS ||--o{ HOSPITAL_BOOKINGS_BOOKINGS : "departmental_booking"
    HOSPITAL_BOOKINGS_SCHEDULE_SLOTS ||--o| HOSPITAL_BOOKINGS_BOOKINGS : "reserves_slot"
    CORE_PATIENTS ||--o{ HOSPITAL_BOOKINGS_BOOKINGS : "books_appointment"
    HOSPITAL_BOOKINGS_BOOKINGS ||--o{ HOSPITAL_BOOKINGS_BOOKING_HISTORIES : "tracks_changes"
    HOSPITAL_BOOKINGS_BOOKINGS ||--o{ HOSPITAL_BOOKINGS_BOOKING_CARE_ASSIGNMENTS : "care_team"
    HOSPITAL_BOOKINGS_BOOKINGS ||--o| HOSPITAL_BOOKINGS_CLINICAL_VISITS : "produces_visit"
    HOSPITAL_BOOKINGS_CLINICAL_VISITS ||--o| HOSPITAL_BOOKINGS_VISIT_PRESCRIPTIONS : "issues_rx"
    HOSPITAL_BOOKINGS_VISIT_PRESCRIPTIONS ||--|{ HOSPITAL_BOOKINGS_VISIT_PRESCRIPTION_ITEMS : "contains_items"
    HOSPITAL_BOOKINGS_BOOKINGS ||..o| CORE_PAYMENTS : "polymorphic_payment_ref"

    HOSPITAL_BOOKINGS_CENTERS {
        uuid Id PK
        uuid TenantId FK "Required, no column default"
        varchar Name
        varchar CenterType "Hospital | MedicalCenter | Clinic"
        varchar Address
        varchar Phone
        boolean AllowReceptionRescheduleOrSwap
        boolean IsActive
        boolean IsDeleted
        timestamptz CreatedAtUtc
        bigint SyncTxId "Writing transaction id, set by trigger erp_sync_track"
        bigint SyncSeq "hospital_bookings.sync_sequence, set by trigger"
    }

    HOSPITAL_BOOKINGS_DEPARTMENTS {
        uuid Id PK
        uuid HospitalCenterId FK
        varchar Name
        varchar Specialty
        varchar RoomNumber
        boolean IsActive
        boolean IsDeleted
        bigint SyncTxId "Writing transaction id, set by trigger erp_sync_track"
        bigint SyncSeq "hospital_bookings.sync_sequence, set by trigger"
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
        uuid FeePriceListItemId "Task 19: set when the fee came from the price list"
        varchar FeeServiceCode "Task 19"
        varchar FeeServiceName "Task 19"
        varchar Status "Available | Held | Booked"
        timestamptz HeldUntilUtc
        uuid HeldByPatientId
        uint xmin "PostgreSQL optimistic concurrency token"
        boolean IsDeleted
        bigint SyncTxId "Writing transaction id, set by trigger erp_sync_track"
        bigint SyncSeq "hospital_bookings.sync_sequence, set by trigger"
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
        varchar Status "PendingPayment | Confirmed | CheckedIn | Completed | Cancelled | NoShow"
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
        varchar PatientNotes "Patient condition text, max 1000; online bookings"
        uint xmin "PostgreSQL optimistic concurrency token"
        boolean IsDeleted
        bigint SyncTxId "Writing transaction id, set by trigger erp_sync_track"
        bigint SyncSeq "hospital_bookings.sync_sequence, set by trigger"
    }

    HOSPITAL_BOOKINGS_QUEUE_COUNTERS {
        uuid HospitalCenterId PK
        uuid DepartmentId PK
        date QueueDate PK "UTC day"
        integer LastNumber "Last queue number issued; incremented atomically in the booking transaction"
    }

    HOSPITAL_BOOKINGS_BOOKING_HISTORIES {
        uuid Id PK
        uuid BookingId FK
        varchar ActionType "Created | Rescheduled | Swapped | CheckedIn | Completed | Cancelled | NoShow | PaymentConfirmed | DeskRefunded | CareTeamAssigned | CareTeamUnassigned"
        uuid PerformedByUserId "Empty GUID for system actions (hold expiry)"
        varchar PerformedByRole "Caller role, or System"
        uuid PreviousSlotId
        uuid NewSlotId
        timestamptz PreviousStartUtc
        timestamptz NewStartUtc
        uuid SwappedWithBookingId
        text Notes
        timestamptz OccurredAtUtc
    }

    HOSPITAL_BOOKINGS_BOOKING_CARE_ASSIGNMENTS {
        uuid Id PK "Client-generated allowed"
        uuid BookingId FK "Cascade with the booking"
        uuid NurseUserId "Active Nurse of the booking's tenant; partial unique with BookingId while open"
        uuid AssignedByUserId
        timestamptz AssignedAtUtc
        uuid UnassignedByUserId
        timestamptz UnassignedAtUtc "Null while the assignment is open"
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
        text Diagnosis "Free text, max 1024"
        varchar DiagnosisCode "Nullable ICD-10 code, max 16, upper case; indexed; used by research analytics"
        text ClinicalNotes
        jsonb VitalsJson
        timestamptz VisitedAtUtc
        timestamptz CompletedAtUtc
        boolean IsCompleted
        boolean IsDeleted
        bigint SyncTxId "Writing transaction id, set by trigger erp_sync_track"
        bigint SyncSeq "hospital_bookings.sync_sequence, set by trigger"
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
        bigint SyncTxId "Writing transaction id, set by trigger erp_sync_track"
        bigint SyncSeq "hospital_bookings.sync_sequence, set by trigger"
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

> Offline sync tracking: `hospital_centers`, `departments`, `schedule_slots`, `bookings`, `clinical_visits` and `visit_prescriptions` have `SyncTxId` and `SyncSeq` (index `(SyncTxId, SyncSeq)`) and a `BEFORE INSERT OR UPDATE` trigger `trg_<table>_sync_track` calling `hospital_bookings.erp_sync_track()`. The trigger stamps the writing transaction id and the next `hospital_bookings.sync_sequence` value, and sets `UpdatedAt = now()` when the statement did not set it. Change feeds page on these columns (see `docs/Architecture.md` section 6.4). `booking_care_assignments` is not tracked itself: every assignment change also updates its booking row, and the bookings feed embeds the open care team. These tables, like every `BaseEntity` table, also have `CreatedAt`, `UpdatedAt` and `DeletedAt` (not repeated above).

> Every module schema (`core`, `consultations`, `hospital_bookings`) contains its own `outbox_messages` and `inbox_messages` tables (shown once above as `MODULE_OUTBOX_MESSAGES` / `MODULE_INBOX_MESSAGES`). An outbox row is written in the same transaction as the change that raised the event; an inbox row is written in the same transaction as the handler's change, keyed by event id and handler.

> Consultant money (task 12): `core.consultant_ledger_entries` has the `BEFORE UPDATE OR DELETE` trigger `erp_consultant_ledger_append_only` (function `core.erp_consultant_ledger_append_only()`), which refuses deletes and every change except a `Pending` entry becoming `Available`. Balances are computed from the ledger; there is no balance table. `consultations.consultant_profiles` replaced `SubscriptionStatus` and `SubscriptionExpiresAtUtc` with the account status columns (migration `ConsultantAccountStatus`, data mapping in `docs/Architecture.md` section 4.4).

> Indexes for the daily tenant usage snapshot (task 11): `core.refresh_tokens (CreatedAtUtc)`, `core.users (TenantId, LastSignInAtUtc)`, `hospital_bookings.bookings (BookedAtUtc)`, `hospital_bookings.clinical_visits (CompletedAtUtc)` and `consultations.consultations (CompletedAtUtc, ConsultantProfileId)`.

## Registered devices, branch sessions and notification channels (task 13)

Built in migration `DevicesBranchSessionsAndNotificationChannels` of `CoreDbContext`. All tables derive from `BaseEntity` (`CreatedAt`, `UpdatedAt`, `CreatedBy`, `UpdatedBy`, `DeletedAt`, `IsDeleted`; not repeated) except `notification_preferences`, a plain table keyed by user, category and channel. Behavior: `docs/Architecture.md` sections 2.1f and 7.1.

```mermaid
erDiagram
    CORE_TENANTS ||--o{ CORE_REGISTERED_DEVICES : "devices"
    CORE_REGISTERED_DEVICES ||--o{ CORE_BRANCH_SESSIONS : "signed_in_from"
    CORE_USERS ||--o{ CORE_BRANCH_SESSIONS : "sessions"
    CORE_NOTIFICATIONS ||--o{ CORE_NOTIFICATION_DELIVERIES : "deliveries"
    CORE_USERS ||--o{ CORE_USER_PUSH_TOKENS : "push_tokens"
    CORE_USERS ||--o{ CORE_NOTIFICATION_PREFERENCES : "preferences"

    CORE_REGISTERED_DEVICES {
        uuid Id PK
        uuid TenantId FK
        uuid BranchId "HospitalCenter id, validated through IBranchDirectory (no cross-schema FK)"
        varchar Name
        varchar DeviceKeyHash UK "SHA-256 of a 32-byte random key, shown once"
        varchar KeyPrefix "First 12 characters, display only"
        varchar Status "Active | Revoked"
        uuid RegisteredByUserId
        timestamptz LastSeenAtUtc
        timestamptz RevokedAtUtc
        uuid RevokedByUserId
        varchar RevokeReason
    }

    CORE_BRANCH_SESSIONS {
        uuid Id PK "Carried as the sid claim"
        uuid UserId FK
        uuid TenantId "Null for platform users, patients and consultants"
        uuid BranchId "Null until selected, or for roles without branches"
        uuid DeviceId FK "Null on unregistered devices"
        varchar BranchSource "RegisteredDevice | UserSelected | None"
        uuid RefreshTokenFamilyId "Unique while open: one open session per family"
        timestamptz SignedInAtUtc
        timestamptz LastSeenAtUtc "Written at most every 5 minutes"
        timestamptz SignedOutAtUtc
        varchar EndReason "SignOut | BranchSwitched | RemoteSignOut | DeviceRevoked | UserRevoked | Expired"
    }

    CORE_USER_PUSH_TOKENS {
        uuid Id PK
        uuid UserId FK
        varchar Platform "Android | iOS | Web"
        varchar Token UK
        varchar AppVersion
        timestamptz LastSeenAtUtc
        timestamptz RevokedAtUtc
    }

    CORE_NOTIFICATION_PREFERENCES {
        uuid UserId PK "With Category and Channel"
        varchar Category PK "Security | PaymentIssues | Payments | Bookings | Consultations | Subscription | Legal | Account | General"
        varchar Channel PK "Push | Sms | Email | WhatsApp"
        boolean Enabled "Mandatory categories ignore false for push and email"
        timestamptz UpdatedAtUtc
    }

    CORE_NOTIFICATION_DELIVERIES {
        uuid Id PK
        uuid NotificationId FK "Unique with Channel; written with the notification in one transaction"
        varchar Channel "Push | Sms | Email | WhatsApp"
        varchar Status "Queued | Sending | Sent | Failed | Skipped"
        int Attempts
        timestamptz NextAttemptAtUtc
        timestamptz LockedUntilUtc "Lease while Sending"
        varchar ProviderMessageId
        varchar LastErrorCode "Code only"
    }

    CORE_NOTIFICATION_TEMPLATES {
        uuid Id PK
        varchar NotificationType "A notification type or DEFAULT; unique with Channel, Locale and Version"
        varchar Channel "Email | Sms | WhatsApp"
        varchar Locale "ar | en"
        int Version "A new version on every edit"
        varchar Subject "Email only"
        text Body "Only the placeholders fullName and appName; no clinical data"
        boolean IsActive "One active version per type, channel and locale"
        uuid UpdatedByUserId
    }
```

> Column and index notes:
> - `core.users.PreferredLocale` (`varchar(8)`, default `ar`): the language of SMS, email and WhatsApp text.
> - Indexes: `registered_devices (DeviceKeyHash)` unique, `(TenantId, Status)`, `(TenantId, BranchId)`; `branch_sessions (RefreshTokenFamilyId) WHERE SignedOutAtUtc IS NULL` unique, `(UserId, SignedInAtUtc)`, `(TenantId, BranchId, SignedInAtUtc)` for the activity report, `(LastSeenAtUtc) WHERE SignedOutAtUtc IS NULL` for the idle sweep; `notification_deliveries (NotificationId, Channel)` unique and `(Status, NextAttemptAtUtc) WHERE Status IN ('Queued','Sending')` for the worker's claim; `notification_templates (NotificationType, Channel, Locale) WHERE IsActive` unique.
> - Deleting a notification soft-deletes it; its delivery rows stay and are skipped (`RECIPIENT_UNAVAILABLE`) when still queued.

## Reporting engine (task 14)

Built in migration `ReportingEngine` of `CoreDbContext`; the report indexes on hospital tables are in migration `ReportingIndexes` of `HospitalBookingsDbContext`. All three tables derive from `BaseEntity` (not repeated). Behavior: `docs/Architecture.md` section 4.5.

```mermaid
erDiagram
    CORE_USERS ||--o{ CORE_SAVED_REPORTS : "owns"
    CORE_SAVED_REPORTS ||--o{ CORE_REPORT_SCHEDULES : "scheduled"
    CORE_USERS ||--o{ CORE_REPORT_EXPORTS : "requests"

    CORE_SAVED_REPORTS {
        uuid Id PK
        uuid OwnerUserId FK
        uuid TenantId "Null for platform reports"
        varchar ReportKey "module.name"
        varchar Name
        jsonb QueryJson "ReportQueryInput: from/to or relativePeriod, filters, groupBy, measures, compareTo, sort"
        text_array SharedWithRoles "Tenant roles; access re-checked at every run"
    }

    CORE_REPORT_SCHEDULES {
        uuid Id PK
        uuid SavedReportId FK
        uuid OwnerUserId
        uuid TenantId "Null for platform reports"
        varchar Frequency "Daily | Weekly | Monthly"
        time LocalTime "Reporting:TimeZone"
        int DayOfWeek "Weekly: 0 Sunday to 6"
        int DayOfMonth "Monthly: 1 to 28"
        varchar Format "Csv | Xlsx | Pdf"
        uuid_array RecipientUserIds "Users of the owner's tenant who may run the report"
        timestamptz NextRunAtUtc
        timestamptz LastRunAtUtc
        boolean IsActive
        varchar DeactivationReason "SAVED_REPORT_NOT_FOUND | FORBIDDEN | REPORT_NOT_FOUND"
    }

    CORE_REPORT_EXPORTS {
        uuid Id PK
        uuid RequestedByUserId FK
        uuid TenantId "Null for platform reports"
        varchar ReportKey
        jsonb QueryJson
        varchar Format "Csv | Xlsx | Pdf"
        varchar Status "Queued | Running | Ready | Failed | Expired"
        uuid ScheduleId "Set for scheduled exports"
        varchar ObjectKey "reports/tenants/{tenantId}/{id}.{ext} or reports/platform/{userId}/{id}.{ext}"
        varchar FileName
        varchar ContentType
        bigint SizeBytes
        int RowCount
        int Attempts
        timestamptz LockedUntilUtc "Worker lease"
        timestamptz StartedAtUtc
        timestamptz CompletedAtUtc
        varchar FailureCode "An error code, never provider text"
        timestamptz ExpiresAtUtc "Reporting:ExportRetentionDays"
    }
```

> Column and index notes:
> - Indexes: `saved_reports (OwnerUserId)`, `(TenantId)`; `report_schedules (NextRunAtUtc) WHERE "IsActive" AND NOT "IsDeleted"` (the scheduler's claim), `(SavedReportId)`, `(OwnerUserId)`; `report_exports (Status, CreatedAt) WHERE "Status" IN ('Queued','Running')` (the worker's fair claim), `(RequestedByUserId, CreatedAt)`, `(ExpiresAtUtc) WHERE "Status" <> 'Expired'` (the purge).
> - Report indexes on hospital tables: `bookings (HospitalCenterId, ScheduledStartUtc)`, `bookings (PaidAtUtc) WHERE "PaidAtUtc" IS NOT NULL`, `bookings (CancelledAtUtc) WHERE "CancelledAtUtc" IS NOT NULL`, `clinical_visits (HospitalCenterId, CompletedAtUtc)`, `schedule_slots (HospitalCenterId, StartAtUtc)`.
> - Export files are objects in storage, not `core.stored_files` rows; the purge deletes the object and keeps the row as `Expired`.
> - `core.audit_logs.ActionType` gained `ReadClinicalAggregateReport`, `ExportReport`, `SaveReport`, `UpdateSavedReport`, `DeleteSavedReport`, `CreateReportSchedule`, `UpdateReportSchedule` and `DeleteReportSchedule` (text column, no schema change).

## Patient registry, letterhead, front desk and patient experience (task 15)

Built in migration `PatientRegistryBrandingAndProfile` of `CoreDbContext` and migration `FrontDeskQueueAndPatientExperience` of `HospitalBookingsDbContext`. Tables marked BaseEntity carry `CreatedAt`, `UpdatedAt`, `DeletedAt`, `IsDeleted` (not repeated). Behavior: `docs/Architecture.md` sections 2.1g, 6.6 and 8.2.

```mermaid
erDiagram
    CORE_PATIENTS ||--o{ CORE_PATIENT_FILE_NUMBERS : "one file per tenant"
    CORE_TENANTS ||--|| CORE_PATIENT_FILE_COUNTERS : "numbers files"
    CORE_PATIENTS ||--o{ CORE_PATIENT_MERGES : "source or target"
    CORE_TENANTS ||--o| CORE_TENANT_BRANDINGS : "letterhead"
    HOSPITAL_CENTERS ||--o{ CASH_DRAWER_SHIFTS : "drawers"
    CASH_DRAWER_SHIFTS ||--o{ BOOKINGS : "collections and desk refunds"
    HOSPITAL_CENTERS ||--|| RECEIPT_COUNTERS : "numbers receipts"
    BOOKINGS ||--o| VISIT_FEEDBACK : "rated"
    BOOKINGS ||--o| BOOKINGS : "free follow-up of"

    CORE_PATIENT_FILE_NUMBERS {
        uuid Id PK "BaseEntity"
        uuid TenantId
        uuid PatientId FK
        bigint Number "Unique per tenant; 1, 2, 3..."
        uuid OpenedByUserId "Null when opened by the first service"
        timestamptz OpenedAtUtc
    }

    CORE_PATIENT_FILE_COUNTERS {
        uuid TenantId PK
        bigint LastNumber "Locked FOR UPDATE while a file opens"
    }

    CORE_PATIENT_MERGES {
        uuid Id PK "BaseEntity"
        uuid TenantId
        uuid SourcePatientId "Desk-registered duplicate; one active merge per source"
        uuid TargetPatientId
        varchar Reason
        uuid MergedByUserId
        timestamptz MergedAtUtc
        uuid UndoneByUserId
        timestamptz UndoneAtUtc
        varchar UndoReason
    }

    CORE_TENANT_BRANDINGS {
        uuid Id PK "BaseEntity"
        uuid TenantId "Unique"
        varchar DisplayName
        varchar LegalName
        varchar Address
        varchar Phone
        varchar Email
        varchar TaxRegistrationNumber
        varchar CommercialRegistrationNumber
        varchar FooterText
        uuid LogoFileId "core.stored_files, scope TenantBranding"
    }

    CASH_DRAWER_SHIFTS {
        uuid Id PK "BaseEntity, sync-tracked; client-generated id"
        uuid TenantId
        uuid HospitalCenterId FK
        uuid CashierUserId "One open shift per cashier and branch"
        varchar Status "Open | Closed"
        numeric OpeningBalance
        varchar Currency
        timestamptz OpenedAtUtc "Server time"
        timestamptz OpenedOnDeviceAtUtc "Device time, informational"
        timestamptz ClosedAtUtc
        uuid ClosedByUserId
        numeric CashCollected "Closing snapshot computed on the server"
        numeric CashRefunded
        numeric NonCashCollected
        numeric ExpectedCash
        numeric CountedCash
        numeric Variance "Counted minus expected"
        varchar ClosingNotes "Required for a variance"
        xid xmin "Row version"
    }

    RECEIPT_COUNTERS {
        uuid HospitalCenterId PK
        bigint LastNumber "Row locked until the payment commits (gapless)"
    }

    DOCTOR_WORKING_HOURS {
        uuid Id PK "BaseEntity"
        uuid TenantId
        uuid HospitalCenterId
        uuid DoctorUserId
        varchar DayOfWeek
        time StartLocalTime "HospitalBookings:TimeZone"
        time EndLocalTime
    }

    SCHEDULE_BLOCKS {
        uuid Id PK "BaseEntity"
        uuid TenantId
        uuid HospitalCenterId "Null: every branch"
        uuid DoctorUserId "Vacation only"
        varchar Kind "Vacation | Holiday"
        timestamptz StartUtc
        timestamptz EndUtc
        varchar Reason
        uuid CreatedByUserId
    }

    WAITLIST_ENTRIES {
        uuid Id PK "BaseEntity"
        uuid TenantId
        uuid HospitalCenterId
        uuid DoctorUserId
        uuid PatientId
        date PreferredDate "Local day"
        varchar Status "Waiting | Offered | Booked | Expired | Cancelled"
        uuid OfferedSlotId
        uuid OfferedBookingId "The pending booking of the offer"
        timestamptz OfferedAtUtc
        timestamptz OfferExpiresAtUtc
    }

    DOCTOR_FOLLOW_UP_POLICIES {
        uuid Id PK "BaseEntity"
        uuid TenantId
        uuid DoctorUserId "Unique per tenant"
        int FreeFollowUpDays "0 to 90"
        uuid UpdatedByUserId
    }

    VISIT_FEEDBACK {
        uuid Id PK "BaseEntity"
        uuid BookingId "Unique"
        uuid PatientId "Never returned to the tenant"
        uuid TenantId
        uuid HospitalCenterId
        uuid DepartmentId
        uuid DoctorUserId
        varchar DoctorName
        int Rating "1 to 5"
        varchar Comment
        timestamptz SubmittedAtUtc
    }

    PATIENT_MERGE_MOVES {
        uuid Id PK
        uuid MergeId "core.patient_merges"
        varchar EntityType "Booking | ClinicalVisit | VisitPrescription"
        uuid EntityId
        uuid SourcePatientId
        uuid TargetPatientId
        timestamptz MovedAtUtc
        timestamptz RevertedAtUtc
    }

    PATIENT_RECORD_MOVES {
        uuid Id PK
        uuid MergeId "core.patient_merges; index"
        varchar EntityType "CLR entity name, for example Admission, ChargeItem, Consultation"
        uuid EntityId
        uuid SourcePatientId
        uuid TargetPatientId
        timestamptz MovedAtUtc
        timestamptz RevertedAtUtc
    }

    CORE_PATIENT_SUMMARY_MERGE_ENTRIES {
        uuid Id PK
        uuid MergeId "core.patient_merges; index"
        uuid TargetPatientId
        varchar ListName "Allergies | ChronicConditions | ActiveMedications | ActiveHerbalPrescriptions | MajorSurgeries"
        text ElementJson "the list element the merge added to the target's summary"
        timestamptz AddedAtUtc
        timestamptz RevertedAtUtc
    }
```

> Column and index notes:
> - Task 26c (review M-12): `PATIENT_RECORD_MOVES` exists once per schema in `inpatient`, `accounting` and `consultations` (`patient_record_moves`, shared mapping `Erp.SharedKernel.Patients.PatientRecordMoves`); `core.patient_summary_merge_entries` records the clinical summary elements a merge added. Review M-10: `core.patient_clinical_summaries` uses the PostgreSQL `xmin` system column as its row version.
> - `core.users` gained `IsDeskRegistered` (default false) and `PhotoFileId`; `core.patients` gained `RegisteredByTenantId` and `MergedIntoPatientId` (filtered index), plus an index on `DateOfBirth` for duplicate detection.
> - `hospital_bookings.bookings` gained `CalledInAtUtc`, `LastCalledAtUtc`, `AttendanceConfirmedAtUtc`, `ReminderSentAtUtc`, `ReceiptSequence` and `ReceiptNumber` (unique `(HospitalCenterId, ReceiptSequence)` where set), `ProvisionalReceiptReference`, `CashDrawerShiftId` and `RefundCashDrawerShiftId` (filtered indexes), `DeskRefundedAtUtc`, `IsFreeFollowUp` and `FollowUpOfBookingId` (unique where set and not cancelled: one free follow-up per visit), and the filtered index `IX_bookings_reminder_due (ScheduledStartUtc) WHERE "ReminderSentAtUtc" IS NULL AND "Status" = 'Confirmed'`. `PaymentMethod` gained `FreeFollowUp`; `BookingHistory.ActionType` gained `CalledIn`, `AttendanceConfirmed`, `PatientMerged`, `PatientMergeUndone` and `WaitlistOffered` (text columns, no schema change).
> - Partial unique indexes: `cash_drawer_shifts (CashierUserId, HospitalCenterId) WHERE "Status" = 'Open'`; `waitlist_entries (PatientId, DoctorUserId, HospitalCenterId, PreferredDate) WHERE "Status" IN ('Waiting','Offered')`; `core.patient_merges (SourcePatientId) WHERE "UndoneAtUtc" IS NULL`. Unique: `core.patient_file_numbers (TenantId, PatientId)` and `(TenantId, Number)`, `core.tenant_brandings (TenantId)`, `doctor_follow_up_policies (TenantId, DoctorUserId)`, `visit_feedback (BookingId)`.
> - Task 26: `core.patient_tenant_history_approvals` (`Id`, `PatientId`, `TenantId`, `Source` `App`, `SelfBooked` (task 26c: written by Core from `OnlineBookingConfirmedIntegrationEvent`; existing confirmed online bookings backfilled through the HospitalBookings outbox by migration `BackfillSelfBookedApprovals`) or `Grandfathered`, `GrantedAtUtc`, `GrantedByUserId`, `RevokedAtUtc`, `RevokedByUserId`, base audit columns), unique `(PatientId, TenantId) WHERE "RevokedAtUtc" IS NULL` and an index on `TenantId`; rows are never deleted. The migration grandfathers one `Grandfathered` row per existing `core.patient_file_numbers` row. `consultations.consultations` gained `RejectedAtUtc` (backfilled from `UpdatedAt` for existing rejections).
> - Task 26b: `consultations.consultations` gained `ActingGuardianPatientId` (indexed), `ActingGuardianUserId`, `DependentWeightKg` (`numeric(5,2)`) and `DependentWeightRecordedAtUtc` (all nullable, migration `DependentConsultations`); `core.patients` gained `WeightRecordedAtUtc` and `WeightRecordedByUserId` (nullable, migration `DependentWeightOnPatientRecord`).
> - `cash_drawer_shifts` has the `erp_sync_track` trigger (change feed).
> - `core.audit_logs.ActionType` gained `RegisterPatientAtDesk`, `SearchPatients`, `MergePatients`, `UndoPatientMerge`, `UpdateTenantBranding`, `UpdateTenantLogo`, `UpdateProfilePhoto`, `SetDoctorWorkingHours`, `CreateScheduleBlock`, `DeleteScheduleBlock`, `SetFollowUpPolicy`, `FreeFollowUpFee`, `OpenCashDrawerShift`, `CloseCashDrawerShift`, `QrCheckIn` and `CancelByBookingLink` (text column, no schema change).
> - `core.notification_templates` gained the seeded `BOOKING_REMINDER` email templates (`ar`, `en`).

## Identity documents, family links and queue display devices (task 15b)

Migration `CoreDbContext` `20261212034234_PatientIdentityProtectionFamiliesAndDisplays`.

```mermaid
erDiagram
    CORE_PATIENTS ||--o{ CORE_PATIENT_GUARDIANSHIPS : "is guardian in"
    CORE_PATIENTS ||--o{ CORE_PATIENT_GUARDIANSHIPS : "is dependent in"

    CORE_PATIENT_GUARDIANSHIPS {
        uuid Id PK "client id accepted"
        uuid GuardianPatientId
        uuid DependentPatientId
        varchar Relationship "Parent | LegalGuardian"
        boolean VerifiedByDesk
        boolean CreatedByGuardian "task 16b"
        uuid VerifiedByUserId "desk user, or the guardian for an app link"
        uuid VerifiedAtTenantId "nullable since task 16b"
        timestamptz VerifiedAtUtc
        timestamptz EndedAtUtc
        uuid EndedByUserId
        varchar EndReason
    }
```

> Column and index notes:
> - `core.patients`: `NationalId` became nullable and lost its unique index (it is the legacy plaintext column, filtered index `IX_patients_legacy_national_id_pending` where not null, emptied by the startup backfill and dropped in a later release). New columns `NationalIdCiphertext`, `NationalIdKeyId`, `NationalIdHash` (unique where not null), `NationalIdLast4`, `Nationality`, `PassportNumberCiphertext`, `PassportNumberKeyId`, `PassportNumberHash` (unique where not null; the nationality is part of the hashed value) and `PassportNumberLast4`. The `Down` migration puts an `encrypted:<id>` placeholder into rows without plaintext (the ciphertext cannot be decrypted in SQL).
> - `core.patient_guardianships`: unique `(GuardianPatientId, DependentPatientId) WHERE "EndedAtUtc" IS NULL` (`IX_patient_guardianships_one_open_link`); index on `DependentPatientId`. Migration `AppCreatedDependents` (task 16b) adds `CreatedByGuardian` (default false) and makes `VerifiedAtTenantId` nullable: a child a guardian adds in the app has a link with `VerifiedByDesk = false`, `CreatedByGuardian = true`, the guardian's user as `VerifiedByUserId` and no tenant. Its `core.patients` row has no `RegisteredByTenantId`, and its health-data consent in `core.patient_consents` has `Method = GuardianApp` with the guardian as `RecordedByUserId`.
> - `core.registered_devices` gained `Kind` (`Workstation` default, `QueueDisplay`).
> - `core.audit_logs.ActionType` gained `LinkDependent`, `EndDependentLink`, `ReadDependentRecord` and `ActForDependent` (text column, no schema change).
> - Desk-registered dependents without a phone get a reserved `dep-` + 28 hex characters value in `core.users.PhoneNumber` (unique, never dialed).

## Price lists and charge items (task 19, schema `accounting`)

Migrations `AccountingDbContext` `20261212042623_InitialAccounting` (new schema, history table `accounting.__EFMigrationsHistory`, `outbox_messages`, `inbox_messages`, `sync_sequence` and the `accounting.erp_sync_track()` trigger function) and `HospitalBookingsDbContext` `20261212042605_SlotFeePriceListSource` (three nullable columns on `hospital_bookings.schedule_slots`). Behavior: `docs/Architecture.md` section 4.6.

```mermaid
erDiagram
    ACCOUNTING_BILLABLE_SERVICES ||--o{ ACCOUNTING_PRICE_LIST_ITEMS : "priced in"
    ACCOUNTING_PRICE_LISTS ||--o{ ACCOUNTING_PRICE_LIST_ITEMS : "contains"
    ACCOUNTING_PAYERS ||--o{ ACCOUNTING_PRICE_LISTS : "payer lists"
    ACCOUNTING_CHARGE_ITEMS ||--o| ACCOUNTING_CHARGE_ITEM_VOIDS : "voided by"

    ACCOUNTING_BILLABLE_SERVICES {
        uuid Id PK "BaseEntity, client id accepted; sync"
        uuid TenantId
        varchar ServiceType "OutpatientExamination | InpatientAdmissionFee | InpatientStay | InpatientProcedure | InpatientMedication | Consumable"
        varchar Code "Upper-case, unique (TenantId, Code)"
        varchar Name
        varchar NameAr
        varchar Unit "PerVisit | PerDay | PerProcedure | PerUnit | PerDose"
        uuid DoctorUserId "Examination qualifier"
        uuid DepartmentId "Examination qualifier"
        varchar TaxCategory "Reserved for e-invoicing"
        boolean IsActive
    }
    ACCOUNTING_PAYERS {
        uuid Id PK "BaseEntity, client id accepted"
        uuid TenantId
        varchar Name
        varchar PayerType "Insurance | Corporate | Government"
        boolean IsActive
    }
    ACCOUNTING_PRICE_LISTS {
        uuid Id PK "BaseEntity, client id accepted; sync"
        uuid TenantId
        varchar Name
        varchar Kind "SelfPay | Payer"
        uuid PayerId FK "Payer lists only"
        uuid BranchId "Null = every branch"
        varchar Currency "Payments:Currency"
        boolean IsDefault
        varchar Status "Active | Archived"
        timestamptz ArchivedAtUtc
        uuid ArchivedByUserId
        varchar ArchiveReason
        uint xmin "Concurrency token of every price change"
    }
    ACCOUNTING_PRICE_LIST_ITEMS {
        uuid Id PK "BaseEntity; sync"
        uuid TenantId
        uuid PriceListId FK
        uuid BillableServiceId FK
        numeric UnitPrice
        timestamptz ValidFromUtc
        timestamptz ValidToUtc "Null = current price"
        uuid ChangedByUserId
        varchar ChangeReason
    }
    ACCOUNTING_CHARGE_ITEMS {
        uuid Id PK "ChargeItemId of the event"
        int ContractVersion
        uuid TenantId
        uuid BranchId
        uuid PatientId
        varchar EncounterType "Outpatient | Inpatient"
        uuid EncounterId
        varchar ServiceType
        varchar ServiceCode
        varchar Description
        varchar SourceModule
        uuid SourceEntityId
        varchar ServiceUnitType "Department | Ward"
        uuid ServiceUnitId
        uuid OrderedByUserId
        uuid PerformedByUserId
        varchar CaseSource
        uuid PayerId
        numeric Quantity
        numeric UnitPrice
        numeric ListUnitPrice
        numeric Amount
        varchar Currency
        varchar PriceSource "PriceList | SlotFee | Override | Free | Unpriced | null (version 1)"
        uuid PriceListItemId
        varchar PaymentMethod
        varchar SettlementStatus "PaidAtPointOfService | OnAccount"
        timestamptz RenderedAtUtc
        timestamptz RecordedAtUtc
        uuid SourceEventId
        varchar Status "Active | Voided"
        varchar VoidReasonCode
        uuid VoidedByUserId
        timestamptz VoidedAtUtc
    }
    ACCOUNTING_CHARGE_ITEM_VOIDS {
        uuid ChargeItemId PK "One void per item, kept even before the item arrives"
        uuid TenantId
        varchar SourceModule
        varchar ReasonCode "Refunded | Cancelled | Corrected"
        uuid VoidedByUserId
        timestamptz VoidedAtUtc
        timestamptz RecordedAtUtc
    }
    ACCOUNTING_PATIENT_ACCOUNT_ENTRIES {
        uuid Id PK "Deposit or refund id of the event (task 17 adds the writer)"
        uuid TenantId
        uuid PatientId
        varchar EncounterType
        uuid EncounterId
        varchar EntryType "Deposit | DepositRefund"
        numeric Amount
        varchar Currency
        varchar Method
        varchar ReceiptNumber
        timestamptz OccurredAtUtc
        timestamptz RecordedAtUtc
    }
```

> Indexes and constraints:
> - `billable_services`: unique `(TenantId, Code)`; `(TenantId, ServiceType)`.
> - `price_lists`: `UX_price_lists_default_scope`, unique `(TenantId, Kind, COALESCE(PayerId, empty uuid), COALESCE(BranchId, empty uuid)) WHERE IsDefault AND Status = 'Active' AND NOT IsDeleted` (written in the migration; NULL payer and branch compare equal); `(TenantId, Kind, Status)`; `PayerId`.
> - `price_list_items`: `IX_price_list_items_current`, unique `(PriceListId, BillableServiceId) WHERE ValidToUtc IS NULL`; `(PriceListId, BillableServiceId, ValidFromUtc)`; `TenantId`.
> - `charge_items`: `(TenantId, EncounterType, EncounterId)`, `(TenantId, PatientId, RenderedAtUtc)`, `(TenantId, RenderedAtUtc)` (the `billing.charges` report), `(PatientId, EncounterType, EncounterId)` (the patient's own bill).
> - `patient_account_entries`: `(TenantId, EncounterType, EncounterId)`.
> - `billable_services`, `price_lists` and `price_list_items` carry `SyncTxId` and `SyncSeq` with the `accounting.erp_sync_track()` trigger; `charge_items` is not sync-tracked (online back office).
> - `core.audit_logs.ActionType` gained `ChangePrice`, `CreatePriceList`, `ArchivePriceList`, `MakeDefaultPriceList`, `CreateBillableService`, `UpdateBillableService`, `CreatePayer`, `UpdatePayer` (text column, no schema change).

## Inpatient core (task 17, schema `inpatient`)

Built by the `InitialInpatient` migration of `InpatientDbContext`. Tables marked "sync" carry `SyncTxId` and `SyncSeq` with the `inpatient.erp_sync_track()` trigger and derive from BaseEntity (`CreatedAt`, `UpdatedAt`, `CreatedBy`, `UpdatedBy`, `IsDeleted`, `DeletedAt`); `xmin` marks the concurrency token. The planned diagram below ("Inpatient core (task 17, schema `inpatient`)") shows the relationships; the built columns differ as listed here.

| Table | Built columns and constraints |
|---|---|
| `room_types` (sync) | `TenantId`, `Code` (unique per tenant), `Name`, `ElectiveDepositAmount` (numeric, optional), `IsActive` |
| `wards` (sync) | `TenantId`, `BranchId`, `Code` (unique per tenant and branch), `Name`, `WardType`, `GenderPolicy`, `IsActive` |
| `rooms` (sync) | `TenantId`, `WardId` FK, `RoomTypeId` FK, `Code` (unique per ward), `IsActive` |
| `beds` (sync, xmin) | `TenantId`, `RoomId` FK, `Label` (unique per room), `Status`, `StatusChangedAtUtc`, `ReservedForRequestId`, `ReservedUntilUtc`, `CurrentAdmissionId`, `IsActive` |
| `bed_status_history` | `BedId` FK, `FromStatus`, `ToStatus`, `Reason`, `ChangedByUserId`, `ChangedAtUtc` |
| `inpatient_settings` | PK `TenantId`, `CensusLocalTime` (time), `MinimumChargedDays`, `RequireElectiveDeposit`, `UpdatedAtUtc`, `UpdatedByUserId` (no shift pattern yet) |
| `admission_requests` (sync, xmin) | as planned, with `AdmissionType` (`Elective`, `Emergency`) instead of a priority, plus `AdmissionId` and `ClosedAtUtc` |
| `admissions` (sync, xmin) | as planned, plus `AdmissionSequence` (unique per branch with `BranchId`) and `CancelledAtUtc`; without `SpO2Scale` and the early warning columns (task 18); partial unique `UX_admissions_open_patient` on (`TenantId`, `PatientId`) where `Status` is `Admitted` or `DischargeOrdered` |
| `bed_stays` | as planned; partial unique `UX_bed_stays_open_bed` on `BedId` where `EndedAtUtc` is null |
| `admission_care_team` | as planned, plus `RemovedByUserId`; partial unique (`AdmissionId`, `UserId`) where `RemovedAtUtc` is null |
| `admission_history` | as planned (actions also `CareTeamChanged`, `DischargeSummaryUpdated`) |
| `discharge_summaries` | `AdmissionId` FK, `Version` (unique per admission), `PrimaryDiagnosisCode`, `SecondaryDiagnosisCodesJson` (jsonb), `Summary`, `DischargeMedicationsJson` (jsonb), `FollowUpInstructions`, `AuthorDoctorUserId`, `CreatedAtUtc`; versions are never edited (not sync-tracked) |
| `stay_charge_days` | as planned, plus `TenantId`, `WardId`, `UnitPrice`, `PriceSource`, `PriceListItemId`, `VoidedAtUtc`; unique (`AdmissionId`, `StayDate`) |
| `admission_deposits` (sync) | as planned; unique (`BranchId`, `ReceiptSequence`); `CashDrawerShiftId` is the HospitalBookings shift |
| `admission_deposit_refunds` (sync) | as planned, plus `TenantId`, `BranchId`, `PatientId`, `Currency` |
| `admission_counters`, `deposit_receipt_counters` | PK `BranchId`, `LastNumber` |
| `outbox_messages`, `inbox_messages` | module messaging |

Not built from the planned diagram: `ward_shift_assignments`. `core.audit_logs.ActionType` gains `ChangeInpatientSetup`, `ChangeInpatientSettings`, `ChangeBedStatus`, `CreateAdmissionRequest`, `CancelAdmissionRequest`, `AdmitPatient`, `OverrideWardGenderPolicy`, `TransferPatient`, `ChangeAttendingDoctor`, `ChangeAdmissionCareTeam`, `OrderDischarge`, `WithdrawDischargeOrder`, `DischargePatient`, `CancelAdmission`, `RecordAdmissionDeposit`, `RefundAdmissionDeposit`, `ReadInpatientChart` (text column, no schema change). `accounting.patient_account_entries` is now filled by the deposit events.

## Inpatient clinical chart (task 18, schema `inpatient`)

Built by the `InpatientClinicalRecords` migration of `InpatientDbContext`. Every table is sync-tracked and derives from BaseEntity. "Clinical record" tables share `TenantId`, `AdmissionId` FK, `PatientId`, `AuthorUserId`, `AuthorRole`, `DeviceId`, `RecordedOnDeviceAtUtc`, `CorrectsRecordId` (indexed), `CorrectionKind` (`EnteredInError`, `Amended`), `CorrectionReason`, and the trigger `inpatient.erp_clinical_append_only()` refuses `UPDATE` and `DELETE` on them. The planned diagram below shows the intended relationships; the built tables differ as listed here.

| Table | Built columns and constraints |
|---|---|
| `admissions` | gains `EarlyWarningExclusionReason` (text, null = scored) |
| `vital_signs` (clinical record) | `RespirationRate`, `SpO2`, `SpO2Scale`, `OnOxygen`, `OxygenFlowLitresPerMinute`, `OxygenDevice`, `SystolicPressure`, `DiastolicPressure`, `Pulse`, `Consciousness`, `TemperatureCelsius`, `PainScore`, `BloodGlucose`, `WeightKg`, `TakenAtUtc`, `EarlyWarningScore`, `EarlyWarningBand`, `AnySingleParameterThree`, `ScoringScheme`, `PolicyVersion`, `NotScoredReason`; index (`AdmissionId`, `TakenAtUtc`) |
| `early_warning_alerts` (xmin) | `TenantId`, `AdmissionId` FK, `PatientId`, `WardId`, `VitalSignsRecordId` FK, `Band`, `Score`, `OpenedAtUtc`, `AcknowledgedAtUtc`, `AcknowledgedByUserId`, `ResponseNote` |
| `medication_orders` (xmin) | `TenantId`, `AdmissionId` FK, `PatientId`, `DrugName`, `DrugCatalogCode`, `DoseAmount`, `DoseUnit`, `Route`, `ScheduleType`, `TimesOfDayCsv`, `IntervalHours`, `PrnMinIntervalMinutes`, `PrnMaxDosesPer24Hours`, `StartAtUtc`, `EndAtUtc`, `Instructions`, `IsHighAlert`, `IsTimeCritical`, `PriceListCode`, `ReplacesOrderId`, `OrderedByUserId`, `Status` (`Active`, `Discontinued`), `DiscontinuedAtUtc`, `DiscontinuedByUserId`, `DiscontinueReason` |
| `medication_administrations` (clinical record) | `MedicationOrderId` FK, `DoseId` (deterministic, indexed), `ScheduledForUtc`, `Outcome`, `OutcomeReason`, `AmountGiven`, `Unit`, `Route`, `Site`, `AdministeredAtUtc`, `PatientIdScanned`, `MedicationScanned`, `WitnessUserId`, `RecordedOffline`, `PossibleDuplicate`, `DuplicateAcknowledged`, `DuplicateReason` |
| `medication_safety_flags` (xmin) | `TenantId`, `AdmissionId` FK, `PatientId`, `MedicationOrderId`, `AdministrationId` FK, `Kind` (violation codes), `RaisedAtUtc`, `ReviewedAtUtc`, `ReviewedByUserId`, `ReviewOutcome` |
| `clinical_notes` (clinical record) | `Kind` (`Nursing`, `DoctorProgress`), `Text` |
| `procedure_records` (clinical record) | `ServiceCode`, `PerformedByUserId`, `PerformedAtUtc`, `Notes` |
| `consumable_usages` (clinical record) | `ServiceCode`, `Quantity`, `ProcedureRecordId` FK, `UsedAtUtc` |
| `ward_tasks` (xmin) | `TenantId`, `AdmissionId` FK, `PatientId`, `WardId`, `Title`, `Details`, `DueAtUtc`, `ShiftCode`, `CreatedByUserId`, `Status` (`Open`, `Done`, `Cancelled`), `CompletedAtUtc`, `CompletedByUserId`, `CancelledAtUtc`, `CancelledByUserId`, `CancelReason` |
| `handover_sessions` (xmin) | `TenantId`, `BranchId`, `WardId` FK, `ShiftDate`, `ShiftCode`, `OutgoingNurseUserId`, `ReceivingNurseUserId`, `Status` (`Draft`, `Given`, `Acknowledged`), `GivenAtUtc`, `AcknowledgedAtUtc`, `AcknowledgmentNote` |
| `handover_entries` | `HandoverSessionId` FK (cascade), `AdmissionId` FK, `PatientId`, `Situation`, `Background`, `Assessment`, `Recommendation`, `CreatedAt` (not sync-tracked; replaced while the session is `Draft`) |

Not built from the planned diagram: `early_warning_policies`, `medication_doses` (doses are derived), `downtime` tables. `core.audit_logs.ActionType` gains `RecordVitalSigns`, `CorrectVitalSigns`, `AcknowledgeEarlyWarningAlert`, `ChangeEarlyWarningExclusion`, `CreateMedicationOrder`, `DiscontinueMedicationOrder`, `RecordMedicationAdministration`, `CorrectMedicationAdministration`, `ReviewMedicationSafetyFlag`, `WriteClinicalNote`, `CorrectClinicalNote`, `RecordInpatientProcedure`, `CorrectInpatientProcedure`, `RecordConsumableUsage`, `CorrectConsumableUsage`, `CreateWardTask`, `CompleteWardTask`, `CancelWardTask`, `StartHandover`, `EditHandover`, `GiveHandover`, `AcknowledgeHandover` (text column, no schema change).

## Planned tables (Phase 4 design, not built)

Status: design from task 08-design-phase4. Every Phase 4 table, task 15 included, is built and shown in the diagrams above. Behavior is described in `docs/Architecture.md` sections 1 to 8.

> Planned column changes on existing tables:
> - `core.stored_files` (task 10): gains `PurgeAfterUtc`, and `Purged` is added to its status values. (Task 10 built hidden-document purging with `HiddenAtUtc` instead; see the task 10 report.)
> - `core.users.PreferredLocale` (task 13) is built and shown in the section "Registered devices, branch sessions and notification channels".

## Planned tables (Inpatient and price lists design, task 16, not built)

Status: design from task 16-design-inpatient; the `accounting` tables of slice 19 are built (section above), the inpatient core tables of slice 17 are built except `ward_shift_assignments` (section "Inpatient core (task 17, schema `inpatient`)" above lists the built columns), and the clinical tables of slice 18 are built in part (section "Inpatient clinical chart (task 18, schema `inpatient`)" above lists the built tables and columns). Slices: 19 (schema `accounting`, built), 17 (schema `inpatient`, operational), 18 (schema `inpatient`, clinical). Behavior: `docs/Architecture.md` section 10. Tables marked BaseEntity carry `CreatedAt`, `UpdatedAt`, `DeletedAt`, `IsDeleted`; tables marked "sync" carry `SyncTxId` and `SyncSeq` with the `inpatient.erp_sync_track()` trigger; tables marked "append-only" have a trigger that refuses `UPDATE` and `DELETE` of content columns. Every module schema also gets `outbox_messages` and `inbox_messages`.

### Inpatient core (task 17, schema `inpatient`)

```mermaid
erDiagram
    ROOM_TYPES ||--o{ ROOMS : "classifies"
    WARDS ||--o{ ROOMS : "contains"
    ROOMS ||--o{ BEDS : "contains"
    BEDS ||--o{ BED_STATUS_HISTORY : "status changes"
    ADMISSION_REQUESTS ||--o| ADMISSIONS : "becomes"
    BEDS ||--o| ADMISSION_REQUESTS : "reserved for"
    ADMISSIONS ||--|{ BED_STAYS : "occupies"
    BEDS ||--o{ BED_STAYS : "hosted"
    ADMISSIONS ||--|{ ADMISSION_CARE_TEAM : "care team"
    ADMISSIONS ||--|{ ADMISSION_HISTORY : "lifecycle"
    ADMISSIONS ||--o| DISCHARGE_SUMMARIES : "summary"
    ADMISSIONS ||--o{ STAY_CHARGE_DAYS : "census days"
    ADMISSIONS ||--o{ ADMISSION_DEPOSITS : "deposits"
    ADMISSIONS ||--o{ ADMISSION_DEPOSIT_REFUNDS : "refunds"
    WARDS ||--o{ WARD_SHIFT_ASSIGNMENTS : "nurses per shift"

    ROOM_TYPES {
        uuid Id PK "BaseEntity, sync"
        uuid TenantId
        varchar Code "Unique per tenant; price list code of the stay"
        varchar Name
        numeric ElectiveDepositAmount "Optional; required at elective admission when the tenant turned the rule on"
        boolean IsActive
    }
    WARDS {
        uuid Id PK "BaseEntity, sync"
        uuid TenantId
        uuid BranchId "HospitalCenter id through IBranchDirectory"
        varchar Code "Unique per branch"
        varchar Name
        varchar WardType "General, Surgical, Medical, Pediatric, Maternity, IntensiveCare, Isolation, Emergency, Other"
        varchar GenderPolicy "Mixed, Male, Female"
        boolean IsActive
    }
    ROOMS {
        uuid Id PK "BaseEntity, sync"
        uuid WardId FK
        uuid RoomTypeId FK
        varchar Code "Unique per ward"
        boolean IsActive
    }
    BEDS {
        uuid Id PK "BaseEntity, sync, xmin"
        uuid RoomId FK
        uuid TenantId "Denormalized for the guard"
        varchar Label "Unique per room"
        varchar Status "Available, Reserved, Occupied, Cleaning, OutOfService"
        timestamptz StatusChangedAtUtc
        uuid ReservedForRequestId
        timestamptz ReservedUntilUtc
        uuid CurrentAdmissionId
        boolean IsActive
    }
    BED_STATUS_HISTORY {
        uuid Id PK
        uuid BedId FK
        varchar FromStatus
        varchar ToStatus
        varchar Reason
        uuid ChangedByUserId "System actor for jobs"
        timestamptz ChangedAtUtc
    }
    ADMISSION_REQUESTS {
        uuid Id PK "BaseEntity, sync, xmin; client id"
        uuid TenantId
        uuid BranchId
        uuid PatientId
        varchar SourceType "OutpatientBooking, Direct"
        uuid SourceBookingId
        uuid RequestedByUserId
        varchar RequestedByRole
        uuid AttendingDoctorUserId
        varchar AdmissionType "Elective, Emergency"
        varchar RequestedWardType
        uuid RequestedRoomTypeId
        date ExpectedAdmissionDate
        int ExpectedLengthOfStayDays
        uuid PayerId "Accounting payer, optional"
        text ClinicalReason "Doctor only; returned to Doctor and Nurse only"
        varchar ProvisionalDiagnosisCode "ICD-10"
        varchar Status "Pending, BedReserved, Admitted, Cancelled, Expired"
        uuid ReservedBedId
        timestamptz ExpiresAtUtc
        varchar CancelReason
    }
    ADMISSIONS {
        uuid Id PK "BaseEntity, sync, xmin; client id"
        uuid TenantId
        uuid BranchId
        uuid PatientId
        uuid AdmissionRequestId
        uuid SourceBookingId
        varchar AdmissionNumber "A-00000001, per branch"
        uuid AttendingDoctorUserId
        uuid CurrentBedId
        uuid CurrentWardId
        uuid PayerId
        varchar AdmissionType "Elective, Emergency"
        varchar Status "Admitted, DischargeOrdered, Discharged, Cancelled"
        timestamptz AdmittedAtUtc
        uuid AdmittedByUserId
        date ExpectedDischargeDate
        varchar SpO2Scale "Scale1, Scale2 (doctor)"
        boolean EarlyWarningExcluded
        varchar EarlyWarningExclusionReason
        varchar DischargeType "Routine, TransferToOtherFacility, AgainstMedicalAdvice, Death"
        timestamptz DischargeOrderedAtUtc
        uuid DischargeOrderedByUserId
        timestamptz DischargedAtUtc
        uuid DischargedByUserId
        boolean SummaryPending
        varchar CancelReason
    }
    BED_STAYS {
        uuid Id PK "sync"
        uuid AdmissionId FK
        uuid BedId FK
        uuid WardId
        varchar RoomTypeCode "Snapshot for census pricing"
        timestamptz StartedAtUtc
        timestamptz EndedAtUtc "Partial unique (BedId) where null"
        varchar EndReason "Transfer, Discharge, Cancelled"
        varchar TransferReason
    }
    ADMISSION_CARE_TEAM {
        uuid Id PK "sync; client id"
        uuid AdmissionId FK
        uuid UserId
        varchar Role "Attending, Consulting, PrimaryNurse"
        timestamptz AddedAtUtc
        uuid AddedByUserId
        timestamptz RemovedAtUtc "Partial unique (AdmissionId, UserId) where null"
    }
    ADMISSION_HISTORY {
        uuid Id PK "Immutable"
        uuid AdmissionId FK
        varchar Action "Admitted, Transferred, AttendingChanged, DischargeOrdered, DischargeWithdrawn, Discharged, Cancelled"
        uuid ActorUserId "System for jobs"
        varchar ActorRole
        uuid FromBedId
        uuid ToBedId
        varchar Reason
        timestamptz OccurredAtUtc
    }
    DISCHARGE_SUMMARIES {
        uuid Id PK "BaseEntity, sync; new version per change"
        uuid AdmissionId FK
        int Version
        varchar PrimaryDiagnosisCode "ICD-10"
        jsonb SecondaryDiagnosisCodes
        text Summary
        jsonb DischargeMedications
        text FollowUpInstructions
        uuid AuthorDoctorUserId
    }
    STAY_CHARGE_DAYS {
        uuid Id PK "ChargeItemId of the stay item"
        uuid AdmissionId FK "Unique (AdmissionId, StayDate)"
        date StayDate "Local census day"
        varchar RoomTypeCode
        uuid BedId
        timestamptz CensusAtUtc
        boolean IsMinimumDay
    }
    ADMISSION_DEPOSITS {
        uuid Id PK "sync, append-only; client id"
        uuid AdmissionId FK
        uuid TenantId
        uuid BranchId
        numeric Amount
        varchar Currency
        varchar Method "Cash, Card, POS, BankTransfer"
        varchar ReceiptNumber "DEP-00000001, gapless per branch"
        bigint ReceiptSequence "Unique (BranchId, ReceiptSequence)"
        varchar ProvisionalReceiptReference
        uuid CashDrawerShiftId "HospitalBookings shift, through ICashDrawerDirectory"
        uuid ReceivedByUserId
        timestamptz ReceivedAtUtc
    }
    ADMISSION_DEPOSIT_REFUNDS {
        uuid Id PK "sync, append-only; client id"
        uuid AdmissionId FK
        numeric Amount
        varchar Method
        varchar Reason
        uuid CashDrawerShiftId
        uuid RefundedByUserId
        timestamptz RefundedAtUtc
    }
    WARD_SHIFT_ASSIGNMENTS {
        uuid Id PK "sync; client id"
        uuid TenantId
        uuid WardId FK
        uuid NurseUserId
        date ShiftDate "Local"
        varchar ShiftCode "Unique (WardId, NurseUserId, ShiftDate, ShiftCode) where not removed"
        timestamptz StartsAtUtc
        timestamptz EndsAtUtc
        boolean IsInCharge
        uuid AssignedByUserId
        timestamptz RemovedAtUtc
    }
```

> Also in task 17: `inpatient.inpatient_settings` (one row per tenant: `ShiftsJson`, `CensusLocalTime`, `MinimumChargedDays`, `RequireElectiveDeposit`), `inpatient.admission_counters` and `inpatient.deposit_receipt_counters` (last number per branch), and the partial unique index `admissions (TenantId, PatientId) WHERE "Status" IN ('Admitted','DischargeOrdered')`. `core.audit_logs.ActionType` gains `AdmitPatient`, `TransferPatient`, `CancelAdmission`, `DischargePatient`, `OverrideWardGenderPolicy`, `ChangeAttendingDoctor`, `ChangeBedStatus`, `RecordAdmissionDeposit`, `RefundAdmissionDeposit`, `AssignWardShift`, `ChangeInpatientSettings`, `ReadInpatientChart`, `SyncInpatientChart` (text column, no schema change).

### Inpatient clinical records (task 18, schema `inpatient`)

Every table below is sync-tracked and append-only, carries a client-generated id, `RecordedOnDeviceAtUtc`, `RecordedByUserId`, `RecordedByRole`, `DeviceId`, and for corrections `CorrectsRecordId` and `CorrectionReason` (`EnteredInError`, `Amended`). The exceptions are noted.

```mermaid
erDiagram
    ADMISSIONS ||--o{ VITAL_SIGNS : "vitals"
    VITAL_SIGNS ||--o| EARLY_WARNING_ALERTS : "escalates"
    EARLY_WARNING_POLICIES ||--o{ VITAL_SIGNS : "scored with"
    ADMISSIONS ||--o{ MEDICATION_ORDERS : "orders"
    MEDICATION_ORDERS ||--o{ MEDICATION_DOSES : "scheduled doses"
    MEDICATION_ORDERS ||--o{ MEDICATION_ADMINISTRATIONS : "administrations"
    MEDICATION_DOSES ||--o{ MEDICATION_ADMINISTRATIONS : "for dose"
    MEDICATION_ADMINISTRATIONS ||--o| MEDICATION_SAFETY_FLAGS : "possible duplicate"
    ADMISSIONS ||--o{ PROCEDURE_RECORDS : "procedures"
    ADMISSIONS ||--o{ CONSUMABLE_USAGES : "consumables"
    ADMISSIONS ||--o{ CLINICAL_NOTES : "notes"
    ADMISSIONS ||--o{ WARD_TASKS : "tasks"
    HANDOVER_SESSIONS ||--|{ HANDOVER_ENTRIES : "per patient"
    ADMISSIONS ||--o{ HANDOVER_ENTRIES : "handed over"

    EARLY_WARNING_POLICIES {
        uuid Id PK "Versioned; new row per change"
        uuid TenantId
        int Version
        varchar Scheme "NEWS2"
        jsonb ParameterBands "Defaults: NEWS2 (RCP 2017)"
        jsonb RiskBands "Low, LowMedium, Medium, High thresholds and vitals intervals"
        varchar ReviewedByName "Clinical sign-off"
        timestamptz ReviewedAtUtc
        boolean IsCurrent "Partial unique (TenantId) where true"
    }
    VITAL_SIGNS {
        uuid Id PK
        uuid AdmissionId FK
        int RespirationRate
        int SpO2
        varchar SpO2Scale
        boolean OnOxygen
        numeric OxygenFlowLitresPerMinute
        varchar OxygenDevice
        int SystolicPressure
        int DiastolicPressure
        int Pulse
        varchar Consciousness "Alert, NewConfusion, Voice, Pain, Unresponsive"
        numeric TemperatureCelsius
        int PainScore
        numeric BloodGlucose
        numeric WeightKg
        timestamptz MeasuredAtUtc "Device time"
        boolean ScoringApplicable
        int EarlyWarningScore
        varchar RiskBand
        boolean SingleParameterRed
        uuid PolicyId FK
    }
    EARLY_WARNING_ALERTS {
        uuid Id PK "Mutable only by acknowledgment"
        uuid AdmissionId FK
        uuid VitalSignsId FK
        varchar RiskBand
        timestamptz OpenedAtUtc
        timestamptz AcknowledgedAtUtc
        uuid AcknowledgedByUserId
        text ResponseNote
    }
    MEDICATION_ORDERS {
        uuid Id PK "Only Status and discontinuation columns change"
        uuid AdmissionId FK
        varchar DrugName "Free text until a licensed catalog"
        varchar DrugCatalogCode "Reserved"
        numeric DoseAmount
        varchar DoseUnit
        varchar Route "Oral, Intravenous, Intramuscular, Subcutaneous, Topical, Inhaled, Rectal, Sublingual, Other"
        varchar ScheduleType "Scheduled, Prn, Once"
        jsonb ScheduleTimes "Local times of day"
        int IntervalHours
        int PrnMinIntervalMinutes
        int PrnMaxDosesPer24h
        timestamptz StartsAtUtc
        timestamptz EndsAtUtc
        text Instructions
        boolean IsHighAlert
        boolean IsTimeCritical
        varchar PriceListCode "InpatientMedication, optional"
        uuid ReplacesOrderId
        varchar Status "Active, Discontinued, Completed"
        uuid OrderedByUserId
        timestamptz DiscontinuedAtUtc
        uuid DiscontinuedByUserId "System at discharge"
        varchar DiscontinueReason
    }
    MEDICATION_DOSES {
        uuid Id PK "Deterministic from (OrderId, ScheduledAtUtc); generated, not append-only"
        uuid OrderId FK
        uuid AdmissionId
        timestamptz ScheduledAtUtc "Unique (OrderId, ScheduledAtUtc)"
        timestamptz OverdueNotifiedAtUtc
        boolean IsCancelled "Order discontinued before the dose"
    }
    MEDICATION_ADMINISTRATIONS {
        uuid Id PK
        uuid OrderId FK
        uuid DoseId FK "Null for Prn and Once"
        uuid AdmissionId
        varchar Outcome "Given, Held, Refused, NotAvailable"
        varchar OutcomeReason
        numeric AmountGiven
        varchar Unit
        varchar Route
        varchar Site
        timestamptz AdministeredAtUtc "Device time"
        boolean PatientIdScanned
        boolean MedicationScanned
        uuid WitnessUserId "High-alert orders"
        boolean RecordedOffline
        boolean PossibleDuplicate
        boolean DuplicateAcknowledged
    }
    MEDICATION_SAFETY_FLAGS {
        uuid Id PK "Mutable only by review"
        uuid AdministrationId FK
        uuid AdmissionId
        varchar Kind "DuplicateDose, PrnInterval, PrnMaxDoses"
        timestamptz RaisedAtUtc
        timestamptz ReviewedAtUtc
        uuid ReviewedByUserId
        text ReviewOutcome
    }
    PROCEDURE_RECORDS {
        uuid Id PK
        uuid AdmissionId FK
        varchar ServiceCode "BillableService InpatientProcedure"
        varchar ServiceName "Snapshot"
        uuid PerformedByUserId
        timestamptz PerformedAtUtc
        text Notes
    }
    CONSUMABLE_USAGES {
        uuid Id PK
        uuid AdmissionId FK
        uuid ProcedureRecordId
        varchar ServiceCode "BillableService Consumable"
        numeric Quantity
        timestamptz UsedAtUtc
    }
    CLINICAL_NOTES {
        uuid Id PK
        uuid AdmissionId FK
        varchar NoteType "Nursing, DoctorProgress"
        text Text
    }
    WARD_TASKS {
        uuid Id PK "Mutable: Status, completion and cancellation only"
        uuid AdmissionId FK
        varchar Title
        text Details
        timestamptz DueAtUtc
        varchar ShiftCode
        varchar Status "Open, Done, Cancelled"
        uuid CompletedByUserId
        timestamptz CompletedAtUtc
        varchar CancelReason
    }
    HANDOVER_SESSIONS {
        uuid Id PK "Frozen once acknowledged"
        uuid WardId
        date ShiftDate
        varchar FromShiftCode
        varchar ToShiftCode
        uuid GivenByUserId
        uuid ReceivingNurseUserId
        varchar Status "Draft, Given, Acknowledged"
        timestamptz GivenAtUtc
        timestamptz AcknowledgedAtUtc
    }
    HANDOVER_ENTRIES {
        uuid Id PK
        uuid SessionId FK
        uuid AdmissionId FK
        jsonb GeneratedSnapshot "Vitals, score, alerts, orders, doses, tasks at generation"
        text Situation
        text Background
        text Assessment
        text Recommendation
    }
```

> Also in task 18: `core.audit_logs.ActionType` gains `RecordVitals`, `CorrectClinicalRecord`, `OrderMedication`, `DiscontinueMedication`, `AdministerMedication`, `ReviewMedicationSafetyFlag`, `AcknowledgeEarlyWarning`, `ChangeEarlyWarningPolicy`, `RecordProcedure`, `RecordConsumable`, `WriteClinicalNote`, `GiveHandover`, `AcknowledgeHandover`, `PrintInpatientDowntimeReport`.

### Price lists and charge items (task 19): built

Built in task 19 and shown in the section "Price lists and charge items (task 19, schema `accounting`)" above (with the extra table `charge_item_voids`). Task 17 adds the writer of `accounting.patient_account_entries` (deposit events); the table already exists.

## Planned tables (Pharmacy marketplace design, task 20, not built)

Design for `Erp.Modules.PharmacyMarketplace`, schema `pharmacy_marketplace` (`docs/Architecture.md` section 11). Every table has the `BaseEntity` columns (`Id`, `CreatedAtUtc`, `UpdatedAtUtc`, `IsDeleted`) unless noted; state tables carry an `xmin` concurrency token. Own `outbox_messages` and `inbox_messages` tables like the other modules. Files stay in `core.stored_files`; these tables hold their ids only.

### Partners, branches, staff, documents and catalog (task 21)

```mermaid
erDiagram
    pharmacy_partners ||--o{ pharmacy_branches : has
    pharmacy_partners ||--o{ pharmacy_staff : employs
    pharmacy_partners ||--o{ pharmacy_documents : uploads
    pharmacy_branches ||--o{ pharmacy_documents : "branch-level documents"
    pharmacy_partners ||--o{ pharmacy_commission_rates : "rate history"
    pharmacy_partners ||--o{ pharmacy_status_history : "state changes"
    pharmacy_branches ||--o{ pharmacy_branch_hours : opens
    pharmacy_branches ||--o{ pharmacy_offers : sells
    pharmacy_partners ||--o{ pharmacy_products : owns
    pharmacy_products ||--o{ pharmacy_offers : "offered as"
    drug_catalog_items ||--o{ pharmacy_offers : "offered as"
    drug_catalog_items ||--o{ drug_catalog_prices : "price history"
    drug_catalog_versions ||--o{ drug_catalog_import_rows : stages
    drug_catalog_versions ||--o{ drug_catalog_prices : "set by"

    pharmacy_partners {
        uuid Id PK "equals the Core tenant id (TenantType.Pharmacy)"
        varchar LegalName
        varchar TradeName
        varchar CommercialRegistrationNumber
        varchar TaxNumber
        varchar ContactPhone
        varchar ContactEmail
        varchar Status "PendingDocuments, UnderReview, Active, Rejected, Suspended, DocumentsExpired"
        varchar StatusReason
        timestamptz StatusChangedAtUtc
        uuid StatusChangedByUserId "null for System"
        timestamptz VerifiedAtUtc
        boolean AcceptsCash "default true"
        decimal CashDebtLimit "default PharmacyMarketplace:DefaultCashDebtLimit"
        uint xmin
    }
    pharmacy_status_history {
        uuid Id PK
        uuid PartnerId FK
        varchar FromStatus
        varchar ToStatus
        varchar Reason
        uuid ActorUserId "null for System"
        timestamptz ChangedAtUtc
    }
    pharmacy_branches {
        uuid Id PK
        uuid PartnerId FK
        varchar Name
        varchar AddressLine
        varchar City
        varchar Area
        double Latitude
        double Longitude
        varchar Phone
        decimal DeliveryRadiusKm "0 = pickup only"
        decimal DeliveryFee
        decimal MinimumOrderAmount
        int EstimatedDeliveryMinutes
        boolean PickupAllowed
        boolean IsVerified "set when branch documents are approved, cleared on expiry"
        boolean IsActive
        uint xmin
    }
    pharmacy_branch_hours {
        uuid Id PK
        uuid BranchId FK
        int DayOfWeek
        time OpensAt "local time"
        time ClosesAt "local time; several ranges a day allowed"
    }
    pharmacy_staff {
        uuid Id PK
        uuid PartnerId FK
        uuid UserId "Core user, unique"
        varchar Role "PharmacyOwner, PharmacyPharmacist, PharmacyAssistant"
        varchar SyndicateNumber "required for PharmacyPharmacist"
        boolean IsActive
    }
    pharmacy_documents {
        uuid Id PK
        uuid PartnerId FK
        uuid BranchId FK "null for partner-level types"
        varchar DocumentType "CommercialRegistration, TaxCard, EdaPharmacyLicense, PharmacistInChargeSyndicateCard"
        varchar DocumentNumber
        date IssuedOn
        date ExpiresOn
        uuid FileId "core.stored_files, scope PharmacyDocuments"
        varchar ReviewStatus "Pending, Approved, Rejected"
        varchar ReviewReason
        uuid ReviewedByUserId
        timestamptz ReviewedAtUtc
        int RemindersSentMask "30, 7, 1 day thresholds"
        uint xmin
    }
    pharmacy_commission_rates {
        uuid Id PK
        uuid PartnerId FK
        decimal Percent
        timestamptz EffectiveFromUtc
        varchar Reason
        uuid SetByUserId
    }
    drug_catalog_versions {
        uuid Id PK
        varchar SourceName
        varchar SourceVersionLabel
        date EffectiveDate
        varchar Status "Staged, Published, Discarded, Superseded"
        boolean IsDevelopmentData
        int NewCount
        int ChangedCount
        int PriceChangedCount
        int WithdrawnCount
        int InvalidCount
        uuid StartedByUserId
        timestamptz PublishedAtUtc
        uuid PublishedByUserId
    }
    drug_catalog_import_rows {
        uuid Id PK
        uuid VersionId FK
        varchar RegistrationNumber
        varchar Outcome "New, Changed, PriceChanged, Unchanged, Withdrawn, Invalid"
        varchar InvalidReason
        jsonb Record "validated source record"
        uuid CatalogItemId "existing item, null for New"
    }
    drug_catalog_items {
        uuid Id PK
        varchar RegistrationNumber "unique"
        varchar TradeName
        varchar TradeNameNormalized "indexed"
        varchar ActiveIngredients
        varchar ActiveIngredientsNormalized "indexed"
        varchar Strength
        varchar DosageForm
        varchar PackSize
        varchar Manufacturer
        boolean IsPrescriptionOnly
        boolean IsControlled
        varchar ControlledSchedule
        boolean IsColdChain
        decimal OfficialPrice "null when not regulated"
        varchar Status "Active, Withdrawn"
        boolean IsDevelopmentData
        uuid LastVersionId FK
        uint xmin
    }
    drug_catalog_prices {
        uuid Id PK
        uuid CatalogItemId FK
        decimal OfficialPrice
        timestamptz EffectiveFromUtc
        uuid VersionId FK
    }
    pharmacy_products {
        uuid Id PK
        uuid PartnerId FK
        varchar Category "SkinCare, Cosmetics, Supplements, BabyCare, MedicalDevices, MedicalSupplies, PersonalCare, Other"
        varchar Name
        varchar NameNormalized
        text Description
        uuid PhotoFileId "scope PharmacyProducts"
        boolean IsHiddenByPlatform
        varchar HiddenReason
        boolean IsActive
    }
    pharmacy_offers {
        uuid Id PK
        uuid BranchId FK
        varchar Kind "CatalogItem, Product"
        uuid CatalogItemId FK "set for CatalogItem"
        uuid ProductId FK "set for Product"
        decimal Price
        boolean InStock
        int Quantity "optional"
        boolean IsActive
        boolean RepricedByCatalog "capped to a lowered official price"
        uint xmin
    }
```

Indexes and constraints (task 21):
- `pharmacy_staff (UserId)` unique; `pharmacy_documents (PartnerId, DocumentType, BranchId, ReviewStatus)`; `pharmacy_documents (ExpiresOn)` where `ReviewStatus = 'Approved'` (expiry job).
- `pharmacy_branches (Latitude, Longitude)` btree for the bounding-box prefilter; `pharmacy_branches (PartnerId)`.
- `pharmacy_commission_rates (PartnerId, EffectiveFromUtc)` unique.
- `drug_catalog_items (RegistrationNumber)` unique; `(TradeNameNormalized)` and `(ActiveIngredientsNormalized)` with `text_pattern_ops` for prefix search; `drug_catalog_prices (CatalogItemId, EffectiveFromUtc)`.
- `drug_catalog_versions`: partial unique index on `Status` where `Status = 'Staged'` (one import at a time, plus the advisory lock).
- `pharmacy_offers (BranchId, CatalogItemId)` unique where `Kind = 'CatalogItem'`; `(BranchId, ProductId)` unique where `Kind = 'Product'`; `(CatalogItemId) INCLUDE (BranchId, Price, InStock)` where active, for search.
- Check constraints: `pharmacy_offers.Price > 0`; exactly one of `CatalogItemId` and `ProductId` set by `Kind`.

### Orders, payments, ledger and payouts (task 22)

```mermaid
erDiagram
    pharmacy_orders ||--o{ pharmacy_order_lines : contains
    pharmacy_orders ||--o{ pharmacy_order_routings : "offered to"
    pharmacy_orders ||--o{ pharmacy_order_history : "state changes"
    pharmacy_orders ||--o| pharmacy_order_payments : "card payment"
    pharmacy_order_lines ||--o| pharmacy_prescription_fills : fills
    pharmacy_partners ||--o{ pharmacy_ledger_entries : "money"
    pharmacy_partners ||--o{ pharmacy_payouts : receives
    pharmacy_partners ||--o| pharmacy_payout_accounts : "paid to"
    pharmacy_partners ||--o{ pharmacy_statements : "weekly"
    pharmacy_partners ||--o{ pharmacy_payout_holds : "held by owner"

    pharmacy_orders {
        uuid Id PK
        varchar OrderNumber "PH-yyyy-nnnnnn, unique, null while Draft"
        uuid PatientId "Core patient (the child for a dependent)"
        uuid RequestedByUserId "patient or guardian"
        varchar Source "Prescription, PrescriptionPhoto, Products"
        varchar PrescriptionSourceModule "HospitalBookings or Consultations"
        uuid PrescriptionId
        uuid PrescriptionPhotoFileId "scope PharmacyOrder"
        varchar PrescriptionPhotoSha256 "from the media worker"
        varchar Status "Draft ... see Architecture 11.5"
        uuid CurrentRoutingId FK
        uuid PartnerId "set at submission"
        uuid BranchId "set at submission"
        varchar Fulfillment "Delivery, Pickup"
        varchar RecipientName
        varchar RecipientPhone
        varchar DeliveryAddress
        varchar DeliveryArea
        double DeliveryLatitude
        double DeliveryLongitude
        varchar DeliveryNote
        varchar PaymentMethod "Cash, Card"
        decimal ItemsTotal "frozen at acceptance"
        decimal DeliveryFee "frozen at acceptance"
        decimal Total
        decimal CommissionPercent "frozen at acceptance"
        decimal CommissionAmount
        uuid AcceptedByUserId "pharmacist"
        timestamptz AcceptedAtUtc
        timestamptz ResponseDueAtUtc
        timestamptz SubstitutionDueAtUtc
        timestamptz PaymentDueAtUtc
        timestamptz CompletedAtUtc
        boolean OriginalPrescriptionSeen "recorded on delivery"
        varchar CancelReason
        uuid ClientId "idempotent creation"
        uint xmin
    }
    pharmacy_order_lines {
        uuid Id PK
        uuid OrderId FK
        varchar Kind "CatalogItem, Product, ToBeConfirmed"
        varchar RequestedText "prescription item name and dosage, or photo marker"
        uuid PrescriptionItemId "source item, null otherwise"
        uuid CatalogItemId
        uuid ProductId
        int Quantity
        decimal UnitPrice
        varchar LineStatus "Requested, Confirmed, SubstitutionProposed, Removed, Unavailable"
        uuid SubstitutesLineId "proposed replacement of another line"
        varchar ChangeReason
        boolean IsColdChain
    }
    pharmacy_order_routings {
        uuid Id PK
        uuid OrderId FK
        uuid PartnerId
        uuid BranchId
        int Attempt
        timestamptz ConsentedAtUtc
        varchar ConsentTextVersion "PharmacyOrderingTerms version accepted"
        varchar Outcome "Open, Accepted, Rejected, Expired, Declined, Cancelled"
        varchar RejectReasonCode
        varchar RejectReasonText
        timestamptz ClosedAtUtc
    }
    pharmacy_order_history {
        uuid Id PK
        uuid OrderId FK
        varchar FromStatus
        varchar ToStatus
        uuid ActorUserId "null for System"
        varchar ActorRole
        varchar Note
        timestamptz OccurredAtUtc
    }
    pharmacy_prescription_fills {
        uuid Id PK
        uuid OrderLineId FK
        varchar SourceModule
        uuid PrescriptionItemId
        int Quantity
        timestamptz FilledAtUtc
        timestamptz ReleasedAtUtc "set when the order is cancelled or fails"
    }
    pharmacy_order_payments {
        uuid Id PK
        uuid OrderId FK "unique"
        decimal Amount
        varchar Currency
        varchar GatewayProvider
        varchar GatewayTransactionId
        varchar Status "Pending, Paid, Refunding, Refunded, RequiresManualReview"
        varchar RefundReferenceId
        timestamptz PaidAtUtc
        timestamptz RefundedAtUtc
        uint xmin
    }
    pharmacy_ledger_entries {
        uuid Id PK
        uuid PartnerId FK
        varchar EntryType "CardSale, CardCommission, CashCommission, RefundReversal, CommissionReversal, Payout, PayoutReturned, DebtSettlement, Adjustment"
        decimal Amount "signed: + platform owes pharmacy"
        varchar State "Pending, Available"
        timestamptz AvailableAtUtc
        uuid OrderId
        uuid PayoutId
        varchar Reference "settlement transfer reference"
        varchar Reason
        uuid CreatedByUserId "null for System"
    }
    pharmacy_payout_accounts {
        uuid Id PK
        uuid PartnerId FK "unique"
        varchar Method "BankTransfer, Wallet"
        varchar HolderName
        varchar BankName
        varchar AccountNumberEncrypted "IFieldEncryptor"
        varchar KeyId
        varchar Last4
        timestamptz ChangedAtUtc
    }
    pharmacy_payouts {
        uuid Id PK
        uuid PartnerId FK
        date WeekStart
        decimal Amount
        varchar Status "Processing, Paid, Failed, RequiresManualReview"
        varchar GatewayPayoutId
        varchar FailureCode
        uuid ResolvedByUserId
        uint xmin
    }
    pharmacy_payout_holds {
        uuid Id PK
        uuid PartnerId FK
        varchar Reason
        timestamptz PlacedAtUtc
        timestamptz ReleasedAtUtc
    }
    pharmacy_statements {
        uuid Id PK
        uuid PartnerId FK
        date WeekStart
        decimal OpeningBalance
        int CashOrders
        int CardOrders
        decimal CardSales
        decimal CashSales
        decimal Commission
        decimal Refunds
        decimal Payouts
        decimal Settlements
        decimal Adjustments
        decimal ClosingBalance
        decimal CashDebtAtClose
    }
    pharmacy_payout_runs {
        date WeekStart PK
        timestamptz CompletedAtUtc
    }
    pharmacy_order_counters {
        int Year PK
        int LastNumber
    }
```

Indexes and constraints (task 22):
- `pharmacy_orders (OrderNumber)` unique; `(PatientId, CreatedAtUtc)`; `(RequestedByUserId, ClientId)` unique; `(BranchId, Status)` for the queue; partial `(ResponseDueAtUtc)` where `Status = 'AwaitingPharmacy'`, `(PaymentDueAtUtc)` where `Status = 'AwaitingPayment'` for the timer job; `(PrescriptionPhotoSha256)` where not null.
- `pharmacy_order_routings (OrderId, Attempt)` unique; partial unique `(OrderId)` where `Outcome = 'Open'`.
- `pharmacy_prescription_fills (SourceModule, PrescriptionItemId)` partial unique where `ReleasedAtUtc IS NULL`.
- `pharmacy_order_payments (OrderId)` unique.
- `pharmacy_ledger_entries`: unique `(OrderId, EntryType)` where `OrderId` not null; unique `(PayoutId, EntryType)` where `PayoutId` not null; `(PartnerId, State)`; database trigger refusing deletes and every update except `Pending` -> `Available` (shared `AppendOnlyTriggerSql`).
- `pharmacy_payouts (PartnerId, WeekStart)` unique; `pharmacy_statements (PartnerId, WeekStart)` unique; partial unique `pharmacy_payout_holds (PartnerId)` where `ReleasedAtUtc IS NULL`.
- Order history rows are never updated or deleted.

New `core.audit_logs.ActionType` values: task 21 `CreatePharmacyPartner`, `ChangePharmacyPartnerStatus`, `ReviewPharmacyDocument`, `ChangePharmacyCommissionRate`, `ChangePharmacyBranch`, `ChangePharmacyStaff`, `ImportDrugCatalog`, `PublishDrugCatalogVersion`, `HidePharmacyProduct`; task 22 `ReviewPharmacyOrder`, `ProposePharmacySubstitution`, `AcceptPharmacyOrder`, `RejectPharmacyOrder`, `CancelPharmacyOrder`, `ReadPharmacyPrescription`, `ChangePharmacyDebtLimit`, `RecordPharmacyDebtSettlement`, `AdjustPharmacyLedger`, `ChangePharmacyPayoutAccount`, `ResolvePharmacyPayout`, `ChangePharmacyPayoutHold`.

## Planned tables (Hospital pharmacy and inventory design, task 27, not built)

Design for `Erp.Modules.Pharmacy`, schema `pharmacy` (`docs/Architecture.md` section 12). Every table has the `BaseEntity` columns and `TenantId` unless noted; document tables carry an `xmin` token; own `outbox_messages` and `inbox_messages`. Quantities are `numeric(18,3)` in the item's base unit; money `numeric(18,2)`. Ids of other modules (`BranchId`, `WardId`, `PatientId`, `AdmissionId`, `BookingId`, `DrugCatalogItemId`) are stored, never joined.

```mermaid
erDiagram
    stores ||--o{ stock_balances : holds
    items ||--o{ item_units : "pack conversions"
    items ||--o{ batches : has
    items ||--o{ item_store_settings : "reorder per store"
    batches ||--o{ stock_balances : "per store"
    stores ||--o{ stock_ledger_entries : moves
    suppliers ||--o{ purchase_orders : receives
    purchase_orders ||--o{ purchase_order_lines : has
    purchase_orders ||--o{ goods_receipts : "received by"
    goods_receipts ||--o{ goods_receipt_lines : has
    suppliers ||--o{ supplier_returns : "returned to"
    stores ||--o{ transfers : "from or to"
    transfers ||--o{ transfer_lines : has
    stores ||--o{ ward_requisitions : "ward store"
    ward_requisitions ||--o{ ward_requisition_lines : has
    stores ||--o{ patient_issues : "issued from"
    stores ||--o{ stock_counts : counted
    stock_counts ||--o{ stock_count_lines : has
    stores ||--o{ stock_adjustments : adjusted
    stock_adjustments ||--o{ stock_adjustment_lines : has
    stores ||--o{ empty_returns : "returned to"
    stores ||--o{ controlled_register_entries : records
    stores ||--o{ controlled_discrepancies : opens

    stores {
        uuid Id PK
        uuid BranchId
        varchar Code
        varchar Name
        varchar StoreType "MainStore, Pharmacy, WardStore, DepartmentStore"
        uuid WardId "WardStore only; unique per tenant"
        uuid DepartmentId "optional"
        bool AllowsPatientIssue
        bool HoldsControlledDrugs
        bool IsActive
    }
    items {
        uuid Id PK
        varchar Code
        varchar Kind "Medicine, MedicalSupply"
        uuid DrugCatalogItemId "Medicine only"
        varchar Name "snapshot from catalog for medicines"
        varchar Strength
        varchar DosageForm
        varchar BaseUnit "Tablet, Ampoule, Vial, Ml, Piece, ..."
        bool IsControlled
        bool EmptyReturnRequired
        bool IsHighAlert
        bool IsColdChain
        bool IsBatchTracked
        varchar ChargeServiceCode "price list code, InpatientMedication or Consumable"
        numeric AverageCost
        bool IsActive
    }
    item_units {
        uuid Id PK
        uuid ItemId FK
        varchar UnitName "Box, Carton, Strip"
        int FactorToBase
        varchar Barcode
    }
    item_store_settings {
        uuid ItemId FK
        uuid StoreId FK
        numeric ReorderLevel
        numeric ReorderQuantity
        numeric ParLevel "ward stores"
    }
    batches {
        uuid Id PK
        uuid ItemId FK
        varchar BatchNumber
        date ExpiryDate
        date ManufactureDate
        numeric ReceiptUnitCost
        bool IsQuarantined
    }
    stock_balances {
        uuid StoreId PK
        uuid ItemId PK
        uuid BatchId PK
        numeric QuantityOnHand "never below 0 except StockShortfall rows"
        numeric QuantityReserved
        uint xmin
    }
    stock_ledger_entries {
        uuid Id PK
        uuid StoreId
        uuid ItemId
        uuid BatchId "null for a shortfall line"
        numeric Quantity "signed"
        numeric UnitCost
        varchar MovementType "Receipt, SupplierReturn, TransferOut, TransferIn, IssueToWard, IssueToPatient, PatientReturn, AdministrationDeduction, ConsumableDeduction, AdjustmentIn, AdjustmentOut, CountVariance, WriteOffExpired, WriteOffDamaged, Destruction, StockShortfall"
        varchar SourceType
        uuid SourceId
        uuid ReversesEntryId
        uuid ActorUserId "null for System"
        timestamptz OccurredAtUtc
        uuid ClientId
    }
    suppliers {
        uuid Id PK
        varchar Name
        varchar TaxNumber
        varchar CommercialRegistrationNumber
        varchar Phone
        bool IsActive
    }
    purchase_orders {
        uuid Id PK
        varchar Number "per tenant and year"
        uuid SupplierId FK
        uuid StoreId FK
        varchar Status "Draft, Approved, PartiallyReceived, Received, Cancelled"
        uuid ApprovedByUserId
        uint xmin
    }
    goods_receipts {
        uuid Id PK
        varchar Number
        uuid PurchaseOrderId "nullable"
        uuid SupplierId
        uuid StoreId
        varchar Status "Draft, Posted"
        varchar SupplierInvoiceNumber
    }
    goods_receipt_lines {
        uuid Id PK
        uuid ReceiptId FK
        uuid ItemId
        varchar BatchNumber
        date ExpiryDate
        numeric Quantity
        numeric FreeQuantity
        numeric UnitCost
        varchar ShortShelfLifeReason
    }
    transfers {
        uuid Id PK
        varchar Number
        uuid FromStoreId
        uuid ToStoreId
        varchar Status "Draft, Dispatched, Received, Cancelled"
        uint xmin
    }
    ward_requisitions {
        uuid Id PK
        varchar Number
        uuid WardStoreId
        uuid SupplyingStoreId
        varchar Status "Submitted, Approved, Dispatched, Received, Rejected"
        uuid ClientId
        uint xmin
    }
    ward_requisition_lines {
        uuid Id PK
        uuid RequisitionId FK
        uuid ItemId
        numeric RequestedQuantity
        numeric ApprovedQuantity
        numeric DispatchedQuantity
        bool EmptiesOverride
        varchar OverrideReason
    }
    patient_issues {
        uuid Id PK
        uuid StoreId
        uuid PatientId
        varchar EncounterType "Inpatient, Outpatient"
        uuid EncounterId "admission or booking"
        varchar SourceType "Manual, MedicationAdministration, ConsumableUsage"
        uuid SourceId "administration or consumable id; unique with SourceType"
        uuid ItemId
        numeric Quantity
        uuid ChargeItemId "deterministic from SourceId"
        varchar Status "Posted, Returned, Reversed"
    }
    empty_returns {
        uuid Id PK
        uuid WardStoreId
        uuid PharmacyStoreId
        uuid ItemId
        uuid BatchId "nullable"
        numeric Quantity
        varchar Kind "Empty, BrokenWitnessed, WastageWitnessed"
        uuid ReturnedByNurseId
        uuid ConfirmedByUserId
        uuid WitnessUserId
        varchar Status "Recorded, Confirmed, Disputed"
        uuid ClientId
    }
    controlled_register_entries {
        uuid Id PK
        uuid StoreId
        uuid ItemId
        uuid BatchId
        bigint Sequence "per store and item"
        varchar MovementType
        uuid LedgerEntryId
        numeric QuantityIn
        numeric QuantityOut
        numeric RunningBalance
        uuid PatientId
        uuid AdmissionId
        uuid PrescriberUserId
        uuid ActorUserId
        uuid WitnessUserId "second witness for Destruction in WitnessUserId2"
        uuid WitnessUserId2
        bool WitnessMissing
        varchar Reference
        timestamptz OccurredAtUtc
    }
    controlled_discrepancies {
        uuid Id PK
        uuid StoreId
        uuid ItemId
        numeric ExpectedQuantity
        numeric CountedQuantity
        varchar Status "Open, Resolved"
        varchar Resolution
    }
    stock_counts {
        uuid Id PK
        varchar Number
        uuid StoreId
        varchar Status "Open, Counted, Approved, Rejected"
        bool Freeze
        uuid ApprovedByUserId
        uint xmin
    }
    stock_count_lines {
        uuid Id PK
        uuid CountId FK
        uuid ItemId
        uuid BatchId
        numeric SystemQuantity "hidden from counters"
        numeric CountedQuantity
        varchar VarianceReason
    }
    stock_adjustments {
        uuid Id PK
        varchar Number
        uuid StoreId
        varchar Reason "Damaged, Expired, Lost, FoundSurplus, DataCorrection, InTransitLoss"
        varchar Status "Draft, Approved, Posted"
        uuid CreatedByUserId
        uuid ApprovedByUserId "must differ from creator"
        uint xmin
    }
```

Other planned tables: `purchase_order_lines`, `supplier_returns` and `supplier_return_lines`, `transfer_lines`, `stock_adjustment_lines` (same shape as their parents' lines), `controlled_balance_checks` (store, item, counted, expected, actor, witness, shift), `document_counters` (tenant, document type, year, last number), `pharmacy_settings` (per tenant, section 12.16).

Indexes and constraints:
- `items (TenantId, Code)` unique; `items (TenantId, DrugCatalogItemId)` unique where not null; check `IsControlled -> EmptyReturnRequired`.
- `batches (TenantId, ItemId, BatchNumber, ExpiryDate)` unique; `stock_balances` primary key `(StoreId, ItemId, BatchId)` plus `(StoreId, ItemId)` and `(ItemId, BatchId)`; check `QuantityOnHand >= 0` (shortfall is kept in separate `StockShortfall` ledger lines, not in the balance).
- `stock_ledger_entries`: append-only trigger (shared `AppendOnlyTriggerSql`); indexes `(StoreId, ItemId, OccurredAtUtc)` for the stock card, `(BatchId)` for traceability, `(SourceType, SourceId)`; unique `(ActorUserId, ClientId)` where `ClientId` not null.
- `patient_issues (SourceType, SourceId)` unique where `SourceType <> 'Manual'` (one deduction per administration or consumable); `(PatientId, CreatedAtUtc)`.
- `controlled_register_entries (StoreId, ItemId, Sequence)` unique; append-only trigger.
- `controlled_discrepancies (StoreId, ItemId)` partial unique where `Status = 'Open'`.
- `stores (TenantId, WardId)` unique where not null; `document_counters (TenantId, DocumentType, Year)` unique.

New `core.audit_logs.ActionType` values: `ChangePharmacyStore`, `ChangeStockItem`, `ChangeSupplier`, `ApprovePurchaseOrder`, `PostGoodsReceipt`, `PostSupplierReturn`, `PostTransfer`, `ApproveWardRequisition`, `OverrideEmptiesRule`, `IssueToPatient`, `ConfirmEmptyReturn`, `ApproveStockCount`, `ApproveStockAdjustment`, `RecordControlledMovement`, `ResolveControlledDiscrepancy`, `DestroyControlledStock`, `PrintControlledRegister`, `ReadPatientStockIssues`, `ChangePharmacySettings`.
