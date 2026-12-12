# Healthcare ERP - Domain Class Diagram

```mermaid
classDiagram
    class Tenant {
        +Guid Id
        +string Name
        +TenantType TenantType
        +bool IsActive
        +RefundApprovalMode RefundApprovalMode
        +SetActive(isActive) void
        +SetRefundApprovalMode(mode) void
    }

    class TenantPlan {
        <<reference data>>
        +string Code
        +string Name
        +long? StorageQuotaBytes
        +int? UploadsPerMinutePerTenant
        +int? UploadsPerMinutePerUser
        +int? MaxBranches
        +int? MaxActiveStaff
        +int? MaxBeds
        +bool IsDefault
        +Update(name, limits..., now) void
        +SetDefault(isDefault, now) void
    }

    class ModulePrice {
        <<price history>>
        +string ModuleName
        +BillingPeriod BillingPeriod
        +decimal Amount
        +DateTimeOffset EffectiveFromUtc
        +DateTimeOffset? EffectiveToUtc
        +Close(now) void
    }

    class TenantSubscription {
        <<aggregate>>
        +Guid TenantId
        +Guid PlanId
        +bool IsSuspended
        +uint RowVersion
        +AddPendingModule(module, now) void
        +ApplyLegacyStatus(status, expiresAtUtc, now, graceDays) void
        +RecordPayment(paymentId, tenantType, amount, method, receivedAt, reference, notes, lines, userId, now, graceDays) SubscriptionPayment
        +VoidPayment(payment, otherRecordedLines, reason, userId, now, graceDays) void
        +ChangePlan(planId, now) void
        +Suspend(now, graceDays) void
        +Resume(now, graceDays) void
        +RemoveModule(module, now) void
        +AdvanceLifecycle(now, graceDays, reminderDays) IReadOnlyList~ModuleLifecycleChange~
        +AccessFor(module, now, graceDays) ModuleAccess
        +SummaryStatus(now, graceDays) string
    }

    class TenantSubscriptionModule {
        +string ModuleName
        +BillingPeriod? BillingPeriod
        +decimal? ListPrice
        +decimal? AgreedPrice
        +SubscriptionModuleState State
        +DateTimeOffset? PaidThroughUtc
        +DateTimeOffset? ManualPaidThroughUtc
        +bool IsLegacyOpenEnded
        +DateTimeOffset? ActivatedAtUtc
        +int? LastReminderStage
        +AccessAt(now, graceDays) ModuleAccess
    }

    class SubscriptionPayment {
        <<append-only>>
        +Guid TenantId
        +decimal AmountReceived
        +SubscriptionPaymentMethod Method
        +DateTimeOffset ReceivedAtUtc
        +SubscriptionPaymentStatus Status
        +string? VoidReason
        +IReadOnlyList~SubscriptionPaymentLine~ Lines
    }

    class SubscriptionPaymentLine {
        +string ModuleName
        +BillingPeriod BillingPeriod
        +int PeriodsCount
        +decimal ListAmount
        +decimal DiscountAmount
        +decimal AgreedAmount
        +DateTimeOffset CoversFromUtc
        +DateTimeOffset CoversToUtc
    }

    Tenant "1" --> "1" TenantSubscription
    TenantSubscription "0..*" --> "1" TenantPlan
    TenantSubscription "1" *-- "0..*" TenantSubscriptionModule
    TenantSubscription ..> SubscriptionPayment : records and voids
    SubscriptionPayment "1" *-- "1..*" SubscriptionPaymentLine

    class AuditLog {
        +Guid Id
        +Guid? UserId
        +Guid? TenantId
        +string ModuleName
        +string EntityName
        +string EntityId
        +AuditActionType ActionType
        +string? Reason
        +DateTimeOffset OccurredAtUtc
    }

    class User {
        +Guid Id
        +Guid? TenantId
        +string Email
        +string NormalizedEmail
        +string PhoneNumber
        +string FullName
        +UserRole Role
        +bool IsActive
        +bool CanIssueRefundApprovalCodes
        +string SecurityStamp
        +Create() User
        +NormalizeEmail(email)$ string
        +SetActive(isActive) void
        +ChangePassword(passwordHash) void
        +ChangeRole(role) void
        +MoveToTenant(tenantId) void
        +Delete(deletedBy) void
        +SetRefundCodePermission(canIssue) void
    }

    class SessionValidator {
        +ValidateAsync(userId, securityStamp) SessionState
        +InvalidateUser(userId) void
        +InvalidateTenant(tenantId) void
    }

    class LoginAttemptLimiter {
        +GetLockoutRemaining(identifier) TimeSpan?
        +RecordFailure(identifier) void
        +Reset(identifier) void
    }

    class RefundApprovalCode {
        +Guid Id
        +Guid TenantId
        +Guid PaymentId
        +string CodeHash
        +Guid IssuedByUserId
        +DateTimeOffset ExpiresAtUtc
        +DateTimeOffset? UsedAtUtc
        +Guid? UsedByUserId
        +DateTimeOffset? RevokedAtUtc
        +int FailedAttempts
        +Create(tenantId, paymentId, codeHash, issuedByUserId, issuedAtUtc) RefundApprovalCode
    }

    class RefundApprovalCodeService {
        +IsAuthorizedIssuer(user, tenantId) bool
        +IssueAsync(payment, tenantId, issuer) IssuedApprovalCode
        +ConsumeAsync(payment, tenantId, submittedCode, actorUserId) ApprovalCodeCheck
    }

    class RefreshToken {
        +Guid Id
        +Guid UserId
        +string TokenHash
        +DateTimeOffset ExpiresAtUtc
        +DateTimeOffset? RevokedAtUtc
        +Guid FamilyId
        +Guid? ReplacedByTokenId
        +bool IsActive
        +Create(userId) (RefreshToken, string)
        +Create(userId, familyId) (RefreshToken, string)
        +Revoke() void
    }

    class Patient {
        +Guid Id
        +Guid UserId
        +byte[] NationalIdCiphertext
        +byte[] NationalIdHash
        +string NationalIdLast4
        +string Nationality
        +byte[] PassportNumberCiphertext
        +byte[] PassportNumberHash
        +DateOnly DateOfBirth
        +Gender Gender
        +BloodType BloodType
        +decimal WeightKg
        +DateTimeOffset? WeightRecordedAtUtc
        +Guid? WeightRecordedByUserId
        +RecordWeight(weightKg, recordedAtUtc, recordedByUserId) bool
    }

    class PatientClinicalSummary {
        +Guid Id
        +Guid PatientId
        +string AllergiesJson
        +string ChronicConditionsJson
        +string ActiveMedicationsJson
        +string ActiveHerbalPrescriptionsJson
        +uint RowVersion "xmin, task 26c"
        +Update(...) void
    }

    class Payment {
        +Guid Id
        +Guid PatientId
        +Guid? TenantId
        +Guid? ProviderUserId
        +Guid ReferenceEntityId
        +decimal Amount
        +PaymentStatus Status
        +string? RefundReferenceId
        +string? RefundReason
        +DateTimeOffset? RefundedAtUtc
        +Guid? RefundApprovedByUserId
        +string? ManualReviewReason
        +string Currency
        +string GatewayProvider
        +string? GatewayTransactionId
        +MarkAsPaid(txId) void
        +MarkAsFailed() void
        +MarkRefundPending(reason) void
        +MarkAsRefunded(refundRefId, approvedByUserId, reason) void
        +MarkRequiresManualReview(reason) void
    }

    class Notification {
        +Guid Id
        +Guid RecipientUserId
        +string Type
        +string Title
        +string Message
        +string? MetadataJson
        +bool IsRead
        +DateTimeOffset? ReadAtUtc
        +DateTimeOffset CreatedAtUtc
        +MarkAsRead() void
    }

    class ConsultantProfile {
        +Guid Id
        +Guid UserId
        +ConsultationSpecialization Specialization
        +VerificationStatus VerificationStatus
        +ConsultantAccountStatus AccountStatus
        +string? StatusReason
        +DateTimeOffset? StatusChangedAtUtc
        +Guid? StatusChangedByUserId
        +decimal ConsultationFee
        +bool IsAvailableForRequests
        +bool IsSuspended
        +bool IsVerified
        +bool CanTakeRequests
        +Approve() void
        +SetAvailability(isAvailable) void
        +ChangeAccountStatus(status, reason, byUserId, now) bool
        +UpdateDetails(...) void
    }

    class AvailabilitySlot {
        +Guid Id
        +Guid ConsultantProfileId
        +DateTimeOffset StartAtUtc
        +DateTimeOffset EndAtUtc
        +SlotStatus Status
        +Guid? ConsultationId
        +DateTimeOffset? HeldUntilUtc
        +Hold(consultationId, heldUntilUtc) void
        +Book() void
        +Release() void
    }

    class IntegrationEvent {
        <<abstract record>>
        +Guid EventId
    }

    class OutboxMessage {
        +Guid Id
        +long Sequence
        +string EventType
        +string Payload
        +OutboxMessageStatus Status
        +int Attempts
        +DateTimeOffset NextAttemptAtUtc
        +DateTimeOffset? LockedUntilUtc
        +string? LastError
    }

    class InboxMessage {
        +Guid EventId
        +string Handler
        +DateTimeOffset ProcessedAtUtc
    }

    class IOutboxStore {
        <<interface>>
        +string Module
        +ClaimAsync(ids, batchSize, lease) OutboxMessage[]
        +MarkProcessedAsync(id) void
        +MarkFailedAsync(id, error, nextAttemptAtUtc) void
        +ListAsync(status, take) OutboxMessageSummary[]
        +RequeueAsync(id) bool
    }

    class IIntegrationEventDispatcher {
        <<interface>>
        +FlushPendingAsync() void
        +DispatchDueAsync() int
    }

    class OutboxBackgroundService {
        +ExecuteAsync() void
    }

    class IIdempotencyStore {
        <<interface>>
        +ClaimAsync(userId, key, requestFingerprint, method, path) IdempotencyClaim
        +CompleteAsync(recordId, response) void
        +ReleaseAsync(recordId) void
    }

    class IdempotencyClaim {
        <<record>>
        +IdempotencyClaimOutcome Outcome
        +Guid RecordId
        +StoredIdempotentResponse? Response
    }

    class IdempotencyRecord {
        +Guid Id
        +Guid UserId
        +string Key
        +string RequestFingerprint
        +IdempotencyRecordStatus Status
        +int? ResponseStatusCode
        +byte[]? ResponseBody
        +DateTimeOffset LockedUntilUtc
        +DateTimeOffset ExpiresAtUtc
    }

    class IdempotencyMiddleware {
        +InvokeAsync(context) void
    }

    class SyncCursor {
        <<record>>
        +string Collection
        +string Scope
        +long TransactionId
        +long Sequence
        +Encode() string
        +TryDecode(value, collection, scope, cursor) bool
    }

    class SyncFeedReader {
        +GetWatermarkAsync(db) long
        +ReadAsync(db, scopedQuery, cursor, limit, projection) SyncFeedResponse
    }

    class SyncFeedResponse~T~ {
        <<record>>
        +string Collection
        +SyncChange~T~[] Changes
        +string NextCursor
        +bool HasMore
        +DateTimeOffset ServerTimeUtc
    }

    class SyncChange~T~ {
        <<record>>
        +Guid Id
        +SyncOperation Operation
        +DateTimeOffset CreatedAt
        +DateTimeOffset UpdatedAt
        +DateTimeOffset? DeletedAt
        +T? Data
    }

    class SubRequestExecutor {
        +ExecuteAsync(outer, operation) SyncBatchOperationResult
    }

    class SyncBatchOperationResult {
        <<record>>
        +Guid OperationId
        +SyncBatchOperationStatus Status
        +int StatusCode
        +string? Code
        +string? Message
        +JsonElement? Response
    }

    class IFileStorageService {
        <<interface>>
        +CreateUploadUrlAsync(key, contentType, maxSize, lifetime) PresignedRequest
        +CreateDownloadUrlAsync(key, contentType, fileName, inline, lifetime) PresignedRequest
        +GetInfoAsync(key) StoredObjectInfo?
        +OpenReadAsync(key) Stream?
        +WriteAsync(key, stream, contentType) void
        +CopyAsync(sourceKey, destinationKey) void
        +DeleteAsync(key) void
    }

    class IMediaFileService {
        <<interface>>
        +RequestUploadAsync(MediaUploadRequest) MediaResult~MediaUploadTicket~
        +ConfirmUploadAsync(scope, fileId, userId) MediaResult~MediaFileInfo~
        +GetAsync(scope, fileId) MediaFileInfo?
        +GetManyAsync(scope, fileIds) Dictionary
        +ListAsync(scope, paging) PagedResult~MediaFileInfo~
        +CreateLinksAsync(scope, fileId) MediaResult~MediaFileLinks~
        +CopyAsync(sourceScope, sourceFileId, MediaCopyTarget) MediaResult~MediaFileInfo~
    }

    class IPatientDocumentService {
        <<interface>>
        +SaveFromFileAsync(patientId, userId, sourceScope, fileId, title, consultationId, documentId) MediaResult~PatientDocumentInfo~
        +FindDocumentFileAsync(patientId, documentId) (MediaScope, Guid)?
    }

    class StoredFile {
        +StoragePartitionKind PartitionKind
        +Guid PartitionId
        +string ScopeType
        +Guid ScopeId
        +Guid UploadedByUserId
        +MediaKind Kind
        +MediaFileStatus Status
        +string QuarantineKey
        +string? ObjectKey
        +string? ThumbnailKey
        +string? PreviewKey
        +string? RejectionCode
        +int Attempts
        +DateTimeOffset? HiddenAtUtc
        +DateTimeOffset? PurgedAtUtc
        +uint RowVersion
        +CreatePendingUpload(...) StoredFile$
        +CreateReadyCopy(...) StoredFile$
        +ConfirmUploaded(size, now) void
        +Expire(now) void
        +Reject(code, reason, now) void
        +MarkReady(...) void
        +RecordTransientFailure(error, maxAttempts, delay, now) void
        +HideAsPatientDocument(now) void
        +MarkPurged(now) void
    }

    class PatientDocument {
        +Guid PatientId
        +Guid StoredFileId
        +string Title
        +PatientDocumentSource Source
        +Guid? SourceConsultationId
    }

    class LegalDocument {
        +Guid Id
        +LegalDocumentType DocumentType
        +LegalAudience Audience
    }

    class LegalDocumentVersion {
        <<aggregate>>
        +Guid LegalDocumentId
        +int VersionNumber
        +LegalVersionStatus Status
        +string TitleAr
        +string TitleEn
        +string ContentSha256
        +bool IsPlaceholder
        +bool RequiresReacceptance
        +DateTimeOffset? EffectiveAtUtc
        +CreateDraft(documentId, number, titles, bodies)$ LegalDocumentVersion
        +UpdateDraft(titles, bodies) void
        +Publish(publishedBy, reason, effectiveAt, requiresReacceptance, now) void
        +Retire(now) void
    }

    class LegalAcceptance {
        <<append-only>>
        +Guid UserId
        +Guid DocumentVersionId
        +AcceptanceChannel Channel
        +string Locale
        +DateTimeOffset AcceptedAtUtc
    }

    class PatientConsent {
        <<aggregate>>
        +Guid PatientId
        +ConsentType ConsentType
        +Guid DocumentVersionId
        +ConsentMethod Method
        +Guid? SignedFormFileId
        +string? PaperReference
        +DateTimeOffset GrantedAtUtc
        +DateTimeOffset? WithdrawnAtUtc
        +GrantByPatient(patientId, type, versionId, now)$ PatientConsent
        +RecordSignedByStaff(id, patientId, type, versionId, staff, tenant, file, paper, now)$ PatientConsent
        +Withdraw(byUserId, method, now) void
    }

    class LegalComplianceService {
        <<service, ILegalAcceptanceGate>>
        +CheckAsync(activity, ct) LegalGateDenial?
        +GetPendingAsync(userId, role, patientId, ct) PendingLegalDocument[]
    }

    class IPatientConsentReader {
        <<interface>>
        +HasActiveConsentAsync(patientId, consentType, ct) Task~bool~
    }

    class ConsentType {
        <<enumeration, SharedKernel>>
        HealthDataProcessing
        HistorySharing
        Telemedicine
    }

    class LegalVersionStatus {
        <<enumeration>>
        Draft
        Published
        Retired
    }

    class ConsentMethod {
        <<enumeration>>
        PatientApp
        StaffRecordedSigned
        GuardianApp
    }

    class AcceptanceChannel {
        <<enumeration>>
        PatientApp
        WebPortal
        StaffDesk
    }

    LegalDocument "1" --> "1..*" LegalDocumentVersion
    LegalDocumentVersion "1" --> "0..*" LegalAcceptance
    LegalDocumentVersion "1" --> "0..*" PatientConsent : consent text
    IPatientConsentReader ..> PatientConsent : reads
    LegalComplianceService ..> LegalAcceptance : reads
    LegalComplianceService ..> PatientConsent : reads

    class MediaFileStatus {
        <<enumeration>>
        PendingUpload
        Queued
        Processing
        Ready
        Rejected
        Failed
        Expired
    }

    class MediaProcessor {
        <<Erp.MediaWorker>>
        +ProcessAsync(fileId) MediaFileStatus?
    }

    class MediaJobQueue {
        <<Erp.MediaWorker>>
        +ClaimNextAsync(maxPerPartition, lease, onlyFileIds) Guid?
    }

    IFileStorageService <|.. S3FileStorageService : Core
    IFileStorageService <|.. LocalFileStorageService : Core, Development only
    IMediaFileService <|.. MediaFileService : Core
    IPatientDocumentService <|.. PatientDocumentService : Core
    MediaFileService --> StoredFile
    MediaFileService --> IFileStorageService
    PatientDocumentService --> PatientDocument
    PatientDocument --> StoredFile
    StoredFile --> MediaFileStatus
    MediaJobQueue --> StoredFile
    MediaProcessor --> StoredFile
    MediaProcessor --> IFileStorageService

    IIdempotencyStore <|.. IdempotencyStore : Core
    IdempotencyStore --> IdempotencyRecord
    IdempotencyMiddleware --> IIdempotencyStore
    SyncFeedReader --> SyncCursor
    SyncFeedReader --> SyncFeedResponse~T~
    SyncFeedResponse~T~ *-- SyncChange~T~
    SubRequestExecutor --> SyncBatchOperationResult

    class PrintableDocument {
        <<record>>
        +string DocumentType
        +string DocumentNumber
        +string Title
        +DateTimeOffset IssuedAtUtc
        +string OrganizationName
        +PrintSection[] Sections
        +int ThermalColumns
        +ThermalLine[] ThermalLines
    }

    class PrintableDocumentBuilder {
        +Create(type, number, title, issuedAtUtc, organization, sections, footer, columns) PrintableDocument
        +ClampColumns(requested) int
    }

    class SimplePdfWriter {
        +Render(document) byte[]
    }

    class ErrorCatalog {
        +Entries ErrorCatalogEntry[]
        +Find(code) ErrorCatalogEntry
    }

    class ApiVersioning {
        +TryNormalize(path) PathString
        +UseApiVersioning(app)
    }

    PrintableDocumentBuilder --> PrintableDocument
    SimplePdfWriter --> PrintableDocument

    class DomainException {
        +string Code
        +int StatusCode
    }

    class QueueCounter {
        +Guid HospitalCenterId
        +Guid DepartmentId
        +DateOnly QueueDate
        +int LastNumber
    }

    class Consultation {
        +Guid Id
        +Guid PatientId
        +Guid ConsultantProfileId
        +Guid? AvailabilitySlotId
        +DateTimeOffset? ScheduledStartUtc
        +DateTimeOffset? ScheduledEndUtc
        +decimal AgreedFeeAmount
        +decimal RequestedFeeAmount
        +DateTimeOffset? FeeApprovedAtUtc
        +uint RowVersion
        +ConsultationStatus Status
        +bool IsChatOpen
        +string? CancellationReason
        +DateTimeOffset? CancelledAtUtc
        +DateTimeOffset? RefundedAtUtc
        +string? RefundReferenceId
        +Guid? CancelledByUserId
        +Guid? ActingGuardianPatientId
        +Guid? ActingGuardianUserId
        +decimal? DependentWeightKg
        +DateTimeOffset? DependentWeightRecordedAtUtc
        +bool IsForDependent
        +RequestedByGuardian(guardianPatientId, guardianUserId, weightKg, recordedAtUtc) void
        +IsPatientSide(callerPatientId) bool
        +Accept(agreedFee) void
        +ApproveFee() void
        +Reject(reason) void
        +Expire() void
        +Confirm() void
        +ActivateChat() void
        +StartVideo() void
        +ReturnToChat() void
        +Complete() void
        +MarkRefunded(refundReferenceId, refundedAtUtc) void
        +Cancel(reason, cancelledByUserId) void
    }

    class ChatRoom {
        +Guid Id
        +Guid ConsultationId
        +bool IsReadOnly
        +Close() void
    }

    class ChatMessage {
        +Guid Id
        +Guid ChatRoomId
        +Guid SenderUserId
        +ChatSenderRole SenderRole
        +ChatMessageType MessageType
        +string? MessageContent
        +string? AttachmentUrl
        +Guid? AttachmentFileId
        +bool IsRead
        +DateTimeOffset? DeliveredAtUtc
        +DateTimeOffset? ReadAtUtc
        +string Status
        +MarkAsRead() void
    }

    class ChatService {
        +AuthorizeAsync(consultationId, participant) (Consultation?, ChatError?)
        +SendAsync(consultation, room, participant, request) ChatOutcome~ChatMessageResponse~
        +MarkAsync(room, participant, read, upToMessageId) MessagesMarkedResponse
        +HistoryAsync(consultation, room, before, limit) ChatHistoryPage
    }

    class VideoSession {
        +Guid Id
        +Guid ConsultationId
        +Guid TriggeredByConsultantUserId
        +VideoProviderType ProviderType
        +string ExternalRoomName
        +VideoSessionStatus SessionStatus
        +Start() void
        +End() void
    }

    class Prescription {
        +Guid Id
        +Guid ConsultationId
        +Guid PatientId
        +Guid ConsultantProfileId
        +string PrescriptionNumber
        +string? ClinicalDiagnosisSummary
        +string? InteractionWarnings
        +int DurationDays
        +DateTimeOffset IssuedAtUtc
        +IReadOnlyCollection~PrescriptionItem~ Items
        +AddItem(item) void
    }

    class PrescriptionItem {
        +Guid Id
        +Guid PrescriptionId
        +PrescriptionItemType ItemType
        +Guid? HerbId
        +string Name
        +string Dosage
        +string? Frequency
        +string? Duration
        +string? Instructions
    }

    class HerbsCatalog {
        +Guid Id
        +string ScientificName
        +string ArabicCommonName
        +string EnglishCommonName
        +bool IsApprovedForPrescription
    }

    class IFileStorageService {
        <<interface>>
        +CreateUploadUrlAsync(key, contentType, maxSize, lifetime) PresignedRequest
        +CreateDownloadUrlAsync(key, contentType, fileName, inline, lifetime) PresignedRequest
        +GetInfoAsync(key) StoredObjectInfo?
        +OpenReadAsync(key) Stream?
        +WriteAsync(key, stream, contentType) void
        +CopyAsync(sourceKey, destinationKey) void
        +DeleteAsync(key) void
    }

    class IPushNotificationSender {
        <<interface>>
        +SendAsync(recipientUserId, type, title, message, metadataJson) void
    }

    class IConsultantMetricsReader {
        <<interface>>
        +GetSubscriptionMetricsAsync() ConsultantSubscriptionMetrics
        +GetConsultationPaymentTargetAsync(consultationId) ConsultationPaymentTarget?
        +ListConsultantSubscribersAsync(query) PagedResult~ConsultantSubscriberRow~
        +GetConsultantAccountAsync(consultantProfileId) ConsultantAccountInfo?
    }

    class IPayoutGateway {
        <<interface>>
        +string ProviderName
        +CreatePayoutAsync(PayoutRequest) Task~PayoutResult~
    }

    class IFieldEncryptor {
        <<interface>>
        +Encrypt(plaintext) EncryptedValue
        +Decrypt(value) string
    }

    class ConsultantCommissionRate {
        <<immutable>>
        +Guid ConsultantUserId
        +decimal Percent
        +DateTimeOffset EffectiveFromUtc
        +Guid? SetByUserId
        +string Reason
        +Create(userId, percent, from, setBy, reason, now)$ ConsultantCommissionRate
        +CommissionOf(gross, percent)$ decimal
    }

    class ConsultantLedgerEntry {
        <<append-only>>
        +Guid ConsultantUserId
        +LedgerEntryType EntryType
        +decimal Amount
        +decimal? CommissionPercent
        +Guid? PaymentId
        +Guid? ConsultationId
        +Guid? PayoutId
        +LedgerEntryState State
        +DateTimeOffset? AvailableAtUtc
        +ForPayment(...)$ ConsultantLedgerEntry
        +ForPayout(userId, type, amount, payoutId, now)$ ConsultantLedgerEntry
        +Adjustment(userId, amount, byUserId, reason, now)$ ConsultantLedgerEntry
    }

    class ConsultantLedger {
        <<static service>>
        +CurrentCommissionPercentAsync(db, userId, at) decimal?
        +RecordEarning(db, payment, userId, percent, now) void
        +RecordRefundAsync(db, paymentId, now) Task
        +ScheduleReleaseAsync(db, paymentId, availableAt, now) int
        +ReleaseDueAsync(db, now) int
        +Balances(db) IQueryable~ConsultantBalance~
    }

    class ConsultantPayout {
        <<aggregate>>
        +Guid ConsultantUserId
        +DateTimeOffset PeriodStartUtc
        +decimal Amount
        +PayoutStatus Status
        +string AccountMaskedSuffix
        +Claim(...)$ ConsultantPayout
        +MarkPaid(gatewayPayoutId, now) void
        +MarkFailed(failureCode, now) void
        +MarkRequiresManualReview(code, now) void
        +ResolvePaid(reference, byUserId, reason, now) void
        +ResolveFailed(byUserId, reason, now) void
    }

    class ConsultantPayoutAccount {
        +Guid ConsultantUserId
        +PayoutMethod Method
        +string HolderName
        +byte[] EncryptedDetails
        +string KeyId
        +string MaskedSuffix
        +DateTimeOffset ChangedAtUtc
        +Set(method, holder, bank, encrypted, keyId, masked, now) void
        +UsableFromUtc(holdHours) DateTimeOffset
    }

    class ConsultantPayoutHold {
        +Guid ConsultantUserId
        +string Reason
        +DateTimeOffset? ReleasedAtUtc
        +Place(userId, byUserId, reason, now)$ ConsultantPayoutHold
        +Release(byUserId, reason, now) void
    }

    class ConsultantStatement {
        +Guid ConsultantUserId
        +DateTimeOffset WeekStartUtc
        +int ConsultationsPaid
        +decimal Gross
        +decimal Commission
        +decimal Refunds
        +decimal Adjustments
        +decimal Net
        +Guid? PayoutId
    }

    class ConsultantPayoutRunner {
        +RunAsync(now) PayoutRunResult
    }

    ConsultantPayoutRunner ..> ConsultantLedger : releases, claims
    ConsultantPayoutRunner ..> ConsultantPayout : claims and sends
    ConsultantPayoutRunner ..> IPayoutGateway : pays through
    ConsultantPayoutRunner ..> ConsultantStatement : writes weekly
    ConsultantPayoutAccount ..> IFieldEncryptor : details encrypted
    ConsultantLedger ..> ConsultantLedgerEntry : appends
    ConsultantLedger ..> ConsultantCommissionRate : rate in effect

    class ConsultantStatusChangedIntegrationEvent {
        <<event>>
        +Guid ConsultantProfileId
        +Guid ConsultantUserId
        +string AccountStatus
        +string? Reason
        +DateTimeOffset OccurredAtUtc
    }

    class ConsultationCompletedIntegrationEvent {
        <<event>>
        +Guid ConsultationId
        +Guid ConsultantUserId
        +Guid PatientId
        +DateTimeOffset CompletedAtUtc
    }

    ConsultantProfile ..> ConsultantStatusChangedIntegrationEvent : status change publishes
    ConsultationCompletedIntegrationEvent ..> ConsultantLedger : schedules release

    class IBranchDirectory {
        <<interface>>
        +ListBranchesAsync(tenantId) IReadOnlyList~BranchInfo~
        +GetBranchAsync(branchId) BranchInfo?
    }

    class ITenantUsageReader {
        <<interface>>
        +GetDailyUsageAsync(date) IReadOnlyList~TenantUsageCounts~
    }

    class ITabularExporter {
        <<interface>>
        +WriteCsvAsync(table, stream) Task
        +WriteXlsxAsync(table, stream) Task
    }

    class TenantContact {
        +Guid TenantId
        +string Name
        +string? Title
        +string? Phone
        +string? Email
        +bool IsPrimary
        +Update(name, title, phone, email, isPrimary, now) void
        +ClearPrimary(now) void
        +Remove(now, removedBy) void
    }

    class SubscriberNote {
        <<append-only>>
        +SubscriberType SubscriberType
        +Guid SubscriberId
        +Guid AuthorUserId
        +string Body
        +Create(type, id, author, body, now)$ SubscriberNote
    }

    class TenantUsageDaily {
        <<snapshot>>
        +Guid TenantId
        +DateOnly UsageDate
        +int ActiveStaffUsers
        +int SignIns
        +int BookingsCreated
        +int VisitsCompleted
        +int ConsultationsCompleted
        +long StorageBytes
    }

    class TenantUsageSnapshotRunner {
        +RunOnceAsync(now) int
        +SnapshotDayAsync(date, now) bool
    }

    TenantUsageSnapshotRunner ..> ITenantUsageReader : adds every module's share
    TenantUsageSnapshotRunner ..> TenantUsageDaily : replaces one day

    class IUserLookupService {
        <<interface>>
        +GetUserNamesByIdsAsync(userIds) Dictionary
        +GetPatientNamesByIdsAsync(patientIds) Dictionary
    }

    class ISubscriptionStatusChecker {
        <<interface>>
        +IsTenantSubscriptionActiveAsync(tenantId) bool
        +TenantExistsAsync(tenantId) bool
    }

    class ITenantModuleAccess {
        <<interface>>
        +GetAccessAsync(tenantId, module) ModuleAccess
        +GetEnabledTenantIdsAsync(module) IReadOnlyCollection~Guid~
    }

    class ITenantPlanLimitsReader {
        <<interface>>
        +GetStorageLimitsAsync(partition) StorageLimits
    }

    class ModuleAccess {
        <<enumeration>>
        NotEnabled
        ReadOnly
        Enabled
    }

    class TenantModulesChangedIntegrationEvent {
        +Guid TenantId
        +string ChangeKind
        +IReadOnlyList~TenantModuleStateSnapshot~ Modules
        +string? Reason
        +DateTimeOffset OccurredAtUtc
    }

    class SubscriptionRenewalDueIntegrationEvent {
        +Guid TenantId
        +string Module
        +DateTimeOffset PaidThroughUtc
        +int DaysBefore
        +DateTimeOffset OccurredAtUtc
    }

    ITenantModuleAccess ..> ModuleAccess
    ISubscriptionStatusChecker ..> ITenantModuleAccess : HospitalBookings access

    class IUserProvisioningService {
        <<interface>>
        +ProvisionUserAsync(request) ProvisionUserResult
        +CompensateDeleteUserAsync(userId) void
    }

    class IAuditLogService {
        <<interface>>
        +LogAsync(actorUserId, tenantId, moduleName, entityName, entityId, actionType, oldValuesJson, newValuesJson, reason) void
    }

    class TenantProvisionedIntegrationEvent {
        <<event>>
        +Guid TenantId
        +string TenantName
        +TenantType TenantType
        +DateTimeOffset OccurredAtUtc
    }

    class IVideoProvider {
        <<interface>>
        +string ProviderName
        +CreateRoomName() string
        +GetRoomAddress(roomName) VideoRoomAddress
        +IssueJoinTicket(roomName, VideoParticipant) VideoJoinTicket
        +EndRoomAsync(roomName) void
    }

    class VideoJoinTicket {
        <<record>>
        +VideoRoomAddress Address
        +string Token
        +DateTimeOffset ExpiresAtUtc
        +bool IsModerator
    }

    class VideoCallService {
        +EndActiveSessionsAsync(consultationId) List~VideoSession~
        +CloseEndedRoomsAsync(consultationId, status, sessions) void
        +IssueTicketAsync(session, userId, isModerator) VideoJoinTicket
    }

    class IPaymentGateway {
        <<interface>>
        +string ProviderName
        +CreatePaymentIntentAsync(amount, currency, desc, idempotencyKey) string
        +ConfirmPaymentAsync(transactionId) bool
        +RefundAsync(providerTransactionId, amount, reason, idempotencyKey) RefundResult
    }

    class ConsultationCancelledIntegrationEvent {
        <<event>>
        +Guid ConsultationId
        +Guid PatientId
        +Guid? PaymentId
        +bool IsRefundEligible
        +string CancelledByRole
        +Guid CancelledByUserId
        +string CancellationReason
        +DateTimeOffset OccurredAtUtc
    }

    class HospitalBookingCancelledIntegrationEvent {
        <<event>>
        +Guid BookingId
        +Guid PatientId
        +Guid? PaymentId
        +bool IsOnlinePayment
        +bool IsRefundEligible
        +string CancelledByRole
        +Guid CancelledByUserId
        +string CancellationReason
        +DateTimeOffset OccurredAtUtc
        +Guid? TenantId
        +Guid? DoctorUserId
        +bool DeskRefundPendingApproval
    }

    class ConsultationRequestedIntegrationEvent {
        <<event>>
        +Guid ConsultationId
        +Guid PatientId
        +Guid ConsultantUserId
        +DateTimeOffset ExpiresAtUtc
        +DateTimeOffset OccurredAtUtc
    }

    class ConsultationAcceptedIntegrationEvent {
        <<event>>
        +Guid ConsultationId
        +Guid PatientId
        +Guid ConsultantUserId
        +decimal AgreedFeeAmount
        +bool FeeChanged
        +DateTimeOffset OccurredAtUtc
    }

    class ConsultationRejectedIntegrationEvent {
        <<event>>
        +Guid ConsultationId
        +Guid PatientId
        +Guid ConsultantUserId
        +DateTimeOffset OccurredAtUtc
    }

    class PaymentConfirmationFailedIntegrationEvent {
        <<event>>
        +Guid PaymentId
        +string ModuleName
        +Guid ReferenceEntityId
        +string FailureReason
        +DateTimeOffset OccurredAtUtc
    }

    class HospitalBookingNoShowIntegrationEvent {
        <<event>>
        +Guid BookingId
        +Guid PatientId
        +Guid TenantId
        +DateTimeOffset ScheduledStartUtc
        +Guid MarkedByUserId
        +DateTimeOffset OccurredAtUtc
    }

    class ConsultationExpiredIntegrationEvent {
        <<event>>
        +Guid ConsultationId
        +Guid PatientId
        +Guid? ConsultantUserId
        +string Reason
        +DateTimeOffset OccurredAtUtc
    }

    class PaymentRefundedIntegrationEvent {
        <<event>>
        +Guid PaymentId
        +string ReferenceModule
        +Guid ReferenceEntityId
        +string RefundReferenceId
        +DateTimeOffset RefundedAtUtc
    }

    class ConsultationPaidIntegrationEvent {
        <<event>>
        +Guid ConsultationId
        +Guid PatientId
        +Guid PaymentId
        +decimal Amount
        +DateTimeOffset PaidAtUtc
    }

    class PrescriptionIssuedIntegrationEvent {
        <<event>>
        +Guid PrescriptionId
        +Guid ConsultationId
        +Guid PatientId
        +Guid ConsultantProfileId
        +string PrescriptionNumber
        +string PrescribedHerbsJson
        +string PrescribedMedicationsJson
        +DateTimeOffset IssuedAtUtc
    }

    User "1" --> "0..*" RefreshToken
    SessionValidator ..> User : checks SecurityStamp and IsActive
    SessionValidator ..> Tenant : checks IsActive
    User "1" --> "0..1" Patient
    Patient "1" --> "1" PatientClinicalSummary
    Patient "1" --> "0..*" Payment
    IntegrationEvent ..> OutboxMessage : stored as
    IIntegrationEventDispatcher ..> IOutboxStore : claims and settles
    IIntegrationEventDispatcher ..> InboxMessage : handlers record
    OutboxBackgroundService ..> IIntegrationEventDispatcher : retries due messages
    Payment "1" --> "0..*" RefundApprovalCode
    User "1" --> "0..*" RefundApprovalCode : issues
    RefundApprovalCodeService ..> RefundApprovalCode : issues and consumes
    Consultation ..> ConsultationExpiredIntegrationEvent : expiry publishes
    ConsultantProfile "1" --> "0..*" AvailabilitySlot
    ConsultantProfile "1" --> "0..*" Consultation
    AvailabilitySlot "0..1" <-- "0..*" Consultation
    Consultation "1" --> "0..1" ChatRoom
    ChatRoom "1" --> "0..*" ChatMessage
    ChatService --> ChatMessage
    ChatService --> IMediaFileService
    Consultation "1" --> "0..*" VideoSession
    VideoCallService --> IVideoProvider
    VideoCallService --> VideoSession
    IVideoProvider --> VideoJoinTicket
    Consultation "1" --> "0..1" Prescription
    Prescription "1" *-- "1..*" PrescriptionItem
    PrescriptionItem "0..*" --> "0..1" HerbsCatalog
    Payment ..> ConsultationPaidIntegrationEvent : publishes
    ConsultationPaidIntegrationEvent ..> Consultation : confirms and opens chat
    Prescription ..> PrescriptionIssuedIntegrationEvent : publishes
    PrescriptionIssuedIntegrationEvent ..> PatientClinicalSummary : updates herbs and meds

    class HospitalCenter {
        +Guid Id
        +Guid TenantId
        +string Name
        +HospitalCenterType CenterType
        +bool AllowReceptionRescheduleOrSwap
        +bool IsActive
        +SetReceptionPermission(allowed) void
    }

    class Department {
        +Guid Id
        +Guid HospitalCenterId
        +string Name
        +string Specialty
        +string? RoomNumber
    }

    class PractitionerScheduleSlot {
        +Guid Id
        +Guid HospitalCenterId
        +Guid DepartmentId
        +Guid DoctorUserId
        +DateTimeOffset StartAtUtc
        +DateTimeOffset EndAtUtc
        +decimal ConsultationFee
        +HospitalSlotStatus Status
        +DateTimeOffset? HeldUntilUtc
        +Guid? HeldByPatientId
        +Hold(heldUntilUtc, patientId) void
        +MarkBooked() void
        +Release() void
    }

    class HospitalBooking {
        +Guid Id
        +string BookingNumber
        +Guid HospitalCenterId
        +Guid DepartmentId
        +Guid? ScheduleSlotId
        +Guid PatientId
        +Guid DoctorUserId
        +BookingType BookingType
        +BookingPriority Priority
        +BookingStatus Status
        +BookingPaymentMethod PaymentMethod
        +BookingPaymentStatus PaymentStatus
        +DateTimeOffset ScheduledStartUtc
        +DateTimeOffset BookedAtUtc
        +int QueueNumber
        +string? ReferralSourceType
        +Guid? ReferralReferenceId
        +string? PatientNotes
        +string? CancellationReason
        +DateTimeOffset? CancelledAtUtc
        +Guid? CancelledByUserId
        +CheckIn() void
        +Reschedule(slotId, start, end) void
        +MarkCompleted() void
        +MarkCancelled(reason, cancelledByUserId) void
        +MarkRefundPending() void
        +MarkRefunded() void
        +MarkRefundedAtDesk() void
        +MarkNoShow() void
        +IReadOnlyCollection~BookingCareAssignment~ CareTeam
        +AssignNurse(assignmentId, nurseUserId, assignedBy, now) BookingCareAssignment
        +UnassignNurse(assignmentId, byUserId, now) BookingCareAssignment
    }

    class BookingCareAssignment {
        <<entity in HospitalBooking>>
        +Guid Id
        +Guid BookingId
        +Guid NurseUserId
        +Guid AssignedByUserId
        +DateTimeOffset AssignedAtUtc
        +DateTimeOffset? UnassignedAtUtc
        +bool IsActive
    }

    class BookingHistory {
        +Guid Id
        +Guid BookingId
        +BookingHistoryAction ActionType
        +Guid PerformedByUserId
        +string PerformedByRole
        +DateTimeOffset OccurredAtUtc
    }

    class ClinicalVisit {
        +Guid Id
        +Guid BookingId
        +Guid PatientId
        +Guid DoctorUserId
        +string Diagnosis
        +string? DiagnosisCode
        +string? ClinicalNotes
        +bool IsCompleted
        +Create(..., diagnosis, diagnosisCode, ...)$ ClinicalVisit
    }

    class VisitPrescription {
        +Guid Id
        +Guid ClinicalVisitId
        +string PrescriptionNumber
        +string? GeneralInstructions
        +IReadOnlyCollection~VisitPrescriptionItem~ Items
        +AddItem(item) void
        +MarkItemsChanged() void
    }

    class VisitPrescriptionItem {
        +Guid Id
        +Guid VisitPrescriptionId
        +string MedicationName
        +string Dosage
        +string? Frequency
        +string? Duration
        +string? Instructions
    }

    class HospitalBookingPaidIntegrationEvent {
        <<event>>
        +Guid BookingId
        +Guid PatientId
        +Guid? TenantId
        +decimal Amount
        +string Currency
        +string? GatewayTransactionId
        +DateTimeOffset PaidAtUtc
        +Guid? PaymentId
        +Guid? DoctorUserId
        +bool IsConfirmed
        +string GatewayProvider
        +string? FailureReason
    }

    class HospitalPrescriptionChangedIntegrationEvent {
        <<event>>
        +Guid VisitId
        +Guid PatientId
        +string PrescriptionNumber
        +string PrescribedMedicationsJson
        +DateTimeOffset ChangedAtUtc
    }

    class ChargeableServiceRenderedIntegrationEvent {
        <<event>>
        +string ServiceType
        +string SourceModule
        +Guid SourceEntityId
        +Guid PatientId
        +Guid TenantId
        +Guid BranchId
        +Guid? PerformedByUserId
        +decimal Price
        +string Currency
        +string PaymentMethod
        +DateTimeOffset RenderedAtUtc
    }

    class BookingRescheduledIntegrationEvent {
        <<event>>
        +Guid BookingId
        +Guid PatientId
        +Guid HospitalCenterId
        +DateTimeOffset PreviousStartUtc
        +DateTimeOffset NewStartUtc
        +string Reason
        +DateTimeOffset OccurredAtUtc
    }

    class BookingsSwappedIntegrationEvent {
        <<event>>
        +Guid FirstBookingId
        +Guid FirstPatientId
        +Guid SecondBookingId
        +Guid SecondPatientId
        +Guid HospitalCenterId
        +string Reason
        +DateTimeOffset OccurredAtUtc
    }

    class HospitalVisitCompletedIntegrationEvent {
        <<event>>
        +Guid VisitId
        +Guid BookingId
        +Guid PatientId
        +Guid HospitalCenterId
        +string HospitalName
        +Guid DoctorUserId
        +string DoctorName
        +string Specialty
        +DateTimeOffset VisitDateUtc
        +string Diagnosis
        +string? PrescriptionNumber
        +string PrescribedMedicationsJson
        +DateTimeOffset IssuedAtUtc
        +Guid? TenantId
    }

    HospitalCenter "1" --> "0..*" Department
    HospitalBooking "1" *-- "0..*" BookingCareAssignment : care team
    HospitalCenter "1" --> "0..*" PractitionerScheduleSlot
    Department "1" --> "0..*" PractitionerScheduleSlot
    PractitionerScheduleSlot "0..1" <-- "0..*" HospitalBooking
    HospitalBooking "1" --> "0..*" BookingHistory
    HospitalBooking "1" --> "0..1" ClinicalVisit
    ClinicalVisit "1" --> "0..1" VisitPrescription
    VisitPrescription "1" *-- "0..*" VisitPrescriptionItem
    HospitalBooking ..> HospitalBookingPaidIntegrationEvent : publishes
    HospitalBookingPaidIntegrationEvent ..> Payment : records in Core
    HospitalBooking ..> BookingRescheduledIntegrationEvent : publishes
    HospitalBooking ..> BookingsSwappedIntegrationEvent : publishes
    HospitalBooking ..> HospitalBookingNoShowIntegrationEvent : publishes
    ClinicalVisit ..> HospitalVisitCompletedIntegrationEvent : publishes
    HospitalVisitCompletedIntegrationEvent ..> PatientClinicalSummary : updates medications
    VisitPrescription ..> HospitalPrescriptionChangedIntegrationEvent : item changes publish
    HospitalPrescriptionChangedIntegrationEvent ..> PatientClinicalSummary : replaces visit medications
    HospitalBooking ..> ChargeableServiceRenderedIntegrationEvent : walk-in and online confirmation publish
```

Platform billing enumerations (`Erp.Modules.Core.Enums.BillingEnums`, task 10):
- `BillingPeriod` (`Monthly`, `Yearly`)
- `SubscriptionModuleState` (`Pending`, `Active`, `PastDue`, `Expired`, `Suspended`, `Removed`)
- `SubscriptionPaymentMethod` (`Cash`, `BankTransfer`, `Cheque`, `Other`)
- `SubscriptionPaymentStatus` (`Recorded`, `Voided`)
- `ModuleAccess` (`Erp.SharedKernel.Billing`: `NotEnabled`, `ReadOnly`, `Enabled`)
- `MediaFileStatus` gained `Purged` (hidden patient document whose objects were deleted).
- `SubscriberType` (`Erp.Modules.Core.Entities`, task 11: `Tenant`, `Consultant`, `Pharmacy`); `TabularFormat` (SharedKernel `Exports`: `Csv`, `Xlsx`).
- The legacy `SubscriptionPlan` (`Basic`, `Pro`, `Enterprise`) remains only as the request field of `POST /api/admin/tenants` and the deprecated subscription adapter, mapped to the seeded plan codes. `SubscriptionStatus` (SharedKernel) remains for those request fields, the deprecated consultant subscription adapter and the computed tenant summary status.

Consultant money enumerations (task 12):
- `ConsultantAccountStatus` (SharedKernel `Enums`: `Active`, `Suspended`)
- `LedgerEntryType` (`Earning`, `Commission`, `RefundReversal`, `CommissionReversal`, `Payout`, `PayoutReturned`, `Adjustment`)
- `LedgerEntryState` (`Pending`, `Available`)
- `PayoutStatus` (`Pending`, `Processing`, `Paid`, `Failed`, `RequiresManualReview`)
- `PayoutMethod` (`BankAccount`, `MobileWallet`)
- `PayoutOutcome` (SharedKernel `Interfaces`: `Paid`, `Declined`)

## Registered devices, branch sessions and notification channels (task 13)

```mermaid
classDiagram
    class RegisteredDevice {
        <<aggregate>>
        +Guid TenantId
        +Guid BranchId
        +string DeviceKeyHash
        +string KeyPrefix
        +DeviceStatus Status
        +Register(tenantId, branchId, name, registeredByUserId)$ (RegisteredDevice, string rawKey)
        +RotateKey() string
        +Rename(name) void
        +MoveTo(branchId) void
        +Revoke(byUserId, reason) void
        +HashKey(rawKey)$ string
    }

    class BranchSession {
        <<aggregate>>
        +Guid UserId
        +Guid? TenantId
        +Guid? BranchId
        +Guid? DeviceId
        +BranchSource BranchSource
        +Guid RefreshTokenFamilyId
        +DateTimeOffset SignedInAtUtc
        +DateTimeOffset LastSeenAtUtc
        +DateTimeOffset? SignedOutAtUtc
        +SessionEndReason? EndReason
        +Start(userId, tenantId, familyId, branchId, deviceId, source, utcNow)$ BranchSession
        +End(reason, utcNow) void
        +Touch(utcNow) void
    }

    class BranchSessionService {
        <<service>>
        +ResolveAsync(user, deviceKey, branchId, traceId) SignInBranch
        +Start(user, familyId, branch) BranchSession
        +EndAsync(sessionId, reason, revokeTokens) int
        +EndForDeviceAsync(deviceId, reason, revokeTokens) int
        +EndForUserAsync(userId, reason, revokeTokens) int
    }

    class SessionValidator {
        <<service>>
        +ValidateAsync(userId, stamp, ct, sessionId) SessionState
        +InvalidateSessionAsync(sessionId) void
    }

    class NotificationDelivery {
        <<entity>>
        +Guid NotificationId
        +NotificationChannel Channel
        +DeliveryStatus Status
        +int Attempts
        +DateTimeOffset NextAttemptAtUtc
        +MarkSent(providerMessageId) void
        +Retry(errorCode, nextAttemptAtUtc) void
        +Fail(errorCode) void
        +Skip(reasonCode) void
    }

    class UserPushToken {
        <<entity>>
        +Guid UserId
        +PushPlatform Platform
        +string Token
        +Reassign(userId, platform, appVersion) void
        +Revoke() void
    }

    class NotificationTemplate {
        <<entity>>
        +string NotificationType
        +NotificationChannel Channel
        +string Locale
        +int Version
        +bool IsActive
    }

    class NotificationTypeCatalog {
        <<static>>
        +Resolve(type) NotificationTypeInfo
        +AllowedExternalChannels(info) IReadOnlyList~NotificationChannel~
    }

    class NotificationDispatcher {
        <<service>>
        +DispatchAsync(userId, type, title, message, metadataJson) void
    }

    class NotificationDeliveryRunner {
        <<worker>>
        +RunOnceAsync(ct) int
    }

    class NotificationChannelRegistry {
        <<singleton>>
        +ProviderOf(channel) string
        +IsEnabled(channel) bool
    }

    class IEmailSender {
        <<interface>>
        +SendAsync(message, ct) Task~DeliveryResult~
    }

    class ISmsSender {
        <<interface>>
        +SendAsync(phoneNumber, text, ct) Task~DeliveryResult~
    }

    class IWhatsAppSender {
        <<interface>>
        +SendTemplateAsync(phoneNumber, templateKey, parameters, ct) Task~DeliveryResult~
    }

    class IPushNotificationSender {
        <<interface>>
        +SendAsync(target, title, type, notificationId, ct) Task~DeliveryResult~
    }

    class FcmPushNotificationSender
    class SmtpEmailSender
    class DevelopmentSenders
    class DisabledChannelSender

    RegisteredDevice "1" --> "0..*" BranchSession
    BranchSessionService ..> IBranchDirectory : validates the branch
    BranchSessionService ..> SessionValidator : evicts ended sessions
    NotificationDispatcher ..> NotificationTypeCatalog
    NotificationDispatcher ..> NotificationChannelRegistry
    NotificationDispatcher --> NotificationDelivery : queues
    NotificationDeliveryRunner --> NotificationDelivery : claims and sends
    NotificationDeliveryRunner ..> NotificationTemplate : renders text
    NotificationDeliveryRunner ..> IEmailSender
    NotificationDeliveryRunner ..> ISmsSender
    NotificationDeliveryRunner ..> IWhatsAppSender
    NotificationDeliveryRunner ..> IPushNotificationSender
    FcmPushNotificationSender ..|> IPushNotificationSender
    SmtpEmailSender ..|> IEmailSender
    DevelopmentSenders ..|> IPushNotificationSender
    DevelopmentSenders ..|> IEmailSender
    DevelopmentSenders ..|> ISmsSender
    DevelopmentSenders ..|> IWhatsAppSender
    DisabledChannelSender ..|> IPushNotificationSender
```

Enumerations: `DeviceStatus` (`Active`, `Revoked`), `BranchSource` (`RegisteredDevice`, `UserSelected`, `None`), `SessionEndReason` (`SignOut`, `BranchSwitched`, `RemoteSignOut`, `DeviceRevoked`, `UserRevoked`, `Expired`), `NotificationChannel` (`InApp`, `Push`, `Sms`, `Email`, `WhatsApp`), `DeliveryStatus` (`Queued`, `Sending`, `Sent`, `Failed`, `Skipped`), `PushPlatform` (`Android`, `iOS`, `Web`).

## Reporting engine (task 14)

Contracts in `Erp.SharedKernel/Reporting`, the engine and the report tables in `Core`, a source per module. Behavior: `docs/Architecture.md` section 4.5.

```mermaid
classDiagram
    class ReportDefinition {
        <<record, SharedKernel>>
        +string Key
        +string Module
        +IReadOnlyDictionary~string, ReportScope~ RoleScopes
        +ReportPrivacyClass PrivacyClass
        +IReadOnlyList~ReportDimensionInfo~ Dimensions
        +IReadOnlyList~ReportMeasureInfo~ Measures
        +IReadOnlyList~ReportFilterInfo~ Filters
        +int MaxDimensions
        +int MaxRangeDays
        +ReportPeriodAlignment Alignment
        +bool SupportsComparison
        +bool SupportsDrillDown
    }

    class IReportSource {
        <<interface, SharedKernel>>
        +IReadOnlyList~ReportDefinition~ Definitions
        +RunAsync(ResolvedReportQuery, maxGroups, ct) Task~ReportData~
        +DrillDownAsync(ResolvedReportQuery, groupKeys, page, size, ct) Task~ReportDrillDownData~
    }

    class IReportingDbContextFactory~T~ {
        <<interface, SharedKernel>>
        +CreateDbContext() T
        +bool UsesReplica
    }

    class SqlReportSpec {
        <<SharedKernel>>
        +string FromSql
        +string TimestampSql
        +string TenantSql
        +string DoctorSql
        +string PatientSql
        +Definition ReportDefinition
    }

    class SqlReportExecutor {
        <<static, SharedKernel>>
        +RunAsync(db, spec, query, maxGroups, ct) Task~ReportData~
        +DrillDownAsync(db, spec, query, keys, page, size, ct) Task~ReportDrillDownData~
    }

    class SmallCellSuppression {
        <<static, SharedKernel>>
        +OneDimension(cells, totalPatients, k) HashSet~string~
        +TwoDimensions(cells, rows, columns, totalPatients, k) HashSet
        +Apply(patients, lines, margins, preHidden, k) HashSet~string~
    }

    class SqlReportSource~T~ {
        <<abstract, SharedKernel>>
    }

    class CoreReportSource
    class HospitalBookingsReportSource

    class ReportEngine {
        <<service, Core>>
        +CatalogAsync(caller, ct)
        +AuthorizeAsync(caller, key, ct) ReportDefinition
        +Resolve(caller, definition, input, now) ResolvedReportQuery
        +RunAsync(caller, query, input, page, size, maxRows, ct) ReportRunResponse
        +DrillDownAsync(query, groupKeys, page, size, ct) ReportDrillDownResponse
    }

    class ReportJobRunner {
        <<service, Core>>
        +RunDueSchedulesAsync(now, ct) int
        +ProcessExportsAsync(max, now, ct) int
        +PurgeExpiredAsync(now, ct) int
    }

    class SavedReport {
        <<entity, Core>>
        +Guid OwnerUserId
        +Guid? TenantId
        +string ReportKey
        +string Name
        +string QueryJson
        +string[] SharedWithRoles
        +Update(name, queryJson, roles, now) void
    }

    class ReportSchedule {
        <<entity, Core>>
        +ReportFrequency Frequency
        +TimeOnly LocalTime
        +ReportFormat Format
        +Guid[] RecipientUserIds
        +DateTimeOffset NextRunAtUtc
        +MarkRun(now, next) void
        +Deactivate(reason, now) void
    }

    class ReportExport {
        <<aggregate, Core>>
        +ReportExportStatus Status
        +string? ObjectKey
        +int Attempts
        +MarkReady(objectKey, fileName, contentType, size, rows, now) void
        +MarkFailed(code, now) void
        +Retry(code, now) void
        +Expire(now) void
    }

    SqlReportSource~T~ ..|> IReportSource
    SqlReportSource~T~ ..> IReportingDbContextFactory~T~
    SqlReportSource~T~ ..> SqlReportExecutor
    SqlReportExecutor ..> SqlReportSpec
    CoreReportSource --|> SqlReportSource~T~
    HospitalBookingsReportSource --|> SqlReportSource~T~
    IReportSource ..> ReportDefinition
    ReportEngine ..> IReportSource : runs
    ReportEngine ..> SmallCellSuppression
    ReportJobRunner ..> ReportEngine
    ReportJobRunner --> ReportExport : claims and renders
    ReportJobRunner --> ReportSchedule : runs due
    SavedReport "1" --> "0..*" ReportSchedule
```

Enumerations: `ReportScope` (`Tenant`, `DoctorSelf`, `Platform`), `ReportPrivacyClass` (`Operational`, `Financial`, `ClinicalAggregate`, `Research`), `ReportPeriodAlignment` (`None`, `Day`, `Month`), `ReportCompareTo` (`PreviousPeriod`, `SamePeriodLastYear`), `RelativePeriod` (`Today`, `Yesterday`, `Last7Days`, `Last30Days`, `ThisWeek`, `LastWeek`, `ThisMonth`, `LastMonth`, `ThisYear`), `ReportValueKind` (`Count`, `Money`, `Percent`, `Minutes`, `Hours`, `Bytes`), `ReportFilterType` (`Guid`, `Text`, `Choice`), `ReportExportStatus` (`Queued`, `Running`, `Ready`, `Failed`, `Expired`), `ReportFormat` (`Csv`, `Xlsx`, `Pdf`), `ReportFrequency` (`Daily`, `Weekly`, `Monthly`).

## Patient registry, front desk and patient experience (task 15)

Core owns the registry and the letterhead; HospitalBookings owns the front desk and patient experience. Behavior: `docs/Architecture.md` sections 2.1g, 6.6 and 8.2.

```mermaid
classDiagram
    class PatientFileNumber {
        <<Core>>
        +Guid TenantId
        +Guid PatientId
        +long Number
        +Open(tenantId, patientId, number, openedBy, now)$
    }
    class PatientTenantHistoryApproval {
        <<Core, task 26>>
        +Guid PatientId
        +Guid TenantId
        +string Source
        +DateTimeOffset GrantedAtUtc
        +DateTimeOffset? RevokedAtUtc
        +GrantInApp(patientId, tenantId, byUserId, now)$
        +Revoke(byUserId, now)
    }
    class CrossTenantHistoryGate {
        <<Core service, ICrossTenantHistoryGate>>
        +EvaluateAsync(patientId, tenantId) CrossTenantHistoryDecision
    }
    CrossTenantHistoryGate ..> PatientTenantHistoryApproval
    class PatientMerge {
        <<Core aggregate>>
        +Guid TenantId
        +Guid SourcePatientId
        +Guid TargetPatientId
        +string Reason
        +DateTimeOffset? UndoneAtUtc
        +Create(tenantId, source, target, reason, by, now)$
        +Undo(by, reason, now)
    }
    class Patient {
        <<Core>>
        +Guid? RegisteredByTenantId
        +Guid? MergedIntoPatientId
        +RegisterAtDesk(...)$
        +MarkMergedInto(target, now)
        +ClearMerge(now)
    }
    class TenantBranding {
        <<Core>>
        +Guid TenantId
        +string? DisplayName
        +string? TaxRegistrationNumber
        +Guid? LogoFileId
        +Update(...)
        +SetLogo(fileId, now)
    }
    class ITenantBrandingReader {
        <<interface, SharedKernel>>
        +GetLetterheadAsync(tenantId, includeLogoLink, ct) TenantLetterhead
    }
    class HospitalBooking {
        <<HospitalBookings aggregate>>
        +DateTimeOffset? CalledInAtUtc
        +string? ReceiptNumber
        +Guid? CashDrawerShiftId
        +bool IsFreeFollowUp
        +AssignReceipt(sequence, provisionalRef)
        +AttachToCashDrawerShift(shiftId)
        +ApplyFreeFollowUp(originalBookingId)
        +ConfirmFreeFollowUp(originalBookingId, now)
        +CallIn(now)
        +ConfirmAttendance(now)
        +MarkRefundedAtDesk(shiftId)
    }
    class CashDrawerShift {
        <<HospitalBookings aggregate>>
        +CashDrawerShiftStatus Status
        +decimal OpeningBalance
        +decimal? ExpectedCash
        +decimal? CountedCash
        +decimal? Variance
        +Open(...)$
        +Close(by, cashCollected, cashRefunded, nonCash, counted, notes, now)
    }
    class ScheduleBlock {
        <<HospitalBookings>>
        +ScheduleBlockKind Kind
        +Guid? HospitalCenterId
        +Guid? DoctorUserId
        +Create(...)$
    }
    class DoctorWorkingHours {
        <<HospitalBookings>>
        +DayOfWeek DayOfWeek
        +TimeOnly StartLocalTime
        +TimeOnly EndLocalTime
    }
    class WaitlistEntry {
        <<HospitalBookings aggregate>>
        +WaitlistStatus Status
        +DateOnly PreferredDate
        +Join(...)$
        +Offer(slotId, bookingId, expiresAt, now)
        +Cancel(now)
    }
    class DoctorFollowUpPolicy {
        <<HospitalBookings>>
        +int FreeFollowUpDays
        +Set(days, by, now)
    }
    class VisitFeedback {
        <<HospitalBookings>>
        +int Rating
        +string? Comment
        +Submit(booking, tenantId, rating, comment, now)$
    }
    class BookingActionTokens {
        <<service>>
        +Issue(purpose, bookingId, expiresAt) string
        +TryValidate(token, purpose, now, out claims) bool
    }
    class WaitlistOffers {
        <<service>>
        +TryOfferAsync(slotId, ct)
    }
    class BookingReminderRunner {
        <<service>>
        +RunOnceAsync(now, ct) int
    }
    class PatientMergeHandlers {
        <<inbox handler>>
        +Handle(PatientsMergedIntegrationEvent)
        +Handle(PatientMergeUndoneIntegrationEvent)
    }

    Patient "1" --> "*" PatientFileNumber
    PatientMerge --> Patient : source and target
    TenantBranding ..|> ITenantBrandingReader : read through
    CashDrawerShift "1" --> "*" HospitalBooking : collections and refunds
    WaitlistOffers --> WaitlistEntry
    WaitlistOffers --> HospitalBooking : pending booking of the offer
    BookingReminderRunner --> BookingActionTokens
    PatientMergeHandlers --> HospitalBooking : moves and restores
```

Integration events: `PatientsMergedIntegrationEvent` and `PatientMergeUndoneIntegrationEvent` (Core to HospitalBookings), `BookingReminderDueIntegrationEvent`, `WaitlistSlotOfferedIntegrationEvent` and `ScheduleBlockConflictIntegrationEvent` (HospitalBookings to Core).

## Identity documents, family links and queue display devices (task 15b)

```mermaid
classDiagram
    class Patient {
        +string LegacyNationalId
        +byte[] NationalIdCiphertext
        +string NationalIdKeyId
        +byte[] NationalIdHash
        +string NationalIdLast4
        +string Nationality
        +byte[] PassportNumberCiphertext
        +string PassportNumberKeyId
        +byte[] PassportNumberHash
        +string PassportNumberLast4
        +SetNationalId(ProtectedIdentifier)
        +SetPassport(nationality, ProtectedIdentifier)
        +ReplaceLegacyNationalId(ProtectedIdentifier, keepLookupHash)
    }

    class ProtectedIdentifier {
        <<record>>
        +byte[] Ciphertext
        +string KeyId
        +byte[] LookupHash
        +string Last4
    }

    class PatientIdentityProtector {
        +Normalize(raw)$
        +NationalIdHash(normalized)
        +PassportHash(nationality, normalized)
        +ProtectNationalId(normalized) ProtectedIdentifier
        +ProtectPassport(nationality, normalized) ProtectedIdentifier
        +TryReveal(ciphertext, keyId) string
    }

    class LookupHasher {
        +Hash(purpose, normalized) byte[]
        +ResolveKey(configuration, isDevelopment)$
    }

    class PatientIdentityBackfill {
        +RunAsync() int
    }

    class PatientGuardianship {
        +Guid GuardianPatientId
        +Guid DependentPatientId
        +GuardianRelationship Relationship
        +bool VerifiedByDesk
        +bool CreatedByGuardian
        +Guid VerifiedByUserId
        +Guid? VerifiedAtTenantId
        +DateTimeOffset VerifiedAtUtc
        +DateTimeOffset? EndedAtUtc
        +LinkAtDesk(...)$ PatientGuardianship
        +CreateByGuardian(...)$ PatientGuardianship
        +End(byUserId, reason, now)
    }

    class IPatientGuardianshipReader {
        <<interface>>
        +IsGuardianOfAsync(guardianPatientId, dependentPatientId) bool
        +IsDeskVerifiedGuardianOfAsync(guardianPatientId, dependentPatientId) bool
        +GetDependentIdsAsync(guardianPatientId) Guid[]
    }

    class PatientNotificationFanOut {
        +DispatchAsync(patientId, type, title, message, guardianMessage, metadataJson)
        +DependentOf(metadataJson)$ Guid?
    }

    class PatientActor {
        +ResolveAsync(dependentPatientId) Guid?
        +CanActForAsync(patientId) bool
        +AuditIfDependentAsync(...)
    }

    class RegisteredDevice {
        +DeviceKind Kind
    }

    class IQueueDisplayDeviceAuthenticator {
        <<interface>>
        +AuthenticateAsync(rawKey) QueueDisplayCredential
    }

    PatientIdentityProtector --> LookupHasher
    PatientIdentityProtector --> IFieldEncryptor
    PatientIdentityProtector ..> ProtectedIdentifier
    PatientIdentityBackfill --> PatientIdentityProtector
    Patient ..> ProtectedIdentifier
    PatientGuardianship --> Patient : guardian and dependent
    PatientGuardianshipReader ..|> IPatientGuardianshipReader
    PatientActor --> IPatientGuardianshipReader
    PatientNotificationFanOut --> NotificationDispatcher
    PatientNotificationFanOut --> PatientGuardianship : open links
    QueueDisplayDeviceAuthenticator ..|> IQueueDisplayDeviceAuthenticator
    QueueDisplayDeviceAuthenticator --> RegisteredDevice
```

Enums: `GuardianRelationship` (`Parent`, `LegalGuardian`), `DeviceKind` (`Workstation`, `QueueDisplay`). `PatientActor` (HospitalBookings) resolves the patient an app request acts for (the caller or a linked dependent) and audits `ActForDependent` and `ReadDependentRecord`. No new integration events. Task 16b: `PatientGuardianship.CreateByGuardian` (a child added by the guardian in the app; `Patient.RegisterByGuardian`, `PatientConsent.GrantByGuardian` with `ConsentMethod.GuardianApp`), `IsDeskVerifiedGuardianOfAsync` (used by Inpatient), and `PatientNotificationFanOut` (Core), which the booking notification handlers use to reach every guardian with an open link; audit action `AddDependentByGuardian`.

## Price lists, charge items and the chargeable-service contract (task 19, `Erp.Modules.Accounting`)

```mermaid
classDiagram
    class BillableService {
        <<Accounting, reference data>>
        +Guid TenantId
        +string ServiceType
        +string Code
        +string Name
        +string? NameAr
        +BillingUnit Unit
        +Guid? DoctorUserId
        +Guid? DepartmentId
        +string? TaxCategory
        +bool IsActive
        +Create(...)$ BillableService
        +Update(name, nameAr, unit, taxCategory, isActive, by, now)
    }
    class Payer {
        <<Accounting, reference data>>
        +Guid TenantId
        +string Name
        +PayerType PayerType
        +bool IsActive
    }
    class PriceList {
        <<Accounting aggregate, xmin>>
        +Guid TenantId
        +PriceListKind Kind
        +Guid? PayerId
        +Guid? BranchId
        +string Currency
        +bool IsDefault
        +PriceListStatus Status
        +SetPrice(current, service, unitPrice, by, reason, now) PriceListItem?
        +MakeDefault(by, now)
        +ClearDefault(by, now)
        +Archive(by, reason, now)
    }
    class PriceListItem {
        <<Accounting, history row>>
        +Guid PriceListId
        +Guid BillableServiceId
        +decimal UnitPrice
        +DateTimeOffset ValidFromUtc
        +DateTimeOffset? ValidToUtc
        +Guid ChangedByUserId
        +string? ChangeReason
    }
    class ChargeItem {
        <<Accounting, projection of events>>
        +Guid Id
        +int ContractVersion
        +string EncounterType
        +Guid EncounterId
        +string ServiceType
        +decimal Quantity
        +decimal UnitPrice
        +decimal? ListUnitPrice
        +decimal Amount
        +string? PriceSource
        +string SettlementStatus
        +ChargeItemStatus Status
        +FromEvent(normalized, eventId, now)$ ChargeItem
        +Void(reasonCode, by, at)
    }
    class ChargeItemVoid {
        <<Accounting, kept void>>
        +Guid ChargeItemId
        +string ReasonCode
    }
    class PatientAccountEntry {
        <<Accounting, deposits; writer in task 17>>
        +AccountEntryType EntryType
        +decimal Amount
    }
    class IRunningBillReader {
        <<interface, SharedKernel, task 26c>>
        +GetUnpaidOnAccountTotalAsync(tenantId, encounterType, encounterId, ct) decimal
    }
    class RunningBillReader
    class PatientRecordMove {
        <<SharedKernel Patients, one table per module schema>>
        +Guid MergeId
        +string EntityType
        +Guid EntityId
        +Guid SourcePatientId
        +Guid TargetPatientId
        +DateTimeOffset? RevertedAtUtc
    }
    class PatientSummaryMergeEntry {
        <<Core, task 26c>>
        +Guid MergeId
        +Guid TargetPatientId
        +string ListName
        +string ElementJson
        +DateTimeOffset? RevertedAtUtc
    }
    class IPriceListReader {
        <<interface, SharedKernel Billing>>
        +GetPriceAsync(PriceQuery, ct) PriceQuote?
        +GetPricesAsync(queries, ct) IReadOnlyList
        +PayerExistsAsync(tenantId, payerId, ct) bool
    }
    class PriceListReader {
        <<Accounting, per-instance PriceCache>>
    }
    class ChargeableServiceContract {
        <<SharedKernel Billing>>
        +CurrentVersion = 2
        +Normalize(evt)$ NormalizedChargeItem
    }
    class ChargeableServiceRenderedIntegrationEvent {
        <<integration event, version 2>>
        +int ContractVersion
        +Guid? ChargeItemId
        +string ServiceType
        +string? ServiceCode
        +string? EncounterType
        +Guid? EncounterId
        +decimal? Quantity
        +decimal? UnitPrice
        +decimal? ListUnitPrice
        +decimal Price
        +string? PriceSource
        +string? SettlementStatus
    }
    class ChargeableServiceVoidedIntegrationEvent {
        <<integration event>>
        +Guid ChargeItemId
        +string SourceModule
        +Guid TenantId
        +string ReasonCode
        +Guid? VoidedByUserId
        +DateTimeOffset VoidedAtUtc
    }
    class OutpatientCharges {
        <<HospitalBookings>>
        +Rendered(booking, tenantId, at, pricing)$
        +Refunded(bookingId, tenantId, by, at)$
    }

    PriceList "1" --> "*" PriceListItem
    PriceListItem --> BillableService
    PriceList --> Payer : payer lists
    PriceListReader ..|> IPriceListReader
    PriceListReader --> PriceList
    RunningBillReader ..|> IRunningBillReader
    RunningBillReader --> ChargeItem
    ChargeItem ..> ChargeableServiceContract : normalized by
    ChargeItem ..> ChargeableServiceRenderedIntegrationEvent : built from
    ChargeItemVoid ..> ChargeableServiceVoidedIntegrationEvent : recorded from
    OutpatientCharges ..> ChargeableServiceRenderedIntegrationEvent : publishes
    OutpatientCharges ..> ChargeableServiceVoidedIntegrationEvent : publishes on refund
```

Enums: `PriceListKind` (`SelfPay`, `Payer`), `PriceListStatus` (`Active`, `Archived`), `PayerType` (`Insurance`, `Corporate`, `Government`), `BillingUnit` (`PerVisit`, `PerDay`, `PerProcedure`, `PerUnit`, `PerDose`), `ChargeItemStatus` (`Active`, `Voided`), `AccountEntryType` (`Deposit`, `DepositRefund`). SharedKernel string constants: `ChargeableServiceTypes` (`OutpatientExamination`, `InpatientAdmissionFee`, `InpatientStay`, `InpatientProcedure`, `InpatientMedication`, `Consumable`; `IsClinicallyNamed` for procedures and medicines), `ChargePriceSources` (`PriceList`, `SlotFee`, `Override`, `Free`, `Unpriced`), `ChargeSettlementStatuses` (`PaidAtPointOfService`, `OnAccount`), `EncounterTypes` (`Outpatient`, `Inpatient`), `ServiceUnitTypes` (`Department`, `Ward`), `ChargeVoidReasons` (`Refunded`, `Cancelled`, `Corrected`). `PractitionerScheduleSlot` gained `FeePriceListItemId`, `FeeServiceCode` and `FeeServiceName` (where a fee taken from the price list came from). Handlers: `ChargeableServiceRenderedHandler`, `ChargeableServiceVoidedHandler` (Accounting inbox, per-item advisory lock). Guard: `AccountingAccessGuard`.

## Inpatient core (task 17, `Erp.Modules.Inpatient`)

Built as in the planned diagram "Inpatient core (task 17)" below, with these differences:
- `Bed`: `Reserve` and `ReleaseReservation` exist but no route uses them yet; `Occupy(admissionId, requestId, by, now)`, `Vacate(needsCleaning, by, reason, now)`, `SetActive` (`BED_IN_USE`). Each change returns a `BedStatusHistory` row.
- `AdmissionRequest`: `AdmissionType` (`Elective`, `Emergency`) replaces the priority; `Create`, `MarkAdmitted`, `Cancel`, `Expire`, `ReserveBed`, `ReleaseBed`.
- `Admission`: `Admit(...)`, `Transfer`, `ChangeAttending`, `AddCareTeamMember`, `RemoveCareTeamMember`, `OrderDischarge`, `WithdrawDischargeOrder`, `WriteSummary(version, content, doctor, now)`, `Discharge(requestedType, at, by, role, now)` (role rules for AMA and death), `CancelAsError(reason, window, hasClinicalRecord, ...)`, `StayAt(instant)`, `IsClinicianOnTeam`. New child records (stays, care team rows, history, summaries) are collected in `NewRecords` and stored by the caller in the same transaction.
- `InpatientSettings`: `CensusLocalTime`, `MinimumChargedDays`, `RequireElectiveDeposit` (no shift pattern yet). `RoomType.ElectiveDepositAmount`.
- Services: `InpatientAccessGuard`, `InpatientCharges` (stay days, admission fee, voids), `StayCensusRunner` and `StayCensusService`, `InpatientCashDrawerSource` (`ICashDrawerCollectionSource`), `InpatientSequences` and `InpatientLocks`.
- Not built: `WardShiftAssignment`, `InpatientCareRelationshipSource`, `BedReservationExpiryService`.

Shared contracts built in task 17 (SharedKernel): `IOutpatientEncounterReader` with `OutpatientEncounterInfo` (HospitalBookings `OutpatientEncounterReader`); `ICashDrawerDirectory` (HospitalBookings `CashDrawerDirectory`) and `ICashDrawerCollectionSource` with `CashDrawerSourceTotals`, `CashDrawerSourceLine` (Inpatient); `IUserLookupService.GetPatientBasicsAsync` with `PatientBasicInfo` (Core); events `AdmissionRequestedIntegrationEvent`, `PatientAdmittedIntegrationEvent`, `DischargeOrderedIntegrationEvent`, `InpatientDischargedIntegrationEvent` (Core notifications and file opening), `PatientDepositRecordedIntegrationEvent`, `PatientDepositRefundedIntegrationEvent` (Accounting `PatientDepositHandlers`). Still planned: `ICareRelationshipSource`, `ICareRelationshipReader`, `PatientTransferredIntegrationEvent`, `AdmissionRequestExpiredIntegrationEvent`.

## Inpatient clinical chart (task 18, `Erp.Modules.Inpatient`)

```mermaid
classDiagram
    class ClinicalRecord {
        <<abstract>>
        +Guid TenantId
        +Guid AdmissionId
        +Guid PatientId
        +Guid AuthorUserId
        +string AuthorRole
        +Guid? DeviceId
        +DateTimeOffset? RecordedOnDeviceAtUtc
        +Guid? CorrectsRecordId
        +ClinicalCorrectionKind? CorrectionKind
        +string? CorrectionReason
        +bool IsEnteredInError
    }
    class VitalSignsRecord {
        +VitalSignsValues Values
        +int? EarlyWarningScore
        +EarlyWarningBand? EarlyWarningBand
        +string? NotScoredReason
        +Record(...)$ VitalSignsRecord
        +ApplyScore(EarlyWarningResult)
        +NotScored(reason)
    }
    class EarlyWarningAlert {
        +EarlyWarningBand Band
        +int Score
        +DateTimeOffset? AcknowledgedAtUtc
        +Open(admission, vitals, result, now)$ EarlyWarningAlert
        +Acknowledge(by, note, now)
    }
    class MedicationOrder {
        +MedicationScheduleType ScheduleType
        +MedicationOrderStatus Status
        +bool IsHighAlert
        +string? PriceListCode
        +DateTimeOffset? EffectiveEndUtc
        +Create(...)$ MedicationOrder
        +Discontinue(by, reason, now)
    }
    class MedicationAdministration {
        +Guid? DoseId
        +AdministrationOutcome Outcome
        +bool RecordedOffline
        +bool PossibleDuplicate
        +bool DuplicateAcknowledged
        +bool CountsAsGiven
    }
    class MedicationSafetyFlag {
        +string Kind
        +Raise(administration, kind, now)$ MedicationSafetyFlag
        +Review(by, outcome, now)
    }
    class ClinicalNote {
        +ClinicalNoteKind Kind
        +string Text
    }
    class ProcedureRecord {
        +string ServiceCode
        +Guid PerformedByUserId
    }
    class ConsumableUsage {
        +string ServiceCode
        +decimal Quantity
    }
    class WardTask {
        +WardTaskStatus Status
        +Complete(by, now)
        +Cancel(by, reason, now)
    }
    class HandoverSession {
        +HandoverStatus Status
        +Guid OutgoingNurseUserId
        +Guid ReceivingNurseUserId
        +ReplaceEntries(entries, by, now)
        +Give(by, now)
        +Acknowledge(by, note, now)
    }
    class HandoverEntry {
        +string? Situation
        +string? Background
        +string? Assessment
        +string? Recommendation
    }
    ClinicalRecord <|-- VitalSignsRecord
    ClinicalRecord <|-- MedicationAdministration
    ClinicalRecord <|-- ClinicalNote
    ClinicalRecord <|-- ProcedureRecord
    ClinicalRecord <|-- ConsumableUsage
    VitalSignsRecord "1" --> "0..1" EarlyWarningAlert
    MedicationOrder "1" --> "*" MedicationAdministration
    MedicationAdministration "1" --> "0..1" MedicationSafetyFlag
    HandoverSession "1" *-- "*" HandoverEntry
```

Services: `EarlyWarningScoring` (NEWS2 defaults, `Score(values)`, `Escalates(band)`), `MedicationSchedule` (`Doses(order, from, to, zone)`, `FindDose`, `Status`, deterministic `DoseId`), `InpatientCareAccess` (`CanReadChart`, `CanRecordCare`, `CanOrder`), `InpatientLocks.LockMedicationOrderAsync`. `Admission` gains `EarlyWarningExclusionReason`, `SetEarlyWarningExclusion`, `IsPrimaryNurse`. SharedKernel events: `EarlyWarningEscalatedIntegrationEvent`, `MedicationDuplicateFlaggedIntegrationEvent`, `HandoverPendingIntegrationEvent` (Core `InpatientNotificationHandlers`). Not built from the planned diagram: `EarlyWarningPolicy`, `MedicationDose` (derived instead), `DoseScheduleService`, the downtime report.

## Planned classes (Phase 4 design, not built)

Status: design from task 08-design-phase4. The classes of every Phase 4 slice, task 15 included, are built and shown in the diagrams above. Aggregates own their state transitions; no endpoint sets a status field directly.

The task 12 integration events (`ConsultantStatusChangedIntegrationEvent`, `ConsultationCompletedIntegrationEvent`) are built and shown in the diagram above.

## Planned classes (Inpatient and price lists design, task 16, not built)

Status: design from task 16-design-inpatient; slice 19 is built (section "Price lists, charge items and the chargeable-service contract (task 19)" above), slices 17 and 18 are built in part (sections "Inpatient core (task 17)" and "Inpatient clinical chart (task 18)" above). Slices: 19 (Accounting foundation and contracts, built), 17 (Inpatient core), 18 (Inpatient clinical). Behavior: `docs/Architecture.md` section 10. Aggregates own their invariants and state transitions; no endpoint sets a status field directly. Clinical records are append-only: corrections are new records.

### Inpatient core (task 17)

```mermaid
classDiagram
    class Ward {
        <<Inpatient, reference data>>
        +Guid TenantId
        +Guid BranchId
        +string Code
        +WardType WardType
        +GenderPolicy GenderPolicy
        +bool IsActive
    }
    class Room {
        <<Inpatient, reference data>>
        +Guid WardId
        +Guid RoomTypeId
        +string Code
    }
    class RoomType {
        <<Inpatient, reference data>>
        +string Code
        +string Name
    }
    class Bed {
        <<Inpatient aggregate>>
        +Guid RoomId
        +string Label
        +BedStatus Status
        +Guid? ReservedForRequestId
        +DateTimeOffset? ReservedUntilUtc
        +Guid? CurrentAdmissionId
        +Reserve(requestId, until, by, now)
        +ReleaseReservation(by, reason, now)
        +Occupy(admissionId, requestId, now)
        +Vacate(now)
        +MarkClean(by, now)
        +TakeOutOfService(by, reason, now)
        +ReturnToService(by, now)
    }
    class AdmissionRequest {
        <<Inpatient aggregate>>
        +Guid PatientId
        +AdmissionSourceType SourceType
        +Guid? SourceBookingId
        +Guid AttendingDoctorUserId
        +AdmissionType AdmissionType
        +string? ClinicalReason
        +Guid? PayerId
        +AdmissionRequestStatus Status
        +Create(...)$
        +ReserveBed(bed, until, by, now)
        +ReleaseBed(by, reason, now)
        +MarkAdmitted(admissionId, now)
        +Cancel(by, reason, now)
        +Expire(now)
    }
    class Admission {
        <<Inpatient aggregate>>
        +Guid TenantId
        +Guid BranchId
        +Guid PatientId
        +string AdmissionNumber
        +Guid AttendingDoctorUserId
        +Guid CurrentBedId
        +Guid? PayerId
        +AdmissionStatus Status
        +DischargeType? DischargeType
        +Admit(request or direct, bed, number, by, now)$
        +Transfer(toBed, reason, by, now)
        +ChangeAttending(doctorId, by, now)
        +AddCareTeamMember(userId, role, by, now)
        +RemoveCareTeamMember(memberId, by, now)
        +OrderDischarge(type, summary, by, now)
        +WithdrawDischargeOrder(by, now)
        +Discharge(at, by, role, now)
        +CancelAsError(reason, by, hasClinicalRecords, now)
        +HasCareRelationship(userId, role, wardShifts, now) bool
    }
    class BedStay {
        <<Inpatient>>
        +Guid BedId
        +string RoomTypeCode
        +DateTimeOffset StartedAtUtc
        +DateTimeOffset? EndedAtUtc
        +BedStayEndReason? EndReason
    }
    class AdmissionCareTeamMember {
        <<Inpatient>>
        +Guid UserId
        +CareTeamRole Role
        +DateTimeOffset? RemovedAtUtc
    }
    class AdmissionHistory {
        <<Inpatient, immutable>>
        +AdmissionHistoryAction Action
        +Guid ActorUserId
        +string ActorRole
    }
    class DischargeSummary {
        <<Inpatient, versioned>>
        +int Version
        +string PrimaryDiagnosisCode
        +string Summary
        +List DischargeMedications
    }
    class StayChargeDay {
        <<Inpatient>>
        +Guid AdmissionId
        +DateOnly StayDate
        +string RoomTypeCode
        +bool IsMinimumDay
    }
    class AdmissionDeposit {
        <<Inpatient, append-only>>
        +decimal Amount
        +DepositMethod Method
        +string ReceiptNumber
        +Guid? CashDrawerShiftId
    }
    class AdmissionDepositRefund {
        <<Inpatient, append-only>>
        +decimal Amount
        +string Reason
    }
    class WardShiftAssignment {
        <<Inpatient>>
        +Guid WardId
        +Guid NurseUserId
        +DateOnly ShiftDate
        +string ShiftCode
        +bool IsInCharge
        +Covers(now, grace) bool
    }
    class InpatientSettings {
        <<Inpatient, per tenant>>
        +List~ShiftDefinition~ Shifts
        +TimeOnly CensusLocalTime
        +int MinimumChargedDays
    }
    class InpatientAccessGuard {
        <<Inpatient service>>
        +OwnsWard(ward) bool
        +Forbidden(...)$
    }
    class InpatientCareRelationshipSource {
        <<Inpatient, ICareRelationshipSource>>
    }
    class StayCensusService {
        <<Inpatient background job>>
        +RunAsync(now)
    }
    class BedReservationExpiryService {
        <<Inpatient background job>>
    }

    Ward "1" --> "*" Room
    Room "1" --> "*" Bed
    Room --> RoomType
    Admission "1" --> "*" BedStay
    Admission "1" --> "*" AdmissionCareTeamMember
    Admission "1" --> "*" AdmissionHistory
    Admission "1" --> "0..1" DischargeSummary
    Admission "1" --> "*" StayChargeDay
    Admission "1" --> "*" AdmissionDeposit
    Admission "1" --> "*" AdmissionDepositRefund
    AdmissionRequest --> Admission : becomes
    Ward "1" --> "*" WardShiftAssignment
    StayCensusService --> StayChargeDay
```

Enums (task 17): `BedStatus` (`Available`, `Reserved`, `Occupied`, `Cleaning`, `OutOfService`); `WardType` (`General`, `Surgical`, `Medical`, `Pediatric`, `Maternity`, `IntensiveCare`, `Isolation`, `Emergency`, `Other`); `GenderPolicy` (`Mixed`, `Male`, `Female`); `AdmissionSourceType` (`OutpatientBooking`, `Direct`); `AdmissionType` (`Elective`, `Emergency`; decides the optional elective deposit rule); `AdmissionRequestStatus` (`Pending`, `BedReserved`, `Admitted`, `Cancelled`, `Expired`); `AdmissionStatus` (`Admitted`, `DischargeOrdered`, `Discharged`, `Cancelled`); `DischargeType` (`Routine`, `TransferToOtherFacility`, `AgainstMedicalAdvice`, `Death`); `CareTeamRole` (`Attending`, `Consulting`, `PrimaryNurse`); `BedStayEndReason` (`Transfer`, `Discharge`, `Cancelled`); `DepositMethod` (`Cash`, `Card`, `POS`, `BankTransfer`); `AdmissionHistoryAction` (`Admitted`, `Transferred`, `AttendingChanged`, `CareTeamChanged`, `DischargeOrdered`, `DischargeWithdrawn`, `Discharged`, `Cancelled`).

### Inpatient clinical records (task 18)

```mermaid
classDiagram
    class ClinicalRecord {
        <<abstract, append-only>>
        +Guid AdmissionId
        +Guid RecordedByUserId
        +string RecordedByRole
        +Guid? DeviceId
        +DateTimeOffset RecordedOnDeviceAtUtc
        +Guid? CorrectsRecordId
        +CorrectionReason? CorrectionReason
    }
    class VitalSignsRecord {
        +int? RespirationRate
        +int? SpO2
        +bool? OnOxygen
        +int? SystolicPressure
        +int? Pulse
        +Consciousness? Consciousness
        +decimal? TemperatureCelsius
        +EarlyWarningResult? Score
    }
    class EarlyWarningPolicy {
        <<Inpatient, versioned config>>
        +string Scheme
        +int Version
        +string? ReviewedByName
        +Score(vitals, spo2Scale) EarlyWarningResult
    }
    class EarlyWarningResult {
        <<value object>>
        +bool Applicable
        +int Total
        +RiskBand Band
        +bool SingleParameterRed
        +string SchemeVersion
    }
    class EarlyWarningAlert {
        <<Inpatient aggregate>>
        +RiskBand Band
        +DateTimeOffset? AcknowledgedAtUtc
        +Acknowledge(doctorId, note, now)
    }
    class MedicationOrder {
        <<Inpatient aggregate>>
        +string DrugName
        +decimal DoseAmount
        +string DoseUnit
        +MedicationRoute Route
        +MedicationScheduleType ScheduleType
        +bool IsHighAlert
        +bool IsTimeCritical
        +string? PriceListCode
        +MedicationOrderStatus Status
        +Create(...)$
        +Discontinue(by, reason, now)
        +ScheduledTimes(from, to, timeZone) IEnumerable
        +CheckAdministration(existing, at, isOnline) AdministrationCheck
    }
    class MedicationDose {
        <<Inpatient>>
        +Guid OrderId
        +DateTimeOffset ScheduledAtUtc
        +DeriveStatus(administrations, now, windows) DoseStatus
    }
    class MedicationAdministration {
        +Guid OrderId
        +Guid? DoseId
        +AdministrationOutcome Outcome
        +Guid? WitnessUserId
        +bool RecordedOffline
        +bool PossibleDuplicate
    }
    class MedicationSafetyFlag {
        <<Inpatient aggregate>>
        +SafetyFlagKind Kind
        +Review(by, outcome, now)
    }
    class ProcedureRecord {
        +string ServiceCode
        +Guid PerformedByUserId
    }
    class ConsumableUsage {
        +string ServiceCode
        +decimal Quantity
    }
    class ClinicalNote {
        +ClinicalNoteType NoteType
        +string Text
    }
    class WardTask {
        <<Inpatient aggregate>>
        +string Title
        +DateTimeOffset DueAtUtc
        +WardTaskStatus Status
        +Complete(by, now)
        +Cancel(by, reason, now)
    }
    class HandoverSession {
        <<Inpatient aggregate>>
        +Guid WardId
        +Guid ReceivingNurseUserId
        +HandoverStatus Status
        +Give(by, now)
        +Acknowledge(by, now)
    }
    class HandoverEntry {
        +Guid AdmissionId
        +string Situation
        +string Background
        +string Assessment
        +string Recommendation
    }
    class DoseScheduleService {
        <<Inpatient background job>>
    }

    ClinicalRecord <|-- VitalSignsRecord
    ClinicalRecord <|-- MedicationAdministration
    ClinicalRecord <|-- ProcedureRecord
    ClinicalRecord <|-- ConsumableUsage
    ClinicalRecord <|-- ClinicalNote
    VitalSignsRecord --> EarlyWarningResult
    EarlyWarningPolicy ..> EarlyWarningResult : computes
    VitalSignsRecord --> EarlyWarningAlert : escalates
    MedicationOrder "1" --> "*" MedicationDose
    MedicationOrder "1" --> "*" MedicationAdministration
    MedicationAdministration --> MedicationSafetyFlag : possible duplicate
    HandoverSession "1" --> "*" HandoverEntry
    DoseScheduleService --> MedicationDose
```

Enums (task 18): `Consciousness` (`Alert`, `NewConfusion`, `Voice`, `Pain`, `Unresponsive`); `SpO2Scale` (`Scale1`, `Scale2`); `RiskBand` (`Low`, `LowMedium`, `Medium`, `High`); `MedicationRoute` (`Oral`, `Intravenous`, `Intramuscular`, `Subcutaneous`, `Topical`, `Inhaled`, `Rectal`, `Sublingual`, `Other`); `MedicationScheduleType` (`Scheduled`, `Prn`, `Once`); `MedicationOrderStatus` (`Active`, `Discontinued`, `Completed`); `DoseStatus` (derived: `Upcoming`, `Due`, `Overdue`, `Given`, `Held`, `Refused`, `NotAvailable`, `Cancelled`); `AdministrationOutcome` (`Given`, `Held`, `Refused`, `NotAvailable`); `SafetyFlagKind` (`DuplicateDose`, `PrnInterval`, `PrnMaxDoses`); `ClinicalNoteType` (`Nursing`, `DoctorProgress`); `WardTaskStatus` (`Open`, `Done`, `Cancelled`); `HandoverStatus` (`Draft`, `Given`, `Acknowledged`); `CorrectionReason` (`EnteredInError`, `Amended`).

### Shared contracts for Inpatient (task 17; the task 19 price list classes are built, see "Price lists, charge items and the chargeable-service contract (task 19)" above)

```mermaid
classDiagram
    class IOutpatientEncounterReader {
        <<interface, SharedKernel>>
        +GetEncounterAsync(bookingId, ct) OutpatientEncounterInfo?
    }
    class ICareRelationshipSource {
        <<interface, SharedKernel>>
        +string Module
        +HasActiveCareRelationshipAsync(patientId, staffUserId, role, tenantId, ct) bool
    }
    class ICareRelationshipReader {
        <<SharedKernel composite>>
        +HasActiveCareRelationshipAsync(...) bool
    }
    class ICashDrawerDirectory {
        <<interface, SharedKernel>>
        +GetOpenShiftIdAsync(cashierUserId, branchId, ct) Guid?
    }
    class ICashDrawerCollectionSource {
        <<interface, SharedKernel>>
        +GetShiftTotalsAsync(shiftId, ct) CashDrawerTotals
    }

    ICareRelationshipReader --> ICareRelationshipSource : any grants
```

The task 19 enums and constants (`PriceListKind`, `PayerType`, `BillingUnit`, `ChargeItemStatus`, `AccountEntryType`, `ChargeableServiceTypes`, `ChargePriceSources`, `ChargeSettlementStatuses`, `EncounterTypes`) are built (section above).

Integration events: listed in `docs/Architecture.md` section 10.14.

## Planned classes (Pharmacy marketplace design, task 20, not built)

Design for `Erp.Modules.PharmacyMarketplace` (`docs/Architecture.md` section 11, tables in `docs/ERD.md` "Planned tables (Pharmacy marketplace design, task 20)"). Rich aggregates own the partner lifecycle, the catalog version, the order and the payout; branches, hours, staff profiles, products and offers are plain CRUD with validators.

### Partners and catalog (task 21)

```mermaid
classDiagram
    class PharmacyPartner {
        <<aggregate>>
        +Guid Id (= TenantId)
        +PharmacyPartnerStatus Status
        +bool AcceptsCash
        +decimal CashDebtLimit
        +SubmitForReview(documents, branches, hasRate)
        +Verify(actor)
        +Reject(reason, actor)
        +Suspend(reason, actor)
        +Reinstate(actor)
        +MarkDocumentsExpired()
        +CanReceiveOrders() bool
    }
    class PharmacyBranch {
        +Guid PartnerId
        +double Latitude
        +double Longitude
        +decimal DeliveryRadiusKm
        +decimal DeliveryFee
        +decimal MinimumOrderAmount
        +bool PickupAllowed
        +bool IsVerified
        +IsOpenAt(localTime, hours) bool
        +Covers(lat, lng) bool
    }
    class PharmacyDocument {
        +PharmacyDocumentType Type
        +Guid? BranchId
        +DateOnly ExpiresOn
        +DocumentReviewStatus ReviewStatus
        +Approve(actor)
        +Reject(reason, actor)
    }
    class PharmacyStaffProfile {
        +Guid UserId
        +string Role
        +string? SyndicateNumber
    }
    class DrugCatalogVersion {
        <<aggregate>>
        +CatalogVersionStatus Status
        +bool IsDevelopmentData
        +Stage(snapshot, currentItems)
        +Publish(actor)
        +Discard(actor)
    }
    class DrugCatalogItem {
        +string RegistrationNumber
        +string TradeName
        +string ActiveIngredients
        +bool IsPrescriptionOnly
        +bool IsControlled
        +bool IsColdChain
        +decimal? OfficialPrice
        +CatalogItemStatus Status
        +IsOrderableOnline() bool
    }
    class PharmacyOffer {
        +OfferKind Kind
        +Guid? CatalogItemId
        +Guid? ProductId
        +decimal Price
        +bool InStock
        +CapToOfficialPrice(price)
    }
    class PharmacyProduct {
        +ProductCategory Category
        +string Name
        +bool IsHiddenByPlatform
    }
    class IDrugCatalogSource {
        <<interface, SharedKernel>>
        +string SourceName
        +bool IsDevelopmentData
        +FetchSnapshotAsync(ct) DrugCatalogSnapshot
    }
    class DevelopmentDrugCatalogSource {
        <<Development and tests only>>
    }
    class IPharmacyPartnerReader {
        <<interface, SharedKernel>>
        +ListSubscribersAsync(query, ct) PagedResult
        +CountByStatusAsync(ct)
    }
    class PharmacyAccessGuard {
        <<scoped>>
        +RequirePartnerStaffAsync(partnerId, roles, ct)
        +RequireOrderParticipantAsync(orderId, ct)
    }

    PharmacyPartner "1" --> "*" PharmacyBranch
    PharmacyPartner "1" --> "*" PharmacyDocument
    PharmacyPartner "1" --> "*" PharmacyStaffProfile
    PharmacyPartner "1" --> "*" PharmacyProduct
    PharmacyBranch "1" --> "*" PharmacyOffer
    PharmacyOffer --> DrugCatalogItem
    PharmacyOffer --> PharmacyProduct
    DrugCatalogVersion ..> DrugCatalogItem : publishes
    DevelopmentDrugCatalogSource ..|> IDrugCatalogSource
```

Enums: `PharmacyPartnerStatus` (`PendingDocuments`, `UnderReview`, `Active`, `Rejected`, `Suspended`, `DocumentsExpired`), `PharmacyDocumentType` (`CommercialRegistration`, `TaxCard`, `EdaPharmacyLicense`, `PharmacistInChargeSyndicateCard`), `DocumentReviewStatus` (`Pending`, `Approved`, `Rejected`), `CatalogVersionStatus` (`Staged`, `Published`, `Discarded`, `Superseded`), `CatalogImportOutcome` (`New`, `Changed`, `PriceChanged`, `Unchanged`, `Withdrawn`, `Invalid`), `CatalogItemStatus` (`Active`, `Withdrawn`), `OfferKind` (`CatalogItem`, `Product`), `ProductCategory` (`SkinCare`, `Cosmetics`, `Supplements`, `BabyCare`, `MedicalDevices`, `MedicalSupplies`, `PersonalCare`, `Other`). SharedKernel constants: `Roles.PharmacyOwner`, `Roles.PharmacyPharmacist`, `Roles.PharmacyAssistant`, `ModuleNames.PharmacyMarketplace`, `MediaScopeTypes.PharmacyDocuments`, `PharmacyProducts`, `PharmacyOrder`. Records: `DrugCatalogSnapshot(SourceName, SourceVersionLabel, EffectiveDate, IsDevelopmentData, Records)`, `DrugCatalogRecord(RegistrationNumber, TradeName, ActiveIngredients, Strength, DosageForm, PackSize, Manufacturer, IsOtc, IsControlled, ControlledSchedule, IsColdChain, OfficialPrice)`.

### Orders and money (task 22)

```mermaid
classDiagram
    class PharmacyOrder {
        <<aggregate>>
        +string OrderNumber
        +Guid PatientId
        +Guid RequestedByUserId
        +PharmacyOrderSource Source
        +PharmacyOrderStatus Status
        +PaymentMethod PaymentMethod
        +decimal Total
        +decimal CommissionPercent
        +AddLine(line)
        +Submit(branch, fulfillment, payment, consent, now)
        +MapLine(lineId, catalogItem, actor)
        +ProposeChanges(changes, actor)
        +ApproveChanges(patient)
        +DeclineChanges(patient)
        +Accept(pharmacist, deliveryFee, commissionPercent, now)
        +Reject(reasonCode, text, pharmacist)
        +ExpireRouting(now)
        +MarkPaid(payment)
        +StartPreparing()
        +SendOut()
        +MarkReadyForPickup()
        +Complete(originalSeen, actor)
        +Cancel(by, reason)
        +FailDelivery(reason)
    }
    class PharmacyOrderLine {
        +OrderLineKind Kind
        +string RequestedText
        +Guid? PrescriptionItemId
        +Guid? CatalogItemId
        +Guid? ProductId
        +int Quantity
        +decimal UnitPrice
        +OrderLineStatus LineStatus
    }
    class PharmacyOrderRouting {
        +Guid BranchId
        +int Attempt
        +DateTimeOffset ConsentedAtUtc
        +RoutingOutcome Outcome
    }
    class PharmacyOrderHistory {
        <<immutable>>
    }
    class PrescriptionFill {
        +string SourceModule
        +Guid PrescriptionItemId
        +Release(now)
    }
    class PharmacyOrderPayment {
        +PaymentStatus Status
        +decimal Amount
        +ClaimRefund() bool
    }
    class PharmacyLedgerEntry {
        <<append-only>>
        +PharmacyLedgerEntryType EntryType
        +decimal Amount
        +LedgerEntryState State
    }
    class PharmacyLedger {
        <<service>>
        +RecordCompletedOrderAsync(order, ct)
        +AvailableBalanceAsync(partnerId, ct) decimal
        +CashDebtAsync(partnerId, ct) decimal
        +IsCashPausedAsync(partnerId, ct) bool
        +RecordSettlementAsync(partnerId, amount, reference, actor, ct)
    }
    class PharmacyPayoutRunner {
        <<hosted, weekly>>
    }
    class PharmacyOrderTimerJob {
        <<hosted, every minute>>
    }
    class IPrescriptionReader {
        <<interface, SharedKernel composite>>
        +GetForPatientAsync(patientId, prescriptionId, ct) PrescriptionForOrdering?
        +ListForPatientAsync(patientId, ct)
    }
    class IPrescriptionSource {
        <<interface, SharedKernel>>
        +string SourceModule
    }
    class IPaymentGateway {
        <<interface, SharedKernel, existing>>
    }
    class IPayoutGateway {
        <<interface, SharedKernel, existing>>
    }
    class IFieldEncryptor {
        <<interface, SharedKernel, existing>>
    }

    PharmacyOrder "1" --> "*" PharmacyOrderLine
    PharmacyOrder "1" --> "*" PharmacyOrderRouting
    PharmacyOrder "1" --> "*" PharmacyOrderHistory
    PharmacyOrder "1" --> "0..1" PharmacyOrderPayment
    PharmacyOrderLine "1" --> "0..1" PrescriptionFill
    PharmacyLedger --> PharmacyLedgerEntry
    PharmacyPayoutRunner --> PharmacyLedger
    PharmacyPayoutRunner --> IPayoutGateway
    PharmacyPayoutRunner --> IFieldEncryptor
    PharmacyOrder ..> IPrescriptionReader : validated by handlers
    IPrescriptionReader --> IPrescriptionSource : HospitalBookings, Consultations
    PharmacyOrderPayment ..> IPaymentGateway
```

Enums: `PharmacyOrderSource` (`Prescription`, `PrescriptionPhoto`, `Products`), `PharmacyOrderStatus` (`Draft`, `AwaitingPharmacy`, `SubstitutionProposed`, `PharmacyChoiceRequired`, `Accepted`, `AwaitingPayment`, `Preparing`, `OutForDelivery`, `ReadyForPickup`, `Delivered`, `PickedUp`, `CancelledByPatient`, `CancelledByPharmacy`, `PaymentExpired`, `DeliveryFailed`, `PickupExpired`), `Fulfillment` (`Delivery`, `Pickup`), `PharmacyPaymentMethod` (`Cash`, `Card`), `OrderLineKind` (`CatalogItem`, `Product`, `ToBeConfirmed`), `OrderLineStatus` (`Requested`, `Confirmed`, `SubstitutionProposed`, `Removed`, `Unavailable`), `RoutingOutcome` (`Open`, `Accepted`, `Rejected`, `Expired`, `Declined`, `Cancelled`), `PharmacyRejectReason` (`OutOfStock`, `InvalidPrescription`, `PrescriptionUnreadable`, `OutsideDeliveryArea`, `Other`), `PharmacyLedgerEntryType` (`CardSale`, `CardCommission`, `CashCommission`, `RefundReversal`, `CommissionReversal`, `Payout`, `PayoutReturned`, `DebtSettlement`, `Adjustment`), `LedgerEntryState` (`Pending`, `Available`), `PharmacyPayoutStatus` (`Processing`, `Paid`, `Failed`, `RequiresManualReview`). Records: `PrescriptionForOrdering(PrescriptionId, SourceModule, Number, IssuedAtUtc, PatientId, PrescriberName, PrescriberSpecialty, Items)`, `PrescriptionItemForOrdering(ItemId, Name, Dosage, Frequency, Duration, Instructions)`.

Shared code moved to SharedKernel in task 22 (no behavior change): `PayoutSchedule` (week boundaries and run time) and `AppendOnlyTriggerSql` (the task 12 ledger trigger body, parameterized by table and allowed transition).

Integration events: listed in `docs/Architecture.md` section 11.12.

## Planned classes (Hospital pharmacy and inventory design, task 27, not built)

Design for `Erp.Modules.Pharmacy` (`docs/Architecture.md` section 12). Rich aggregates own every state transition; stores, suppliers and settings are plain CRUD.

```mermaid
classDiagram
    class Store {
        +Guid BranchId
        +StoreType Type
        +Guid? WardId
        +bool HoldsControlledDrugs
        +bool AllowsPatientIssue
    }
    class StockItem {
        +ItemKind Kind
        +Guid? DrugCatalogItemId
        +string BaseUnit
        +bool IsControlled
        +bool EmptyReturnRequired
        +string? ChargeServiceCode
        +decimal AverageCost
        +ToBase(unit, qty) decimal
        +ApplyReceiptCost(qty, unitCost)
    }
    class Batch {
        +string BatchNumber
        +DateOnly ExpiryDate
        +bool IsQuarantined
        +IsIssuable(today) bool
    }
    class StockService {
        +Decrement(store, item, qty, movement, source) BatchPick[]
        +Increment(store, item, batch, qty, movement, source)
    }
    class FefoPicker {
        +Pick(balances, qty, today) BatchPick[]
    }
    class PurchaseOrder {
        +PurchaseOrderStatus Status
        +Approve(user)
        +RegisterReceipt(lines)
        +Cancel(user)
    }
    class GoodsReceipt {
        +Post(user)
    }
    class Transfer {
        +TransferStatus Status
        +Dispatch(user)
        +Receive(user, lines)
        +Cancel(user)
    }
    class WardRequisition {
        +RequisitionStatus Status
        +Approve(user, lines, emptiesAvailable)
        +Dispatch(user)
        +Receive(user)
        +Reject(user, reason)
    }
    class PatientIssue {
        +Guid ChargeItemId
        +Return(qty, user)
        +Reverse(reason)
    }
    class EmptyReturn {
        +EmptyKind Kind
        +Confirm(pharmacist)
        +Dispute(pharmacist, reason)
    }
    class ControlledRegister {
        +Append(movement, witness) ControlledRegisterEntry
        +RecordBalanceCheck(counted, witness)
    }
    class StockCount {
        +StockCountStatus Status
        +EnterCount(lines)
        +Approve(user)
        +Reject(user, reason)
    }
    class StockAdjustment {
        +AdjustmentReason Reason
        +Approve(user)
        +Post()
    }
    class StockChargingPolicy
    class AdministrationDeductionHandler
    StockItem "1" --> "*" Batch
    Store "1" --> "*" StockBalance
    StockService --> FefoPicker
    GoodsReceipt --> StockService
    Transfer --> StockService
    WardRequisition --> StockService
    PatientIssue --> StockService
    StockCount --> StockService
    StockAdjustment --> StockService
    StockService --> ControlledRegister : controlled items
    AdministrationDeductionHandler --> StockService
    AdministrationDeductionHandler --> PatientIssue
    AdministrationDeductionHandler ..> IPriceListReader
    StockChargingPolicy ..|> IStockChargingPolicy
    StockItem ..> IDrugCatalogReader : medicines
```

Enums: `StoreType` (`MainStore`, `Pharmacy`, `WardStore`, `DepartmentStore`), `ItemKind` (`Medicine`, `MedicalSupply`), `StockMovementType` (ERD values), `PurchaseOrderStatus` (`Draft`, `Approved`, `PartiallyReceived`, `Received`, `Cancelled`), `TransferStatus` (`Draft`, `Dispatched`, `Received`, `Cancelled`), `RequisitionStatus` (`Submitted`, `Approved`, `Dispatched`, `Received`, `Rejected`), `EmptyKind` (`Empty`, `BrokenWitnessed`, `WastageWitnessed`), `StockCountStatus` (`Open`, `Counted`, `Approved`, `Rejected`), `AdjustmentReason` (`Damaged`, `Expired`, `Lost`, `FoundSurplus`, `DataCorrection`, `InTransitLoss`), `SupplierReturnReason` (`Expired`, `Damaged`, `Recall`, `WrongItem`).

SharedKernel contracts: `IDrugCatalogReader` (`SearchAsync`, `GetAsync(id)` returning `DrugCatalogItemSummary(Id, TradeName, Strength, DosageForm, IsControlled, IsPrescriptionOnly, Status)`); `IStockChargingPolicy.IsStockChargedAsync(tenantId, wardId, ct)` with a default `NotStockCharged` implementation registered when the module is absent; roles `PharmacyManager`, `HospitalPharmacist`, `StoreKeeper`. Integration events: `docs/Architecture.md` section 12.15.