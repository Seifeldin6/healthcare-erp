# Healthcare ERP - Database Schema (ERD)

One PostgreSQL database, one schema per module: `core`, `consultations`, `hospital_bookings`, `accounting`, `inpatient`. Tables never join across schemas; ids of other modules are stored as loose references. Enum columns hold the enum name as text; their values are listed once in [Class_Diagram.md](Class_Diagram.md#enums) and the diagrams below point there ("see EnumName").

Conventions:
- Tables that derive from `BaseEntity` also have `CreatedAt`, `UpdatedAt`, `DeletedAt`, `IsDeleted` (not repeated in the diagrams).
- `xmin` marks a PostgreSQL concurrency token.
- `SyncTxId` and `SyncSeq` (offline change feeds) are described in the sync note after the outpatient diagram.
- Every module schema has its own `outbox_messages` and `inbox_messages` tables (`MODULE_OUTBOX_MESSAGES`, `MODULE_INBOX_MESSAGES`): an outbox row is written in the same transaction as the change that raised the event; an inbox row in the same transaction as the handler's change, keyed by event id and handler.

## Core and outpatient bookings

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
        varchar TenantType "see TenantType"
        boolean IsActive "False ends all sessions of its users"
        varchar RefundApprovalMode "see RefundApprovalMode"
        boolean IsDeleted
        timestamptz CreatedAtUtc
    }

    CORE_MODULE_PRICES {
        uuid Id PK
        varchar ModuleName "Core is never priced"
        varchar BillingPeriod "see BillingPeriod"
        numeric Amount "Yearly lower than 12 x monthly"
        timestamptz EffectiveFromUtc
        timestamptz EffectiveToUtc "Null = current; rows closed, never edited"
        uuid SetByUserId "SuperAdmin"
        index UX_module_prices_current "UNIQUE (ModuleName, BillingPeriod) WHERE current"
    }

    CORE_TENANT_PLANS {
        uuid Id PK "Seeded plans have fixed ids"
        varchar Code UK "Seeded: Basic, Pro, Enterprise"
        varchar Name
        bigint StorageQuotaBytes "Null uses Media:PartitionQuotaBytes"
        int UploadsPerMinutePerTenant "Null uses the platform default"
        int UploadsPerMinutePerUser "Null uses the platform default"
        int ApiRequestsPerMinute "Tenant API rate; null uses RateLimiting:TenantRequestsPerMinute"
        int MaxBranches "Reserved, not enforced"
        int MaxActiveStaff "Reserved, not enforced"
        int MaxBeds "Reserved, not enforced"
        boolean IsDefault "Unique where true"
    }

    CORE_TENANT_SUBSCRIPTIONS {
        uuid Id PK
        uuid TenantId FK "Unique"
        uuid PlanId FK
        boolean IsSuspended
        timestamptz SuspendedAtUtc
        xid xmin "Concurrency token"
    }

    CORE_TENANT_SUBSCRIPTION_MODULES {
        uuid Id PK
        uuid TenantSubscriptionId FK "Unique with ModuleName; cascade"
        varchar ModuleName
        varchar BillingPeriod "see BillingPeriod; null if migrated"
        numeric ListPrice "Per period, at the last payment"
        numeric AgreedPrice "Per period"
        varchar State "see SubscriptionModuleState"
        timestamptz PaidThroughUtc
        timestamptz ManualPaidThroughUtc "Baseline when a payment is voided"
        boolean IsLegacyOpenEnded "Row without an end date"
        timestamptz ActivatedAtUtc "Null while Pending"
        timestamptz RemovedAtUtc
        int LastReminderStage "30, 7 or 1 days; reset by a payment"
        index IX_tenant_subscription_modules_State_PaidThroughUtc "Lifecycle job, reports"
    }

    CORE_SUBSCRIPTION_PAYMENTS {
        uuid Id PK "Client-generated allowed"
        uuid TenantId FK
        numeric AmountReceived "Equals the sum of line AgreedAmount"
        varchar Method "see SubscriptionPaymentMethod"
        timestamptz ReceivedAtUtc "Not in the future; revenue month"
        varchar Reference
        varchar Notes "Internal; not shown to the tenant"
        uuid RecordedByUserId "SuperAdmin"
        varchar Status "see SubscriptionPaymentStatus"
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
        numeric DiscountAmount "List - agreed (negative above list)"
        numeric AgreedAmount
        timestamptz CoversFromUtc "Continues the current end, else now"
        timestamptz CoversToUtc
    }

    CORE_TENANT_CONTACTS {
        uuid Id PK
        uuid TenantId FK "One primary per tenant (partial unique)"
        varchar Name "Business contact, never a patient"
        varchar Title
        varchar Phone
        varchar Email
        boolean IsPrimary
        boolean IsDeleted
    }

    CORE_TENANT_USAGE_DAILY {
        uuid TenantId PK "With UsageDate; cascade"
        date UsageDate PK "UTC day"
        int ActiveStaffUsers "Staff who signed in or refreshed"
        int SignIns "New staff refresh-token families"
        int BookingsCreated "From HospitalBookings"
        int VisitsCompleted "From HospitalBookings"
        int ConsultationsCompleted "From tenant-affiliated consultants"
        bigint StorageBytes "Tenant storage when the snapshot ran"
        timestamptz ComputedAtUtc
    }

    CORE_CONSULTANT_COMMISSION_RATES {
        uuid Id PK
        uuid ConsultantUserId FK "Unique with EffectiveFromUtc"
        numeric Percent "0 to 100, two decimals"
        timestamptz EffectiveFromUtc "Never in the past when written"
        uuid SetByUserId
        varchar Reason
    }

    CORE_CONSULTANT_LEDGER_ENTRIES {
        uuid Id PK
        uuid ConsultantUserId FK "Indexed with State and CreatedAt"
        varchar EntryType "see LedgerEntryType"
        numeric Amount "Signed, Payments:Currency"
        numeric CommissionPercent "Snapshot on payment entries"
        uuid PaymentId FK "Unique with EntryType when set"
        uuid ConsultationId "Loose reference, no FK"
        uuid PayoutId FK "Unique with EntryType when set"
        varchar State "see LedgerEntryState"
        timestamptz AvailableAtUtc "Null until the consultation is final"
        uuid CreatedByUserId "Adjustment only"
        varchar Reason "Adjustment only"
    }

    CORE_CONSULTANT_PAYOUT_HOLDS {
        uuid Id PK
        uuid ConsultantUserId FK "One open hold (partial unique)"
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
        varchar Method "see PayoutMethod"
        varchar HolderName
        varchar BankName
        bytea EncryptedDetails "AES-256-GCM via IFieldEncryptor"
        varchar KeyId "Encryption key id, for rotation"
        varchar MaskedSuffix "Last 4 characters"
        timestamptz ChangedAtUtc "Payouts wait after a change"
    }

    CORE_CONSULTANT_PAYOUTS {
        uuid Id PK "Also the gateway idempotency key"
        uuid ConsultantUserId FK "Unique with PeriodStartUtc"
        timestamptz PeriodStartUtc "Start of the Cairo local week"
        timestamptz PeriodEndUtc
        numeric Amount
        varchar Currency
        varchar Status "see PayoutStatus"
        varchar Method "Account method at the claim"
        varchar AccountMaskedSuffix
        varchar GatewayProvider
        varchar GatewayPayoutId
        varchar FailureCode "Code only, never provider text"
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
        uuid PayoutId FK "The week's payout, when claimed"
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
        varchar SubscriberType "see SubscriberType"
        uuid SubscriberId "Tenant id or consultant user id"
        uuid AuthorUserId FK "SuperAdmin"
        varchar Body "1 to 4000; no patient data"
        timestamptz CreatedAt "Append-only: trigger refuses UPDATE, DELETE"
    }

    CORE_USERS {
        uuid Id PK
        uuid TenantId FK "Null for patients, SuperAdmin, freelancers"
        varchar Email "As entered, trimmed"
        varchar NormalizedEmail UK "Trimmed lower case; used by lookups"
        varchar PhoneNumber UK
        varchar PasswordHash
        varchar FullName
        varchar Role "see UserRole"
        boolean IsActive
        boolean CanIssueRefundApprovalCodes "Granted by TenantAdmin; default false"
        varchar SecurityStamp "Sstamp claim; changes on revocation"
        varchar PreferredLocale "ar (default) or en; text channels"
        timestamptz LastSignInAtUtc "Indexed with TenantId"
        boolean IsDeskRegistered
        uuid PhotoFileId
        boolean IsDeleted
        timestamptz CreatedAtUtc
    }

    CORE_REFRESH_TOKENS {
        uuid Id PK
        uuid UserId FK
        varchar TokenHash UK "SHA-256 hex digest"
        timestamptz ExpiresAtUtc
        timestamptz RevokedAtUtc
        uuid FamilyId "Indexed; one login"
        uuid ReplacedByTokenId "Reuse of a rotated token revokes the family"
        timestamptz CreatedAtUtc
        boolean IsDeleted
    }

    CORE_PATIENTS {
        uuid Id PK
        uuid UserId FK "Unique"
        bytea NationalIdCiphertext "AES-256-GCM"
        varchar NationalIdKeyId
        bytea NationalIdHash UK "HMAC-SHA256; unique where not null"
        varchar NationalIdLast4
        varchar Nationality "ISO alpha-2 of the passport"
        bytea PassportNumberCiphertext
        varchar PassportNumberKeyId
        bytea PassportNumberHash UK "Hash of nationality and number"
        varchar PassportNumberLast4
        date DateOfBirth "Indexed for duplicate detection"
        varchar Gender "see Gender"
        varchar BloodType "see BloodType"
        decimal WeightKg
        decimal HeightCm
        timestamptz WeightRecordedAtUtc "Set when a guardian recorded it"
        uuid WeightRecordedByUserId "The guardian's user"
        uuid RegisteredByTenantId "Desk registration; null otherwise"
        uuid MergedIntoPatientId "Filtered index"
        varchar EmergencyContactName
        varchar EmergencyContactPhone
        boolean IsDeleted
        timestamptz CreatedAtUtc
    }

    CORE_PATIENT_CLINICAL_SUMMARIES {
        uuid Id PK
        uuid PatientId FK "Unique"
        jsonb AllergiesJson
        jsonb ChronicConditionsJson
        jsonb ActiveMedicationsJson "Patient, hospital visit, consultation items"
        jsonb ActiveHerbalPrescriptionsJson
        jsonb MajorSurgeriesJson
        timestamptz LastUpdatedAtUtc
        xid xmin "Row version"
    }

    CORE_PAYMENTS {
        uuid Id PK
        uuid PatientId FK
        uuid TenantId FK "Null for freelance consultants"
        uuid ProviderUserId FK "Consultant or doctor"
        uuid ReferenceEntityId "Loose ref: consultation or booking"
        varchar ReferenceModule "Consultations | HospitalBookings | ..."
        decimal Amount
        varchar Currency "Payments:Currency (default EGP)"
        varchar GatewayProvider "IPaymentGateway.ProviderName"
        varchar GatewayTransactionId
        varchar Status "see PaymentStatus"
        varchar RefundReferenceId
        varchar RefundReason
        timestamptz RefundedAtUtc
        uuid RefundApprovedByUserId
        varchar ManualReviewReason
        uint xmin "Concurrency token"
        timestamptz CreatedAtUtc
        timestamptz PaidAtUtc
        index UX_payments_active_reference "UNIQUE (ReferenceModule, ReferenceEntityId), not Failed"
        index UX_payments_gateway_transaction "UNIQUE (GatewayProvider, GatewayTransactionId)"
    }

    CORE_REFUND_APPROVAL_CODES {
        uuid Id PK
        uuid TenantId "Issuer and target tenant"
        varchar TargetType "Payment, DeskBookingRefund or DepositRefund"
        uuid TargetId "Payment, booking or admission id; valid for this target only"
        numeric Amount "DepositRefund: the one amount the code approves"
        varchar CodeHash "PBKDF2 of the 6-digit code; code not stored"
        uuid IssuedByUserId FK "TenantAdmin or authorized clinician"
        timestamptz ExpiresAtUtc "Issued + 5 minutes"
        timestamptz UsedAtUtc "Single use"
        uuid UsedByUserId
        timestamptz RevokedAtUtc "New code or revoked permission"
        integer FailedAttempts "Locked at 5"
        boolean IsDeleted
        index IX_refund_approval_codes_TargetType_TargetId_ExpiresAtUtc "(TargetType, TargetId, ExpiresAtUtc)"
    }

    CORE_IDEMPOTENCY_RECORDS {
        uuid Id PK
        uuid UserId "Key scope: the signed-in user"
        varchar Key "Idempotency-Key header, 8-128 chars"
        varchar RequestFingerprint "SHA-256 of method, path, query, body"
        varchar Method
        varchar Path
        varchar Status "see IdempotencyRecordStatus"
        integer ResponseStatusCode
        varchar ResponseContentType
        varchar ResponseLocation
        bytea ResponseBody "Capped by Idempotency:MaxStoredResponseBytes"
        timestamptz CreatedAtUtc
        timestamptz LockedUntilUtc "InProgress claim may be taken over after"
        timestamptz CompletedAtUtc
        timestamptz ExpiresAtUtc "Created + Idempotency:RetentionHours"
        index UX_idempotency_records_UserId_Key "UNIQUE (UserId, Key)"
        index IX_idempotency_records_ExpiresAtUtc "(ExpiresAtUtc)"
    }

    CORE_STORED_FILES {
        uuid Id PK "Client-generated or server id"
        varchar PartitionKind "see StoragePartitionKind"
        uuid PartitionId
        varchar ScopeType "Consultation | PatientDocuments | ..."
        uuid ScopeId "Loose reference"
        uuid UploadedByUserId
        varchar Kind "see MediaKind"
        varchar OriginalFileName "Sanitized, max 255"
        varchar DeclaredContentType
        bigint DeclaredSizeBytes "Reserves quota until the real size"
        integer DeclaredDurationSeconds
        varchar ContentType "Clean type (HEIC becomes JPEG)"
        bigint SizeBytes
        varchar Status "see MediaFileStatus"
        varchar QuarantineKey "quarantine/<partition>/<fileId>"
        varchar ObjectKey "files/<partition>/<fileId>/original.<ext>"
        varchar ThumbnailKey
        varchar PreviewKey
        integer DurationSeconds
        integer Width
        integer Height
        varchar Sha256 "Of the clean object"
        varchar RejectionCode "see MediaRejectionCodes"
        varchar LastError "Internal, never returned"
        integer Attempts
        timestamptz UploadExpiresAtUtc
        timestamptz ConfirmedAtUtc
        timestamptz QueuedAtUtc
        timestamptz NextAttemptAtUtc "Retry backoff"
        timestamptz LeaseUntilUtc "Worker lease"
        timestamptz ReadyAtUtc
        timestamptz CompletedAtUtc
        uuid SourceFileId "Set on server-side copies"
        timestamptz HiddenAtUtc "Hidden patient document; never chat files"
        timestamptz PurgedAtUtc "Objects deleted after the retention period"
        xid xmin "Concurrency token"
        index IX_stored_files_HiddenAtUtc "Hidden and not purged (purge job)"
        index IX_stored_files_Status_PartitionId_QueuedAtUtc "Media worker queue"
        index IX_stored_files_ScopeType_ScopeId_CreatedAt
        index IX_stored_files_PartitionId_CreatedAt "Quota and rate"
        index IX_stored_files_UploadedByUserId_CreatedAt "Per-user rate"
    }

    CORE_PATIENT_DOCUMENTS {
        uuid Id PK "Client-generated or server id"
        uuid PatientId FK
        uuid StoredFileId UK "File in the patient's document space"
        varchar Title
        varchar Source "see PatientDocumentSource"
        uuid SourceConsultationId
        uuid CreatedByUserId
        boolean IsDeleted "Hidden by the patient (audited)"
    }

    CORE_LEGAL_DOCUMENTS {
        uuid Id PK
        varchar DocumentType "see LegalDocumentType"
        varchar Audience "see LegalAudience; unique with DocumentType"
    }

    CORE_LEGAL_DOCUMENT_VERSIONS {
        uuid Id PK
        uuid LegalDocumentId FK
        int VersionNumber "Unique per document"
        varchar Status "see LegalVersionStatus; one Published per document"
        varchar TitleAr
        varchar TitleEn
        text BodyAr "Markdown"
        text BodyEn "Markdown"
        varchar ContentSha256
        boolean IsPlaceholder "Seeded draft text, to be replaced"
        boolean RequiresReacceptance "False only for editorial fixes"
        timestamptz EffectiveAtUtc "Future value = notice period"
        timestamptz PublishedAtUtc
        uuid PublishedByUserId
        varchar PublicationReason
        timestamptz RetiredAtUtc
        timestamptz NotificationsCompletedAtUtc "Null while LEGAL_DOCUMENT_UPDATED notices are pending"
        xid xmin "Row version"
    }

    CORE_LEGAL_ACCEPTANCES {
        uuid Id PK
        uuid UserId FK "Unique with DocumentVersionId; append-only"
        uuid DocumentVersionId FK
        timestamptz AcceptedAtUtc
        varchar Channel "see AcceptanceChannel"
        varchar ClientInfo "App version or browser string, max 200"
        varchar IpAddress
        varchar Locale "ar | en"
    }

    CORE_PATIENT_CONSENTS {
        uuid Id PK "Client-generated allowed (offline desk)"
        uuid PatientId FK
        varchar ConsentType "see ConsentType; one active per patient and type"
        uuid DocumentVersionId FK "Consent text accepted"
        varchar Method "see ConsentMethod"
        uuid RecordedByUserId "Staff or guardian"
        uuid RecordedAtTenantId "Staff-recorded only"
        uuid SignedFormFileId "Optional scan, tenant partition"
        varchar PaperReference "Optional, max 100"
        timestamptz GrantedAtUtc
        timestamptz WithdrawnAtUtc
        uuid WithdrawnByUserId
        varchar WithdrawalMethod
        xid xmin "Row version"
    }

    MODULE_OUTBOX_MESSAGES {
        uuid Id PK "Equals IntegrationEvent.EventId"
        bigint Sequence UK "Delivery order within the module"
        varchar EventType "CLR type name, max 300"
        jsonb Payload
        timestamptz OccurredAtUtc
        varchar Status "see OutboxMessageStatus"
        integer Attempts
        timestamptz NextAttemptAtUtc "Indexed with Status"
        timestamptz LockedUntilUtc "Lease while Processing"
        uuid LockedBy "Claim token holding the lease"
        timestamptz ProcessedAtUtc "Indexed with Status, for retention"
        timestamptz DeadLetteredAtUtc
        varchar LastError "Internal only, max 2000"
    }

    MODULE_INBOX_MESSAGES {
        uuid EventId PK
        varchar Handler PK "Handler class, max 200"
        timestamptz ProcessedAtUtc "Indexed, for retention"
    }

    CORE_NOTIFICATIONS {
        uuid Id PK
        uuid RecipientUserId FK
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
        uuid UserId "Actor; loose reference or System"
        uuid TenantId "Nullable"
        varchar ModuleName
        varchar EntityName
        varchar EntityId "Target entity id"
        varchar ActionType "see AuditActionType (text)"
        varchar Reason "Nullable"
        jsonb OldValuesJson
        jsonb NewValuesJson
        timestamptz OccurredAtUtc
    }

    CONSULTATIONS_CONSULTANT_PROFILES {
        uuid Id PK
        uuid UserId FK "Unique"
        uuid TenantId FK "Null for independent consultants"
        varchar SyndicateLicenseNumber UK
        varchar LicenseDocumentUrl
        varchar VerificationStatus "see VerificationStatus"
        varchar Specialization "see ConsultationSpecialization"
        varchar AccountStatus "see ConsultantAccountStatus; indexed"
        varchar StatusReason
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
        uuid ConsultantProfileId FK
        timestamptz StartAtUtc
        timestamptz EndAtUtc
        varchar Status "see SlotStatus"
        uuid ConsultationId "Indexed; no circular FK"
        timestamptz HeldUntilUtc
        uint xmin "Concurrency token"
        boolean IsDeleted
    }

    CONSULTATIONS_HERBS_CATALOG {
        uuid Id PK
        varchar ScientificName UK
        varchar ArabicCommonName
        varchar EnglishCommonName
        varchar ActiveIngredients
        jsonb ContraindicationsJson "Drug and disease interaction warnings"
        varchar StandardPreparationForms "Infusion, Decoction, Tincture, ..."
        boolean IsApprovedForPrescription
        boolean IsDeleted
    }

    CONSULTATIONS_CONSULTATIONS {
        uuid Id PK
        uuid PatientId FK "The child for a dependent request"
        uuid ConsultantProfileId FK
        uuid AvailabilitySlotId FK "Nullable"
        uuid TenantId FK "Null for independent consultants"
        decimal AgreedFeeAmount "Fee to pay; set on accept"
        decimal RequestedFeeAmount "Listed fee at request time"
        timestamptz FeeApprovedAtUtc "Patient approval of a changed fee"
        text ChiefComplaintAndSymptoms
        boolean ClinicalSummaryConsentGranted
        varchar Status "see ConsultationStatus"
        text RejectionReason
        timestamptz RejectedAtUtc "Starts the 30-day consultant brief window"
        uuid ActingGuardianPatientId "Requesting guardian; indexed"
        uuid ActingGuardianUserId "The acting guardian's user"
        numeric DependentWeightKg "numeric(5,2), given with the request"
        timestamptz DependentWeightRecordedAtUtc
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
        timestamptz RefundedAtUtc "From PaymentRefundedIntegrationEvent"
        varchar RefundReferenceId "Max 64"
        uint xmin "Concurrency token"
    }

    CONSULTATIONS_CHAT_ROOMS {
        uuid Id PK
        uuid ConsultationId FK "Unique"
        boolean IsReadOnly "True once the consultation is completed"
        timestamptz OpenedAtUtc
        timestamptz ClosedAtUtc
    }

    CONSULTATIONS_CHAT_MESSAGES {
        uuid Id PK
        uuid ChatRoomId FK
        uuid SenderUserId FK
        varchar SenderRole "see ChatSenderRole"
        varchar MessageType "see ChatMessageType"
        text MessageContent "Never changed after sending"
        varchar AttachmentUrl "/api/v1/consultations/{id}/attachments/{fileId}"
        uuid AttachmentFileId "Loose ref to stored_files; unique when set"
        boolean IsRead
        timestamptz SentAtUtc
        timestamptz DeliveredAtUtc "Receipt of the other participant"
        timestamptz ReadAtUtc "Receipt of the other participant"
        index IX_chat_messages_ChatRoomId_SentAtUtc_Id "History keyset paging"
    }

    CONSULTATIONS_VIDEO_SESSIONS {
        uuid Id PK
        uuid ConsultationId FK
        uuid TriggeredByConsultantUserId FK "Only the consultant starts a call"
        varchar ProviderType "see VideoProviderType"
        varchar ExternalRoomName
        varchar SessionStatus "see VideoSessionStatus"
        timestamptz StartedAtUtc
        timestamptz EndedAtUtc
        int DurationSeconds
    }

    CONSULTATIONS_PRESCRIPTIONS {
        uuid Id PK
        uuid ConsultationId FK "Unique"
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
        uuid PrescriptionId FK
        varchar ItemType "see PrescriptionItemType"
        uuid HerbId FK "Set when the item is a herb"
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
        uuid TenantId FK "Required"
        varchar Name
        varchar CenterType "see HospitalCenterType"
        varchar Address
        varchar Phone
        boolean AllowReceptionRescheduleOrSwap
        boolean IsActive
        boolean IsDeleted
        timestamptz CreatedAtUtc
        bigint SyncTxId "Set by trigger erp_sync_track"
        bigint SyncSeq "Set by trigger erp_sync_track"
    }

    HOSPITAL_BOOKINGS_DEPARTMENTS {
        uuid Id PK
        uuid HospitalCenterId FK
        varchar Name
        varchar Specialty
        varchar RoomNumber
        boolean IsActive
        boolean IsDeleted
        bigint SyncTxId "Set by trigger erp_sync_track"
        bigint SyncSeq "Set by trigger erp_sync_track"
    }

    HOSPITAL_BOOKINGS_SCHEDULE_SLOTS {
        uuid Id PK
        uuid HospitalCenterId FK
        uuid DepartmentId FK
        uuid DoctorUserId FK
        varchar DoctorName
        varchar Specialty
        timestamptz StartAtUtc
        timestamptz EndAtUtc
        decimal ConsultationFee
        uuid FeePriceListItemId "Set when the fee came from a price list"
        varchar FeeServiceCode
        varchar FeeServiceName
        varchar Status "see HospitalSlotStatus"
        timestamptz HeldUntilUtc
        uuid HeldByPatientId
        uint xmin "Concurrency token"
        boolean IsDeleted
        bigint SyncTxId "Set by trigger erp_sync_track"
        bigint SyncSeq "Set by trigger erp_sync_track"
    }

    HOSPITAL_BOOKINGS_BOOKINGS {
        uuid Id PK
        varchar BookingNumber UK
        uuid HospitalCenterId FK
        uuid DepartmentId FK
        uuid ScheduleSlotId FK "Nullable"
        uuid PatientId FK
        uuid DoctorUserId FK
        varchar DoctorName
        varchar Specialty
        varchar BookingType "see BookingType"
        varchar Priority "see BookingPriority"
        varchar Status "see BookingStatus"
        varchar PaymentMethod "see BookingPaymentMethod"
        varchar PaymentStatus "see BookingPaymentStatus"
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
        varchar ReferralSourceType "Nullable"
        uuid ReferralReferenceId "Nullable"
        text ReferralNotes
        varchar PatientNotes "Patient condition text, max 1000"
        timestamptz CalledInAtUtc
        timestamptz LastCalledAtUtc
        timestamptz AttendanceConfirmedAtUtc
        timestamptz ReminderSentAtUtc
        bigint ReceiptSequence "Unique with HospitalCenterId when set"
        varchar ReceiptNumber "R-00000001, gapless per branch"
        varchar ProvisionalReceiptReference "Device reference, offline"
        uuid CashDrawerShiftId "Filtered index"
        uuid RefundCashDrawerShiftId "Filtered index"
        timestamptz DeskRefundedAtUtc
        timestamptz RefundedAtUtc "Gateway or desk refund completed"
        boolean IsFreeFollowUp
        uuid FollowUpOfBookingId "One free follow-up per visit"
        uint xmin "Concurrency token"
        boolean IsDeleted
        bigint SyncTxId "Set by trigger erp_sync_track"
        bigint SyncSeq "Set by trigger erp_sync_track"
    }

    HOSPITAL_BOOKINGS_QUEUE_COUNTERS {
        uuid HospitalCenterId PK
        uuid DepartmentId PK
        date QueueDate PK "UTC day"
        integer LastNumber "Incremented atomically per booking"
    }

    HOSPITAL_BOOKINGS_BOOKING_HISTORIES {
        uuid Id PK
        uuid BookingId FK
        varchar ActionType "see BookingHistoryAction"
        uuid PerformedByUserId "Empty GUID for system actions"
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
        uuid BookingId FK "Cascade"
        uuid NurseUserId "One open assignment per booking and nurse"
        uuid AssignedByUserId
        timestamptz AssignedAtUtc
        uuid UnassignedByUserId
        timestamptz UnassignedAtUtc "Null while open"
    }

    HOSPITAL_BOOKINGS_CLINICAL_VISITS {
        uuid Id PK
        uuid BookingId FK "Unique"
        uuid HospitalCenterId FK
        uuid DepartmentId FK
        uuid PatientId FK
        uuid DoctorUserId FK
        varchar DoctorName
        varchar Specialty
        text ChiefComplaint
        text Diagnosis "Free text, max 1024"
        varchar DiagnosisCode "ICD-10, max 16, upper case; indexed"
        text ClinicalNotes
        jsonb VitalsJson
        timestamptz VisitedAtUtc
        timestamptz CompletedAtUtc
        boolean IsCompleted
        boolean IsDeleted
        bigint SyncTxId "Set by trigger erp_sync_track"
        bigint SyncSeq "Set by trigger erp_sync_track"
    }

    HOSPITAL_BOOKINGS_VISIT_PRESCRIPTIONS {
        uuid Id PK
        uuid ClinicalVisitId FK "Unique"
        uuid PatientId FK
        uuid DoctorUserId FK
        varchar PrescriptionNumber UK
        text DiagnosisSummary
        text GeneralInstructions
        timestamptz FollowUpDateUtc
        timestamptz IssuedAtUtc
        boolean IsDeleted
        bigint SyncTxId "Set by trigger erp_sync_track"
        bigint SyncSeq "Set by trigger erp_sync_track"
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

Notes:
- Offline sync tracking: `hospital_centers`, `departments`, `schedule_slots`, `bookings`, `clinical_visits`, `visit_prescriptions` (and `cash_drawer_shifts`) have `SyncTxId`, `SyncSeq` (index `(SyncTxId, SyncSeq)`) and a `BEFORE INSERT OR UPDATE` trigger `trg_<table>_sync_track` calling `hospital_bookings.erp_sync_track()`. It stamps the writing transaction id and the next `hospital_bookings.sync_sequence` value and sets `UpdatedAt = now()` when the statement did not. Change feeds page on these columns ([Architecture.md](Architecture.md) section 6.4). `booking_care_assignments` is not tracked itself: each change also updates its booking row, and the bookings feed embeds the open care team. The same pattern exists in `accounting` and `inpatient` (`<schema>.erp_sync_track()`).
- `core.consultant_ledger_entries` has the `BEFORE UPDATE OR DELETE` trigger `erp_consultant_ledger_append_only`, which refuses deletes and every change except a `Pending` entry becoming `Available`. Balances are sums over the ledger; there is no balance table.
- Indexes for the daily usage snapshot: `core.refresh_tokens (CreatedAtUtc)`, `core.users (TenantId, LastSignInAtUtc)`, `hospital_bookings.bookings (BookedAtUtc)`, `hospital_bookings.clinical_visits (CompletedAtUtc)`, `consultations.consultations (CompletedAtUtc, ConsultantProfileId)`.
- `core.patients`: no plaintext identity number is stored (the old `NationalId` column is dropped; its migration refuses a database that still holds plaintext). `NationalIdHash` and `PassportNumberHash` are unique where not null.
- Desk-registered dependents without a phone get a reserved `dep-` + 28 hex characters value in `core.users.PhoneNumber` (unique, never dialed).
- `consultations.consultant_profiles` holds the account status (`AccountStatus`, `StatusReason`, `StatusChangedAtUtc`, `StatusChangedByUserId`); consultants pay no subscription.

## Devices, branch sessions and notification channels

All tables derive from `BaseEntity` (plus `CreatedBy`, `UpdatedBy`) except `notification_preferences`, a plain table keyed by user, category and channel. Behavior: [Architecture.md](Architecture.md) sections 2.2 and 7.1.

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
        uuid BranchId "Center id via IBranchDirectory; no FK"
        varchar Name
        varchar Kind "see DeviceKind"
        varchar DeviceKeyHash UK "SHA-256 of a random key, shown once"
        varchar KeyPrefix "First 12 characters, display only"
        varchar Status "see DeviceStatus"
        uuid RegisteredByUserId
        timestamptz LastSeenAtUtc
        timestamptz RevokedAtUtc
        uuid RevokedByUserId
        varchar RevokeReason
    }

    CORE_BRANCH_SESSIONS {
        uuid Id PK "Carried as the sid claim"
        uuid UserId FK
        uuid TenantId "Null for platform users and patients"
        uuid BranchId "Null until selected"
        uuid DeviceId FK "Null on unregistered devices"
        varchar BranchSource "see BranchSource"
        uuid RefreshTokenFamilyId "One open session per family"
        timestamptz SignedInAtUtc
        timestamptz LastSeenAtUtc "Written at most every 5 minutes"
        timestamptz SignedOutAtUtc
        varchar EndReason "see SessionEndReason"
    }

    CORE_USER_PUSH_TOKENS {
        uuid Id PK
        uuid UserId FK
        varchar Platform "see PushPlatform"
        varchar Token UK
        varchar AppVersion
        timestamptz LastSeenAtUtc
        timestamptz RevokedAtUtc
    }

    CORE_NOTIFICATION_PREFERENCES {
        uuid UserId PK "With Category and Channel"
        varchar Category PK "see NotificationCategories"
        varchar Channel PK "see NotificationChannel (not InApp)"
        boolean Enabled "Mandatory categories ignore false"
        timestamptz UpdatedAtUtc
    }

    CORE_NOTIFICATION_DELIVERIES {
        uuid Id PK
        uuid NotificationId FK "Unique with Channel"
        varchar Channel "see NotificationChannel (not InApp)"
        varchar Status "see DeliveryStatus"
        int Attempts
        timestamptz NextAttemptAtUtc
        timestamptz LockedUntilUtc "Lease while Sending"
        varchar ProviderMessageId
        varchar LastErrorCode "Code only"
    }

    CORE_NOTIFICATION_TEMPLATES {
        uuid Id PK
        varchar NotificationType "A type or DEFAULT"
        varchar Channel "Email | Sms | WhatsApp"
        varchar Locale "ar | en"
        int Version "A new version on every edit"
        varchar Subject "Email only"
        text Body "Placeholders fullName, appName; no clinical data"
        boolean IsActive "One active version per type, channel, locale"
        uuid UpdatedByUserId
    }
```

Indexes and rules:
- `registered_devices (DeviceKeyHash)` unique, `(TenantId, Status)`, `(TenantId, BranchId)`.
- `branch_sessions (RefreshTokenFamilyId) WHERE SignedOutAtUtc IS NULL` unique, `(UserId, SignedInAtUtc)`, `(TenantId, BranchId, SignedInAtUtc)` for the activity report, `(LastSeenAtUtc) WHERE SignedOutAtUtc IS NULL` for the idle sweep.
- `notification_deliveries (NotificationId, Channel)` unique; `(Status, NextAttemptAtUtc) WHERE Status IN ('Queued','Sending')` for the worker claim; `ix_notification_deliveries_retention (UpdatedAt) WHERE Status IN ('Sent','Failed','Skipped')` for the retention job, which deletes finished deliveries after `Notifications:DeliveryRetentionDays`. Deleting a notification soft-deletes it; queued deliveries are then skipped (`RECIPIENT_UNAVAILABLE`).
- `notification_templates (NotificationType, Channel, Locale) WHERE IsActive` unique. Seeded `BOOKING_REMINDER` email templates exist in `ar` and `en`.
- `core.users.PreferredLocale` (`varchar(8)`, default `ar`) is the language of SMS, email and WhatsApp text.

## Reporting engine

All three tables derive from `BaseEntity`. Behavior: [Architecture.md](Architecture.md) section 4.5.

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
        jsonb QueryJson "ReportQueryInput"
        text_array SharedWithRoles "Access is re-checked at every run"
    }

    CORE_REPORT_SCHEDULES {
        uuid Id PK
        uuid SavedReportId FK
        uuid OwnerUserId
        uuid TenantId "Null for platform reports"
        varchar Frequency "see ReportFrequency"
        time LocalTime "In Reporting:TimeZone"
        int DayOfWeek "Weekly: 0 Sunday to 6"
        int DayOfMonth "Monthly: 1 to 28"
        varchar Format "see ReportFormat"
        uuid_array RecipientUserIds "Users of the saving user's tenant"
        timestamptz NextRunAtUtc
        timestamptz LastRunAtUtc
        boolean IsActive
        varchar DeactivationReason "Error code"
    }

    CORE_REPORT_EXPORTS {
        uuid Id PK
        uuid RequestedByUserId FK
        uuid TenantId "Null for platform reports"
        varchar ReportKey
        jsonb QueryJson
        varchar Format "see ReportFormat"
        varchar Status "see ReportExportStatus"
        uuid ScheduleId "Set for scheduled exports"
        varchar ObjectKey "reports/tenants/... or reports/platform/..."
        varchar FileName
        varchar ContentType
        bigint SizeBytes
        int RowCount
        int Attempts
        timestamptz LockedUntilUtc "Worker lease"
        timestamptz StartedAtUtc
        timestamptz CompletedAtUtc
        varchar FailureCode "Error code, never provider text"
        timestamptz ExpiresAtUtc "Reporting:ExportRetentionDays"
    }
```

Indexes and rules:
- `saved_reports (OwnerUserId)`, `(TenantId)`; `report_schedules (NextRunAtUtc) WHERE IsActive AND NOT IsDeleted` (scheduler claim), `(SavedReportId)`, `(OwnerUserId)`; `report_exports (Status, CreatedAt) WHERE Status IN ('Queued','Running')` (fair claim), `(RequestedByUserId, CreatedAt)`, `(ExpiresAtUtc) WHERE Status <> 'Expired'` (purge).
- Report indexes on hospital tables: `bookings (HospitalCenterId, ScheduledStartUtc)`, `bookings (PaidAtUtc) WHERE PaidAtUtc IS NOT NULL`, `bookings (CancelledAtUtc) WHERE CancelledAtUtc IS NOT NULL`, `clinical_visits (HospitalCenterId, CompletedAtUtc)`, `schedule_slots (HospitalCenterId, StartAtUtc)`.
- Export files are objects in storage, not `core.stored_files` rows; the purge deletes the object and keeps the row as `Expired`.

## Patient registry, letterhead and front desk

Core owns the registry and letterhead; HospitalBookings owns the front desk. Behavior: [Architecture.md](Architecture.md) sections 2.3, 6.6 and 8.2.

```mermaid
erDiagram
    CORE_PATIENTS ||--o{ CORE_PATIENT_FILE_NUMBERS : "one file per tenant"
    CORE_TENANTS ||--|| CORE_PATIENT_FILE_COUNTERS : "numbers files"
    CORE_PATIENTS ||--o{ CORE_PATIENT_MERGES : "source or target"
    CORE_TENANTS ||--o| CORE_TENANT_BRANDINGS : "letterhead"
    CORE_PATIENTS ||--o{ CORE_PATIENT_TENANT_HISTORY_APPROVALS : "approves tenants"
    HOSPITAL_CENTERS ||--o{ CASH_DRAWER_SHIFTS : "drawers"
    CASH_DRAWER_SHIFTS ||--o{ BOOKINGS : "collections and desk refunds"
    HOSPITAL_CENTERS ||--|| RECEIPT_COUNTERS : "numbers receipts"
    BOOKINGS ||--o| VISIT_FEEDBACK : "rated"
    BOOKINGS ||--o| BOOKINGS : "free follow-up of"

    CORE_PATIENT_FILE_NUMBERS {
        uuid Id PK
        uuid TenantId
        uuid PatientId FK
        bigint Number "Unique per tenant"
        uuid OpenedByUserId "Null when opened by a service"
        timestamptz OpenedAtUtc
    }

    CORE_PATIENT_FILE_COUNTERS {
        uuid TenantId PK
        bigint LastNumber "Locked FOR UPDATE while a file opens"
    }

    CORE_PATIENT_MERGES {
        uuid Id PK
        uuid TenantId
        uuid SourcePatientId "Desk-registered duplicate"
        uuid TargetPatientId
        varchar Reason
        uuid MergedByUserId
        timestamptz MergedAtUtc
        uuid UndoneByUserId
        timestamptz UndoneAtUtc
        varchar UndoReason
    }

    CORE_PATIENT_TENANT_HISTORY_APPROVALS {
        uuid Id PK
        uuid PatientId
        uuid TenantId "Indexed"
        varchar Source "App | SelfBooked | Grandfathered (closed rows only)"
        timestamptz GrantedAtUtc
        uuid GrantedByUserId
        timestamptz RevokedAtUtc "Rows are never deleted"
        uuid RevokedByUserId "Empty when closed by the platform"
    }

    CORE_TENANT_BRANDINGS {
        uuid Id PK
        uuid TenantId "Unique"
        varchar DisplayName
        varchar LegalName
        varchar Address
        varchar Phone
        varchar Email
        varchar TaxRegistrationNumber
        varchar CommercialRegistrationNumber
        varchar FooterText
        uuid LogoFileId "stored_files, scope TenantBranding"
    }

    CASH_DRAWER_SHIFTS {
        uuid Id PK "Sync-tracked; client-generated id"
        uuid TenantId
        uuid HospitalCenterId FK
        uuid CashierUserId "One open shift per cashier and branch"
        varchar Status "see CashDrawerShiftStatus"
        numeric OpeningBalance
        varchar Currency
        timestamptz OpenedAtUtc "Server time"
        timestamptz OpenedOnDeviceAtUtc "Device time, informational"
        timestamptz ClosedAtUtc
        uuid ClosedByUserId
        numeric CashCollected "Closing snapshot, computed on server"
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
        bigint LastNumber "Row locked until commit (gapless)"
    }

    DOCTOR_WORKING_HOURS {
        uuid Id PK
        uuid TenantId
        uuid HospitalCenterId
        uuid DoctorUserId
        varchar DayOfWeek
        time StartLocalTime "In HospitalBookings:TimeZone"
        time EndLocalTime
    }

    SCHEDULE_BLOCKS {
        uuid Id PK
        uuid TenantId
        uuid HospitalCenterId "Null: every branch"
        uuid DoctorUserId "Vacation only"
        varchar Kind "see ScheduleBlockKind"
        timestamptz StartUtc
        timestamptz EndUtc
        varchar Reason
        uuid CreatedByUserId
    }

    WAITLIST_ENTRIES {
        uuid Id PK
        uuid TenantId
        uuid HospitalCenterId
        uuid DoctorUserId
        uuid PatientId
        date PreferredDate "Local day"
        varchar Status "see WaitlistStatus"
        uuid OfferedSlotId
        uuid OfferedBookingId "Pending booking of the offer"
        timestamptz OfferedAtUtc
        timestamptz OfferExpiresAtUtc
    }

    DOCTOR_FOLLOW_UP_POLICIES {
        uuid Id PK
        uuid TenantId
        uuid DoctorUserId "Unique per tenant"
        int FreeFollowUpDays "0 to 90"
        uuid UpdatedByUserId
    }

    VISIT_FEEDBACK {
        uuid Id PK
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
        uuid MergeId "core.patient_merges; indexed"
        varchar EntityType "CLR entity name, e.g. Admission"
        uuid EntityId
        uuid SourcePatientId
        uuid TargetPatientId
        timestamptz MovedAtUtc
        timestamptz RevertedAtUtc
    }

    CORE_PATIENT_SUMMARY_MERGE_ENTRIES {
        uuid Id PK
        uuid MergeId "core.patient_merges; indexed"
        uuid TargetPatientId
        varchar ListName "A clinical summary list"
        text ElementJson "Element the merge added to the target"
        timestamptz AddedAtUtc
        timestamptz RevertedAtUtc
    }
```

Indexes and rules:
- `PATIENT_MERGE_MOVES` is `hospital_bookings.patient_merge_moves`. `PATIENT_RECORD_MOVES` exists once per schema in `inpatient`, `accounting` and `consultations` (`patient_record_moves`, shared mapping `Erp.SharedKernel.Patients.PatientRecordMoves`). Each moves table also holds one `MergeUndone` marker row per undone merge, so a merge message that arrives after the undo moves nothing. `core.patient_summary_merge_entries.ListName` is one of `Allergies`, `ChronicConditions`, `ActiveMedications`, `ActiveHerbalPrescriptions`, `MajorSurgeries`.
- `core.patients (MergedIntoPatientId)` is a filtered index; `core.patient_clinical_summaries` uses `xmin` as its row version.
- Partial unique indexes: `cash_drawer_shifts (CashierUserId, HospitalCenterId) WHERE Status = 'Open'`; `waitlist_entries (PatientId, DoctorUserId, HospitalCenterId, PreferredDate) WHERE Status IN ('Waiting','Offered')`; `core.patient_merges (SourcePatientId) WHERE UndoneAtUtc IS NULL`; `core.patient_tenant_history_approvals (PatientId, TenantId) WHERE RevokedAtUtc IS NULL`.
- Unique: `core.patient_file_numbers (TenantId, PatientId)` and `(TenantId, Number)`, `core.tenant_brandings (TenantId)`, `doctor_follow_up_policies (TenantId, DoctorUserId)`, `visit_feedback (BookingId)`.
- `hospital_bookings.bookings` also has the filtered index `IX_bookings_reminder_due (ScheduledStartUtc) WHERE ReminderSentAtUtc IS NULL AND Status = 'Confirmed'`, unique `(HospitalCenterId, ReceiptSequence)` where set, and unique `FollowUpOfBookingId` where set and not cancelled.
- A `SelfBooked` approval is written by Core from `OnlineBookingConfirmedIntegrationEvent` (and, once, from `SelfBookedApprovalBackfillIntegrationEvent`); `Grandfathered` rows came from files that existed before approvals and are all closed by the platform (`RevokedByUserId` empty).

## Family links

```mermaid
erDiagram
    CORE_PATIENTS ||--o{ CORE_PATIENT_GUARDIANSHIPS : "is guardian in"
    CORE_PATIENTS ||--o{ CORE_PATIENT_GUARDIANSHIPS : "is dependent in"

    CORE_PATIENT_GUARDIANSHIPS {
        uuid Id PK "Client id accepted"
        uuid GuardianPatientId
        uuid DependentPatientId
        varchar Relationship "see GuardianRelationship"
        boolean VerifiedByDesk
        boolean CreatedByGuardian "Child added in the app"
        uuid VerifiedByUserId "Desk user, or the guardian"
        uuid VerifiedAtTenantId "Null for an app link"
        timestamptz VerifiedAtUtc
        timestamptz EndedAtUtc
        uuid EndedByUserId
        varchar EndReason
    }
```

- Unique `(GuardianPatientId, DependentPatientId) WHERE EndedAtUtc IS NULL` (`IX_patient_guardianships_one_open_link`); index on `DependentPatientId`.
- A child added by a guardian in the app has `VerifiedByDesk = false`, `CreatedByGuardian = true`, the guardian's user as `VerifiedByUserId` and no tenant. The child's `core.patients` row has no `RegisteredByTenantId`, and the health-data consent in `core.patient_consents` has `Method = GuardianApp` with the guardian as `RecordedByUserId`.

## Accounting (schema `accounting`)

Behavior: [Architecture.md](Architecture.md) section 4.6.

```mermaid
erDiagram
    ACCOUNTING_BILLABLE_SERVICES ||--o{ ACCOUNTING_PRICE_LIST_ITEMS : "priced in"
    ACCOUNTING_PRICE_LISTS ||--o{ ACCOUNTING_PRICE_LIST_ITEMS : "contains"
    ACCOUNTING_PAYERS ||--o{ ACCOUNTING_PRICE_LISTS : "payer lists"
    ACCOUNTING_CHARGE_ITEMS ||--o| ACCOUNTING_CHARGE_ITEM_VOIDS : "voided by"

    ACCOUNTING_BILLABLE_SERVICES {
        uuid Id PK "Client id accepted; sync-tracked"
        uuid TenantId
        varchar ServiceType "see ServiceType"
        varchar Code "Upper case; unique (TenantId, Code)"
        varchar Name
        varchar NameAr
        varchar Unit "see BillingUnit"
        uuid DoctorUserId "Examination qualifier"
        uuid DepartmentId "Examination qualifier"
        varchar TaxCategory "Reserved for e-invoicing"
        boolean IsActive
    }
    ACCOUNTING_PAYERS {
        uuid Id PK "Client id accepted"
        uuid TenantId
        varchar Name
        varchar PayerType "see PayerType"
        boolean IsActive
    }
    ACCOUNTING_PRICE_LISTS {
        uuid Id PK "Client id accepted; sync-tracked"
        uuid TenantId
        varchar Name
        varchar Kind "see PriceListKind"
        uuid PayerId FK "Payer lists only"
        uuid BranchId "Null = every branch"
        varchar Currency "Payments:Currency"
        boolean IsDefault
        varchar Status "see PriceListStatus"
        timestamptz ArchivedAtUtc
        uuid ArchivedByUserId
        varchar ArchiveReason
        uint xmin "Concurrency token of price changes"
    }
    ACCOUNTING_PRICE_LIST_ITEMS {
        uuid Id PK "Sync-tracked"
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
        varchar EncounterType "see EncounterTypes"
        uuid EncounterId
        varchar ServiceType "see ServiceType"
        varchar ServiceCode
        varchar Description
        varchar SourceModule
        uuid SourceEntityId
        varchar ServiceUnitType "see ServiceUnitTypes"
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
        varchar PriceSource "see ChargePriceSources; null for v1"
        uuid PriceListItemId
        varchar PaymentMethod
        varchar SettlementStatus "see ChargeSettlementStatuses"
        timestamptz RenderedAtUtc
        timestamptz RecordedAtUtc
        uuid SourceEventId
        varchar Status "see ChargeItemStatus"
        varchar VoidReasonCode "see ChargeVoidReasons"
        uuid VoidedByUserId
        timestamptz VoidedAtUtc
    }
    ACCOUNTING_CHARGE_ITEM_VOIDS {
        uuid ChargeItemId PK "One void per item, kept before the item"
        uuid TenantId
        varchar SourceModule
        varchar ReasonCode "see ChargeVoidReasons"
        uuid VoidedByUserId
        timestamptz VoidedAtUtc
        timestamptz RecordedAtUtc
    }
    ACCOUNTING_PATIENT_ACCOUNT_ENTRIES {
        uuid Id PK "Deposit or refund id of the event"
        uuid TenantId
        uuid PatientId
        varchar EncounterType
        uuid EncounterId
        varchar EntryType "see AccountEntryType"
        numeric Amount
        varchar Currency
        varchar Method
        varchar ReceiptNumber
        timestamptz OccurredAtUtc
        timestamptz RecordedAtUtc
    }
```

Indexes and constraints:
- `billable_services`: unique `(TenantId, Code)`; `(TenantId, ServiceType)`.
- `price_lists`: `UX_price_lists_default_scope`, unique `(TenantId, Kind, COALESCE(PayerId, empty uuid), COALESCE(BranchId, empty uuid)) WHERE IsDefault AND Status = 'Active' AND NOT IsDeleted` (NULL payer and branch compare equal); `(TenantId, Kind, Status)`; `PayerId`.
- `price_list_items`: `IX_price_list_items_current`, unique `(PriceListId, BillableServiceId) WHERE ValidToUtc IS NULL`; `(PriceListId, BillableServiceId, ValidFromUtc)`; `TenantId`.
- `charge_items`: `(TenantId, EncounterType, EncounterId)`, `(TenantId, PatientId, RenderedAtUtc)`, `(TenantId, RenderedAtUtc)`, `(PatientId, EncounterType, EncounterId)`. Not sync-tracked.
- `patient_account_entries`: `(TenantId, EncounterType, EncounterId)`; written from the deposit events of `Inpatient`.
- `billable_services`, `price_lists` and `price_list_items` carry `SyncTxId` and `SyncSeq` with the `accounting.erp_sync_track()` trigger.
- `hospital_bookings.schedule_slots` has `FeePriceListItemId`, `FeeServiceCode` and `FeeServiceName` (where a fee taken from the price list came from).

## Inpatient (schema `inpatient`)

Behavior: [Architecture.md](Architecture.md) section 9. Tables marked "sync" derive from `BaseEntity` and carry `SyncTxId` and `SyncSeq` with the `inpatient.erp_sync_track()` trigger; "clinical record" tables are append-only (trigger `inpatient.erp_clinical_append_only()` refuses `UPDATE` and `DELETE`) and share the columns listed below the first table.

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
    ADMISSIONS ||--o{ VITAL_SIGNS : "vitals"
    VITAL_SIGNS ||--o| EARLY_WARNING_ALERTS : "escalates"
    ADMISSIONS ||--o{ MEDICATION_ORDERS : "orders"
    MEDICATION_ORDERS ||--o{ MEDICATION_ADMINISTRATIONS : "administrations"
    MEDICATION_ADMINISTRATIONS ||--o| MEDICATION_SAFETY_FLAGS : "possible duplicate"
    ADMISSIONS ||--o{ PROCEDURE_RECORDS : "procedures"
    ADMISSIONS ||--o{ CONSUMABLE_USAGES : "consumables"
    ADMISSIONS ||--o{ CLINICAL_NOTES : "notes"
    ADMISSIONS ||--o{ WARD_TASKS : "tasks"
    WARDS ||--o{ HANDOVER_SESSIONS : "handovers"
    HANDOVER_SESSIONS ||--|{ HANDOVER_ENTRIES : "per patient"
    ADMISSIONS ||--o{ HANDOVER_ENTRIES : "handed over"
```

Operational tables:

| Table | Columns and constraints |
|---|---|
| `room_types` (sync) | `TenantId`, `Code` (unique per tenant; price list code of the stay), `Name`, `ElectiveDepositAmount` (numeric, optional), `IsActive` |
| `wards` (sync) | `TenantId`, `BranchId` (center id via `IBranchDirectory`), `Code` (unique per tenant and branch), `Name`, `WardType` (see WardType), `GenderPolicy` (see GenderPolicy), `IsActive` |
| `rooms` (sync) | `TenantId`, `WardId` FK, `RoomTypeId` FK, `Code` (unique per ward), `IsActive` |
| `beds` (sync, xmin) | `TenantId`, `RoomId` FK, `Label` (unique per room), `Status` (see BedStatus), `StatusChangedAtUtc`, `ReservedForRequestId`, `ReservedUntilUtc`, `CurrentAdmissionId`, `IsActive` |
| `bed_status_history` | `BedId` FK, `FromStatus`, `ToStatus`, `Reason`, `ChangedByUserId`, `ChangedAtUtc` |
| `inpatient_settings` | PK `TenantId`, `CensusLocalTime` (time), `MinimumChargedDays`, `RequireElectiveDeposit`, `UpdatedAtUtc`, `UpdatedByUserId` |
| `admission_requests` (sync, xmin) | `TenantId`, `BranchId`, `PatientId`, `SourceType` (see AdmissionSourceType), `SourceBookingId`, `RequestedByUserId`, `RequestedByRole`, `AttendingDoctorUserId`, `AdmissionType` (see AdmissionType), `RequestedWardType`, `RequestedRoomTypeId`, `ExpectedAdmissionDate`, `ExpectedLengthOfStayDays`, `PayerId` (optional), `ClinicalReason` (doctor only; returned to doctor and nurse only), `ProvisionalDiagnosisCode` (ICD-10), `Status` (see AdmissionRequestStatus), `ReservedBedId`, `AdmissionId`, `ExpiresAtUtc`, `ClosedAtUtc`, `CancelReason`; client id accepted |
| `admissions` (sync, xmin) | `TenantId`, `BranchId`, `PatientId`, `AdmissionRequestId`, `SourceBookingId`, `AdmissionNumber` (`A-00000001`) with `AdmissionSequence` (unique per `BranchId`), `AttendingDoctorUserId`, `CurrentBedId`, `CurrentWardId`, `PayerId`, `AdmissionType`, `Status` (see AdmissionStatus), `AdmittedAtUtc`, `AdmittedByUserId`, `ExpectedDischargeDate`, `EarlyWarningExclusionReason` (null = scored), `DischargeType` (see DischargeType), `DischargeOrderedAtUtc`, `DischargeOrderedByUserId`, `DischargedAtUtc`, `DischargedByUserId`, `SummaryPending`, `CancelReason`, `CancelledAtUtc`; partial unique `UX_admissions_open_patient` on (`TenantId`, `PatientId`) where `Status` is `Admitted` or `DischargeOrdered`; client id accepted |
| `bed_stays` (sync) | `AdmissionId` FK, `BedId` FK, `WardId`, `RoomTypeCode` (snapshot for census pricing), `StartedAtUtc`, `EndedAtUtc`, `EndReason` (see BedStayEndReason), `TransferReason`; partial unique `UX_bed_stays_open_bed` on `BedId` where `EndedAtUtc` is null |
| `admission_care_team` (sync) | `AdmissionId` FK, `UserId`, `Role` (see CareTeamRole), `AddedAtUtc`, `AddedByUserId`, `RemovedAtUtc`, `RemovedByUserId`; partial unique (`AdmissionId`, `UserId`) where `RemovedAtUtc` is null; client id accepted |
| `admission_history` | immutable: `AdmissionId` FK, `Action` (see AdmissionHistoryAction), `ActorUserId` (System for jobs), `ActorRole`, `FromBedId`, `ToBedId`, `Reason`, `OccurredAtUtc` |
| `discharge_summaries` | `AdmissionId` FK, `Version` (unique per admission), `PrimaryDiagnosisCode` (ICD-10), `SecondaryDiagnosisCodesJson` (jsonb), `Summary`, `DischargeMedicationsJson` (jsonb), `FollowUpInstructions`, `AuthorDoctorUserId`, `CreatedAtUtc`; versions are never edited; not sync-tracked |
| `stay_charge_days` | `Id` = `ChargeItemId` of the stay item, `TenantId`, `AdmissionId` FK, `WardId`, `StayDate` (local census day; unique with `AdmissionId`), `RoomTypeCode`, `BedId`, `CensusAtUtc`, `IsMinimumDay`, `UnitPrice`, `PriceSource`, `PriceListItemId`, `VoidedAtUtc` |
| `admission_deposits` (sync, append-only) | `AdmissionId` FK, `TenantId`, `BranchId`, `Amount`, `Currency`, `Method` (see DepositMethod), `ReceiptNumber` (`DEP-00000001`, gapless per branch), `ReceiptSequence` (unique with `BranchId`), `ProvisionalReceiptReference`, `CashDrawerShiftId` (the HospitalBookings shift, via `ICashDrawerDirectory`), `ReceivedByUserId`, `ReceivedAtUtc`; client id accepted |
| `admission_deposit_refunds` (sync, append-only) | `AdmissionId` FK, `TenantId`, `BranchId`, `PatientId`, `Amount`, `Currency`, `Method`, `Reason`, `CashDrawerShiftId`, `RefundedByUserId`, `RefundedAtUtc`; client id accepted |
| `admission_counters`, `deposit_receipt_counters` | PK `BranchId`, `LastNumber` |

Clinical record tables (sync-tracked) share `TenantId`, `AdmissionId` FK, `PatientId`, `AuthorUserId`, `AuthorRole`, `DeviceId`, `RecordedOnDeviceAtUtc`, `CorrectsRecordId` (indexed), `CorrectionKind` (see ClinicalCorrectionKind) and `CorrectionReason`:

| Table | Columns and constraints |
|---|---|
| `vital_signs` (clinical record) | `RespirationRate`, `SpO2`, `SpO2Scale` (see SpO2Scale), `OnOxygen`, `OxygenFlowLitresPerMinute`, `OxygenDevice`, `SystolicPressure`, `DiastolicPressure`, `Pulse`, `Consciousness` (see Consciousness), `TemperatureCelsius`, `PainScore`, `BloodGlucose`, `WeightKg`, `TakenAtUtc`, `EarlyWarningScore`, `EarlyWarningBand` (see EarlyWarningBand), `AnySingleParameterThree`, `ScoringScheme`, `PolicyVersion`, `NotScoredReason`; index (`AdmissionId`, `TakenAtUtc`) |
| `early_warning_alerts` (xmin) | `TenantId`, `AdmissionId` FK, `PatientId`, `WardId`, `VitalSignsRecordId` FK, `Band`, `Score`, `OpenedAtUtc`, `AcknowledgedAtUtc`, `AcknowledgedByUserId`, `ResponseNote`; mutable only by acknowledgment |
| `medication_orders` (xmin) | `TenantId`, `AdmissionId` FK, `PatientId`, `DrugName` (free text), `DrugCatalogCode` (reserved), `DoseAmount`, `DoseUnit`, `Route` (see MedicationRoute), `ScheduleType` (see MedicationScheduleType), `TimesOfDayCsv`, `IntervalHours`, `PrnMinIntervalMinutes`, `PrnMaxDosesPer24Hours`, `StartAtUtc`, `EndAtUtc`, `Instructions`, `IsHighAlert`, `IsTimeCritical`, `PriceListCode` (`InpatientMedication`, optional), `ReplacesOrderId`, `OrderedByUserId`, `Status` (see MedicationOrderStatus), `DiscontinuedAtUtc`, `DiscontinuedByUserId`, `DiscontinueReason`; only status and discontinuation columns change |
| `medication_administrations` (clinical record) | `MedicationOrderId` FK, `DoseId` (deterministic from order and scheduled time; null for Prn and Once; indexed), `ScheduledForUtc`, `Outcome` (see AdministrationOutcome), `OutcomeReason`, `AmountGiven`, `Unit`, `Route`, `Site`, `AdministeredAtUtc`, `PatientIdScanned`, `MedicationScanned`, `WitnessUserId` (high-alert orders), `RecordedOffline`, `PossibleDuplicate`, `DuplicateAcknowledged`, `DuplicateReason` |
| `medication_safety_flags` (xmin) | `TenantId`, `AdmissionId` FK, `PatientId`, `MedicationOrderId`, `AdministrationId` FK, `Kind` (safety flag kinds), `RaisedAtUtc`, `ReviewedAtUtc`, `ReviewedByUserId`, `ReviewOutcome`; mutable only by review |
| `clinical_notes` (clinical record) | `Kind` (see ClinicalNoteKind), `Text` |
| `procedure_records` (clinical record) | `ServiceCode` (`InpatientProcedure` service), `ServiceName` (snapshot), `PerformedByUserId`, `PerformedAtUtc`, `Notes` |
| `consumable_usages` (clinical record) | `ServiceCode` (`Consumable` service), `Quantity`, `ProcedureRecordId` FK, `UsedAtUtc` |
| `ward_tasks` (xmin) | `TenantId`, `AdmissionId` FK, `PatientId`, `WardId`, `Title`, `Details`, `DueAtUtc`, `ShiftCode`, `CreatedByUserId`, `Status` (see WardTaskStatus), `CompletedAtUtc`, `CompletedByUserId`, `CancelledAtUtc`, `CancelledByUserId`, `CancelReason`; mutable only by status, completion and cancellation |
| `handover_sessions` (xmin) | `TenantId`, `BranchId`, `WardId` FK, `ShiftDate`, `ShiftCode`, `OutgoingNurseUserId`, `ReceivingNurseUserId`, `Status` (see HandoverStatus), `GivenAtUtc`, `AcknowledgedAtUtc`, `AcknowledgmentNote`; frozen once acknowledged |
| `handover_entries` | `HandoverSessionId` FK (cascade), `AdmissionId` FK, `PatientId`, `Situation`, `Background`, `Assessment`, `Recommendation`, `CreatedAt`; replaced while the session is `Draft`; not sync-tracked |

## Planned, not built: Inpatient

- `ward_shift_assignments` (`TenantId`, `WardId` FK, `NurseUserId`, `ShiftDate`, `ShiftCode`, `StartsAtUtc`, `EndsAtUtc`, `IsInCharge`, `AssignedByUserId`, `RemovedAtUtc`; unique `(WardId, NurseUserId, ShiftDate, ShiftCode)` while not removed); `inpatient_settings` would gain a shift pattern.
- `early_warning_policies` (per-tenant versioned parameter bands, risk bands, scheme, clinical sign-off, one current row per tenant) referenced by `vital_signs`.
- `medication_doses` (deterministic id from order and scheduled time, `OverdueNotifiedAtUtc`, `IsCancelled`); doses are derived today.
- Downtime report tables.

## Planned, not built: Pharmacy marketplace (schema `pharmacy_marketplace`)

Design for `Erp.Modules.PharmacyMarketplace` ([Architecture.md](Architecture.md) section 10). Every table has the `BaseEntity` columns unless noted; state tables carry an `xmin` token; own `outbox_messages` and `inbox_messages`. Files stay in `core.stored_files`; these tables hold their ids only. Statuses and kinds are enums listed under "Planned, not built: Pharmacy marketplace" in [Class_Diagram.md](Class_Diagram.md).

```mermaid
erDiagram
    pharmacy_partners ||--o{ pharmacy_branches : has
    pharmacy_partners ||--o{ pharmacy_staff : employs
    pharmacy_partners ||--o{ pharmacy_documents : uploads
    pharmacy_branches ||--o{ pharmacy_documents : "branch documents"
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
    pharmacy_orders ||--o{ pharmacy_order_lines : contains
    pharmacy_orders ||--o{ pharmacy_order_routings : "offered to"
    pharmacy_orders ||--o{ pharmacy_order_history : "state changes"
    pharmacy_orders ||--o| pharmacy_order_payments : "card payment"
    pharmacy_order_lines ||--o| pharmacy_prescription_fills : fills
    pharmacy_partners ||--o{ pharmacy_ledger_entries : "money"
    pharmacy_partners ||--o{ pharmacy_payouts : receives
    pharmacy_partners ||--o| pharmacy_payout_accounts : "paid to"
    pharmacy_partners ||--o{ pharmacy_statements : "weekly"
    pharmacy_partners ||--o{ pharmacy_payout_holds : "held by platform"
```

| Table | Columns and constraints |
|---|---|
| `pharmacy_partners` | `Id` (equals the Core tenant id, type `Pharmacy`), `LegalName`, `TradeName`, `CommercialRegistrationNumber`, `TaxNumber`, `ContactPhone`, `ContactEmail`, `Status` (see PharmacyPartnerStatus), `StatusReason`, `StatusChangedAtUtc`, `StatusChangedByUserId` (null for System), `VerifiedAtUtc`, `AcceptsCash` (default true), `CashDebtLimit`, `xmin` |
| `pharmacy_status_history` | `PartnerId` FK, `FromStatus`, `ToStatus`, `Reason`, `ActorUserId`, `ChangedAtUtc` |
| `pharmacy_branches` | `PartnerId` FK, `Name`, `AddressLine`, `City`, `Area`, `Latitude`, `Longitude` (btree for the bounding-box prefilter), `Phone`, `DeliveryRadiusKm` (0 = pickup only), `DeliveryFee`, `MinimumOrderAmount`, `EstimatedDeliveryMinutes`, `PickupAllowed`, `IsVerified` (set when branch documents are approved, cleared on expiry), `IsActive`, `xmin` |
| `pharmacy_branch_hours` | `BranchId` FK, `DayOfWeek`, `OpensAt`, `ClosesAt` (local time; several ranges a day allowed) |
| `pharmacy_staff` | `PartnerId` FK, `UserId` (unique Core user), `Role` (`PharmacyOwner`, `PharmacyPharmacist`, `PharmacyAssistant`), `SyndicateNumber` (required for pharmacists), `IsActive` |
| `pharmacy_documents` | `PartnerId` FK, `BranchId` FK (null for partner-level types), `DocumentType` (see PharmacyDocumentType), `DocumentNumber`, `IssuedOn`, `ExpiresOn` (index where approved, for the expiry job), `FileId` (scope `PharmacyDocuments`), `ReviewStatus` (see DocumentReviewStatus), `ReviewReason`, `ReviewedByUserId`, `ReviewedAtUtc`, `RemindersSentMask`, `xmin` |
| `pharmacy_commission_rates` | `PartnerId` FK, `Percent`, `EffectiveFromUtc` (unique with `PartnerId`), `Reason`, `SetByUserId` |
| `drug_catalog_versions` | `SourceName`, `SourceVersionLabel`, `EffectiveDate`, `Status` (see CatalogVersionStatus; partial unique where `Staged`: one import at a time), `IsDevelopmentData`, `NewCount`, `ChangedCount`, `PriceChangedCount`, `WithdrawnCount`, `InvalidCount`, `StartedByUserId`, `PublishedAtUtc`, `PublishedByUserId` |
| `drug_catalog_import_rows` | `VersionId` FK, `RegistrationNumber`, `Outcome` (see CatalogImportOutcome), `InvalidReason`, `Record` (jsonb), `CatalogItemId` (null for New) |
| `drug_catalog_items` | `RegistrationNumber` (unique), `TradeName`, `TradeNameNormalized`, `ActiveIngredients`, `ActiveIngredientsNormalized` (both normalized columns indexed with `text_pattern_ops`), `Strength`, `DosageForm`, `PackSize`, `Manufacturer`, `IsPrescriptionOnly`, `IsControlled`, `ControlledSchedule`, `IsColdChain`, `OfficialPrice` (null when not regulated), `Status` (see CatalogItemStatus), `IsDevelopmentData`, `LastVersionId` FK, `xmin` |
| `drug_catalog_prices` | `CatalogItemId` FK, `OfficialPrice`, `EffectiveFromUtc` (index with item), `VersionId` FK |
| `pharmacy_products` | `PartnerId` FK, `Category` (see ProductCategory), `Name`, `NameNormalized`, `Description`, `PhotoFileId` (scope `PharmacyProducts`), `IsHiddenByPlatform`, `HiddenReason`, `IsActive` |
| `pharmacy_offers` | `BranchId` FK, `Kind` (see OfferKind), `CatalogItemId` FK, `ProductId` FK (exactly one set by `Kind`), `Price` (> 0), `InStock`, `Quantity`, `IsActive`, `RepricedByCatalog` (capped to a lowered official price), `xmin`; unique `(BranchId, CatalogItemId)` where `Kind = 'CatalogItem'`, unique `(BranchId, ProductId)` where `Kind = 'Product'`, index `(CatalogItemId) INCLUDE (BranchId, Price, InStock)` where active |
| `pharmacy_orders` | `OrderNumber` (`PH-yyyy-nnnnnn`, unique, null while Draft), `PatientId` (the child for a dependent), `RequestedByUserId`, `Source` (see PharmacyOrderSource), `PrescriptionSourceModule`, `PrescriptionId`, `PrescriptionPhotoFileId` (scope `PharmacyOrder`), `PrescriptionPhotoSha256` (index where not null), `Status` (see PharmacyOrderStatus), `CurrentRoutingId` FK, `PartnerId`, `BranchId`, `Fulfillment` (see Fulfillment), `RecipientName`, `RecipientPhone`, `DeliveryAddress`, `DeliveryArea`, `DeliveryLatitude`, `DeliveryLongitude`, `DeliveryNote`, `PaymentMethod` (see PharmacyPaymentMethod), `ItemsTotal`, `DeliveryFee`, `Total`, `CommissionPercent`, `CommissionAmount` (all frozen at acceptance), `AcceptedByUserId`, `AcceptedAtUtc`, `ResponseDueAtUtc` (partial index while `AwaitingPharmacy`), `SubstitutionDueAtUtc`, `PaymentDueAtUtc` (partial index while `AwaitingPayment`), `CompletedAtUtc`, `OriginalPrescriptionSeen`, `CancelReason`, `ClientId` (unique with `RequestedByUserId`), `xmin`; indexes `(PatientId, CreatedAtUtc)`, `(BranchId, Status)` |
| `pharmacy_order_lines` | `OrderId` FK, `Kind` (see OrderLineKind), `RequestedText`, `PrescriptionItemId`, `CatalogItemId`, `ProductId`, `Quantity`, `UnitPrice`, `LineStatus` (see OrderLineStatus), `SubstitutesLineId`, `ChangeReason`, `IsColdChain` |
| `pharmacy_order_routings` | `OrderId` FK, `PartnerId`, `BranchId`, `Attempt` (unique with `OrderId`), `ConsentedAtUtc`, `ConsentTextVersion`, `Outcome` (see RoutingOutcome; partial unique per order while `Open`), `RejectReasonCode` (see PharmacyRejectReason), `RejectReasonText`, `ClosedAtUtc` |
| `pharmacy_order_history` | immutable: `OrderId` FK, `FromStatus`, `ToStatus`, `ActorUserId`, `ActorRole`, `Note`, `OccurredAtUtc` |
| `pharmacy_prescription_fills` | `OrderLineId` FK, `SourceModule`, `PrescriptionItemId`, `Quantity`, `FilledAtUtc`, `ReleasedAtUtc` (set when the order is cancelled or fails); partial unique `(SourceModule, PrescriptionItemId)` where `ReleasedAtUtc IS NULL` |
| `pharmacy_order_payments` | `OrderId` FK (unique), `Amount`, `Currency`, `GatewayProvider`, `GatewayTransactionId`, `Status` (`Pending`, `Paid`, `Refunding`, `Refunded`, `RequiresManualReview`), `RefundReferenceId`, `PaidAtUtc`, `RefundedAtUtc`, `xmin` |
| `pharmacy_ledger_entries` | `PartnerId` FK, `EntryType` (see PharmacyLedgerEntryType), `Amount` (signed: positive = platform owes the pharmacy), `State` (see LedgerEntryState), `AvailableAtUtc`, `OrderId`, `PayoutId`, `Reference`, `Reason`, `CreatedByUserId`; append-only trigger (shared `AppendOnlyTriggerSql`); unique `(OrderId, EntryType)` and `(PayoutId, EntryType)` where set; index `(PartnerId, State)` |
| `pharmacy_payout_accounts` | `PartnerId` FK (unique), `Method` (`BankTransfer`, `Wallet`), `HolderName`, `BankName`, `AccountNumberEncrypted` (`IFieldEncryptor`), `KeyId`, `Last4`, `ChangedAtUtc` |
| `pharmacy_payouts` | `PartnerId` FK, `WeekStart` (unique with partner), `Amount`, `Status` (see PharmacyPayoutStatus), `GatewayPayoutId`, `FailureCode`, `ResolvedByUserId`, `xmin` |
| `pharmacy_payout_holds` | `PartnerId` FK (partial unique while `ReleasedAtUtc IS NULL`), `Reason`, `PlacedAtUtc`, `ReleasedAtUtc` |
| `pharmacy_statements` | `PartnerId` FK, `WeekStart` (unique with partner), `OpeningBalance`, `CashOrders`, `CardOrders`, `CardSales`, `CashSales`, `Commission`, `Refunds`, `Payouts`, `Settlements`, `Adjustments`, `ClosingBalance`, `CashDebtAtClose` |
| `pharmacy_payout_runs`, `pharmacy_order_counters` | PK `WeekStart` with `CompletedAtUtc`; PK `Year` with `LastNumber` |

## Planned, not built: Hospital pharmacy and inventory (schema `pharmacy`)

Design for `Erp.Modules.Pharmacy` ([Architecture.md](Architecture.md) section 11). Every table has the `BaseEntity` columns and `TenantId` unless noted; document tables carry an `xmin` token; own `outbox_messages` and `inbox_messages`. Quantities are `numeric(18,3)` in the item's base unit; money `numeric(18,2)`. Ids of other modules (`BranchId`, `WardId`, `PatientId`, `AdmissionId`, `BookingId`, `DrugCatalogItemId`) are stored, never joined. Statuses and kinds are enums listed under "Planned, not built: Hospital pharmacy and inventory" in [Class_Diagram.md](Class_Diagram.md).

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
```

| Table | Columns and constraints |
|---|---|
| `stores` | `BranchId`, `Code`, `Name`, `StoreType` (see StoreType), `WardId` (ward stores only; unique per tenant), `DepartmentId`, `AllowsPatientIssue`, `HoldsControlledDrugs`, `IsActive` |
| `items` | `Code` (unique per tenant), `Kind` (see ItemKind), `DrugCatalogItemId` (medicines only; unique per tenant when set), `Name`, `Strength`, `DosageForm`, `BaseUnit`, `IsControlled`, `EmptyReturnRequired` (check: controlled implies required), `IsHighAlert`, `IsColdChain`, `IsBatchTracked`, `ChargeServiceCode` (price list code), `AverageCost`, `IsActive` |
| `item_units` | `ItemId` FK, `UnitName`, `FactorToBase`, `Barcode` |
| `item_store_settings` | `ItemId` FK, `StoreId` FK, `ReorderLevel`, `ReorderQuantity`, `ParLevel` (ward stores) |
| `batches` | `ItemId` FK, `BatchNumber`, `ExpiryDate` (unique with tenant, item, batch number), `ManufactureDate`, `ReceiptUnitCost`, `IsQuarantined` |
| `stock_balances` | PK `(StoreId, ItemId, BatchId)`, `QuantityOnHand` (check >= 0; a shortfall is a separate ledger line, never a negative balance), `QuantityReserved`, `xmin`; indexes `(StoreId, ItemId)`, `(ItemId, BatchId)` |
| `stock_ledger_entries` | append-only (shared `AppendOnlyTriggerSql`): `StoreId`, `ItemId`, `BatchId` (null for a shortfall line), `Quantity` (signed), `UnitCost`, `MovementType` (see StockMovementType), `SourceType`, `SourceId`, `ReversesEntryId`, `ActorUserId`, `OccurredAtUtc`, `ClientId` (unique with `ActorUserId` when set); indexes `(StoreId, ItemId, OccurredAtUtc)`, `(BatchId)`, `(SourceType, SourceId)` |
| `suppliers` | `Name`, `TaxNumber`, `CommercialRegistrationNumber`, `Phone`, `IsActive` |
| `purchase_orders` | `Number` (per tenant and year), `SupplierId` FK, `StoreId` FK, `Status` (see PurchaseOrderStatus), `ApprovedByUserId`, `xmin` |
| `goods_receipts` | `Number`, `PurchaseOrderId` (nullable), `SupplierId`, `StoreId`, `Status` (see GoodsReceiptStatus), `SupplierInvoiceNumber` |
| `goods_receipt_lines` | `ReceiptId` FK, `ItemId`, `BatchNumber`, `ExpiryDate`, `Quantity`, `FreeQuantity`, `UnitCost`, `ShortShelfLifeReason` |
| `transfers` | `Number`, `FromStoreId`, `ToStoreId`, `Status` (see TransferStatus), `xmin` |
| `ward_requisitions` | `Number`, `WardStoreId`, `SupplyingStoreId`, `Status` (see RequisitionStatus), `ClientId`, `xmin` |
| `ward_requisition_lines` | `RequisitionId` FK, `ItemId`, `RequestedQuantity`, `ApprovedQuantity`, `DispatchedQuantity`, `EmptiesOverride`, `OverrideReason` |
| `patient_issues` | `StoreId`, `PatientId`, `EncounterType`, `EncounterId` (admission or booking), `SourceType` (see PatientIssueSourceType), `SourceId` (unique with `SourceType` unless Manual: one deduction per administration or consumable), `ItemId`, `Quantity`, `ChargeItemId` (deterministic from `SourceId`), `Status` (see PatientIssueStatus); index `(PatientId, CreatedAtUtc)` |
| `empty_returns` | `WardStoreId`, `PharmacyStoreId`, `ItemId`, `BatchId` (nullable), `Quantity`, `Kind` (see EmptyKind), `ReturnedByNurseId`, `ConfirmedByUserId`, `WitnessUserId`, `Status` (see EmptyReturnStatus), `ClientId` |
| `controlled_register_entries` | append-only: `StoreId`, `ItemId`, `BatchId`, `Sequence` (per store and item; unique), `MovementType`, `LedgerEntryId`, `QuantityIn`, `QuantityOut`, `RunningBalance`, `PatientId`, `AdmissionId`, `PrescriberUserId`, `ActorUserId`, `WitnessUserId`, `WitnessUserId2` (second witness for destruction), `WitnessMissing`, `Reference`, `OccurredAtUtc` |
| `controlled_discrepancies` | `StoreId`, `ItemId` (partial unique while open), `ExpectedQuantity`, `CountedQuantity`, `Status` (see ControlledDiscrepancyStatus), `Resolution` |
| `stock_counts` | `Number`, `StoreId`, `Status` (see StockCountStatus), `Freeze`, `ApprovedByUserId`, `xmin` |
| `stock_count_lines` | `CountId` FK, `ItemId`, `BatchId`, `SystemQuantity` (hidden from counters), `CountedQuantity`, `VarianceReason` |
| `stock_adjustments` | `Number`, `StoreId`, `Reason` (see AdjustmentReason), `Status` (see AdjustmentStatus), `CreatedByUserId`, `ApprovedByUserId` (must differ from the creator), `xmin` |
| Other tables | `purchase_order_lines`, `supplier_returns` and `supplier_return_lines` (reason: see SupplierReturnReason), `transfer_lines`, `stock_adjustment_lines` (same shape as their parents' lines), `controlled_balance_checks` (store, item, counted, expected, actor, witness, shift), `document_counters` (tenant, document type, year, last number; unique), `pharmacy_settings` (per tenant) |
