# Healthcare ERP - Domain Class Diagram

```mermaid
classDiagram
    class User {
        +Guid Id
        +Guid? TenantId
        +string Email
        +string PhoneNumber
        +string FullName
        +UserRole Role
        +bool IsActive
        +Create() User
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
        +Guid ReferenceEntityId
        +decimal Amount
        +PaymentStatus Status
        +MarkAsPaid(txId) void
    }

    class ConsultantProfile {
        +Guid Id
        +Guid UserId
        +ConsultantType ConsultantType
        +ConsultationSpecialization Specialization
        +VerificationStatus VerificationStatus
        +decimal ConsultationFee
        +bool IsAvailableForRequests
        +Approve() void
        +SetAvailability(isAvailable) void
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
        +Accept(agreedFee) void
        +Reject(reason) void
        +Expire() void
        +Confirm() void
        +ActivateChat() void
        +StartVideo() void
        +ReturnToChat() void
        +Complete() void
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

    class IUserLookupService {
        <<interface>>
        +GetUserNamesByIdsAsync(userIds) Dictionary
        +GetPatientNamesByIdsAsync(patientIds) Dictionary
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
```
