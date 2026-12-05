# Healthcare ERP - Domain Class Diagram

```mermaid
classDiagram
    class Tenant {
        +Guid Id
        +string Name
        +TenantType TenantType
        +SubscriptionPlan SubscriptionPlan
        +SubscriptionStatus SubscriptionStatus
        +DateTimeOffset? SubscriptionExpiresAtUtc
        +bool IsActive
        +UpdateSubscription(status, plan, expiresAtUtc) void
        +SetActive(isActive) void
    }

    class AuditLog {
        +Guid Id
        +Guid? UserId
        +Guid? TenantId
        +string ModuleName
        +string EntityName
        +string EntityId
        +AuditActionType ActionType
        +string? Reason
        +DateTime OccurredAtUtc
    }

    class User {
        +Guid Id
        +Guid? TenantId
        +string Email
        +string PhoneNumber
        +string FullName
        +UserRole Role
        +bool IsActive
        +Create() User
        +SetActive(isActive) void
    }

    class RefreshToken {
        +Guid Id
        +Guid UserId
        +string TokenHash
        +DateTimeOffset ExpiresAtUtc
        +DateTimeOffset? RevokedAtUtc
        +bool IsActive
        +Create(userId) (RefreshToken, string)
        +Revoke() void
    }

    class Patient {
        +Guid Id
        +Guid UserId
        +string NationalId
        +DateOnly DateOfBirth
        +Gender Gender
        +BloodType BloodType
    }

    class PatientClinicalSummary {
        +Guid Id
        +Guid PatientId
        +string AllergiesJson
        +string ChronicConditionsJson
        +string ActiveMedicationsJson
        +string ActiveHerbalPrescriptionsJson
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
        +MarkAsPaid(txId) void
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
        +SubscriptionStatus SubscriptionStatus
        +DateTimeOffset? SubscriptionExpiresAtUtc
        +decimal ConsultationFee
        +bool IsAvailableForRequests
        +Approve() void
        +SetAvailability(isAvailable) void
        +UpdateSubscription(status, expiresAtUtc) void
        +HasActiveSubscription(utcNow) bool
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
        +Block() void
    }

    class Consultation {
        +Guid Id
        +Guid PatientId
        +Guid ConsultantProfileId
        +Guid? AvailabilitySlotId
        +DateTimeOffset? ScheduledStartUtc
        +DateTimeOffset? ScheduledEndUtc
        +decimal AgreedFeeAmount
        +ConsultationStatus Status
        +string? CancellationReason
        +DateTimeOffset? CancelledAtUtc
        +Guid? CancelledByUserId
        +Accept(agreedFee) void
        +Reject(reason) void
        +Expire() void
        +Confirm() void
        +ActivateChat() void
        +StartVideo() void
        +ReturnToChat() void
        +Complete() void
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
        +bool IsRead
        +MarkAsRead() void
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
        +DateTime IssuedAtUtc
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
        +SaveAsync(content, fileName, contentType, subDir) StoredFileResult
        +OpenReadAsync(subDir, storedFileName) (Stream, string)?
    }

    class IPushNotificationSender {
        <<interface>>
        +SendAsync(recipientUserId, type, title, message, metadataJson) void
    }

    class IConsultantMetricsReader {
        <<interface>>
        +GetSubscriptionMetricsAsync() ConsultantSubscriptionMetrics
        +GetConsultationPaymentTargetAsync(consultationId) ConsultationPaymentTarget?
    }

    class SubscriptionStatusChangedIntegrationEvent {
        <<event>>
        +Guid RecipientUserId
        +string TargetType
        +Guid TargetId
        +string NewStatus
        +DateTimeOffset? ExpiresAtUtc
        +string? Reason
        +DateTimeOffset OccurredAtUtc
    }

    class IUserLookupService {
        <<interface>>
        +GetUserNamesByIdsAsync(userIds) Dictionary
        +GetPatientNamesByIdsAsync(patientIds) Dictionary
    }

    class ISubscriptionStatusChecker {
        <<interface>>
        +IsTenantSubscriptionActiveAsync(tenantId) bool
    }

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
        +string TenantType
        +DateTimeOffset OccurredAtUtc
    }

    class IVideoProvider {
        <<interface>>
        +string ServerUrl
        +CreateRoomAsync(roomName) string
        +GenerateTokenAsync(roomName, userId) string
        +EndRoomAsync(roomName) void
    }

    class IPaymentGateway {
        <<interface>>
        +CreatePaymentIntentAsync(amount, currency, desc) string
        +ConfirmPaymentAsync(transactionId) bool
        +RefundAsync(providerTransactionId, amount, reason) RefundResult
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
    }

    class PaymentConfirmationFailedIntegrationEvent {
        <<event>>
        +Guid PaymentId
        +string ModuleName
        +Guid ReferenceEntityId
        +string FailureReason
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
    User "1" --> "0..1" Patient
    Patient "1" --> "1" PatientClinicalSummary
    Patient "1" --> "0..*" Payment
    ConsultantProfile "1" --> "0..*" AvailabilitySlot
    ConsultantProfile "1" --> "0..*" Consultation
    AvailabilitySlot "0..1" <-- "0..*" Consultation
    Consultation "1" --> "0..1" ChatRoom
    ChatRoom "1" --> "0..*" ChatMessage
    Consultation "1" --> "0..*" VideoSession
    Consultation "1" --> "0..1" Prescription
    Prescription "1" *-- "1..*" PrescriptionItem
    PrescriptionItem "0..*" --> "0..1" HerbsCatalog
    Payment ..> ConsultationPaidIntegrationEvent : publishes
    ConsultationPaidIntegrationEvent ..> Consultation : confirms and opens chat
    Prescription ..> PrescriptionIssuedIntegrationEvent : publishes
    PrescriptionIssuedIntegrationEvent ..> PatientClinicalSummary : updates herbs and meds

    class HospitalCenter {
        +Guid Id
        +Guid? TenantId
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
        +Block() void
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
        +string? ClinicalNotes
        +bool IsCompleted
        +Complete(diagnosis, notes) void
    }

    class VisitPrescription {
        +Guid Id
        +Guid ClinicalVisitId
        +string PrescriptionNumber
        +string? GeneralInstructions
        +IReadOnlyCollection~VisitPrescriptionItem~ Items
        +AddItem(item) void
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
        +string GatewayTransactionId
        +DateTimeOffset PaidAtUtc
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
    }

    HospitalCenter "1" --> "0..*" Department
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
    ClinicalVisit ..> HospitalVisitCompletedIntegrationEvent : publishes
    HospitalVisitCompletedIntegrationEvent ..> PatientClinicalSummary : updates medications
```
