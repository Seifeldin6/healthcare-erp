using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;

namespace Erp.Modules.Consultations.Endpoints;

public static partial class ConsultationEndpoints
{
    public sealed record CreateConsultationRequest(
        Guid ConsultantProfileId,
        string ChiefComplaintAndSymptoms,
        bool ClinicalSummaryConsentGranted,
        int? DurationHours = null,
        Guid? AvailabilitySlotId = null,
        Guid? DependentPatientId = null,
        decimal? DependentWeightKg = null);

    public sealed record AcceptConsultationRequest(decimal? Fee = null);

    public sealed record RejectConsultationRequest(string RejectionReason);

    public sealed record CancelConsultationRequest(string CancellationReason);

    public sealed record CreatePrescriptionItemRequest(
        string ItemType,
        Guid? HerbId,
        string Name,
        string Dosage,
        string? Frequency = null,
        string? Duration = null,
        string? Instructions = null);

    public sealed record IssuePrescriptionRequest(
        string? ClinicalDiagnosisSummary,
        List<CreatePrescriptionItemRequest> Items,
        string? InteractionWarnings = null,
        string? DietaryAndLifestyleInstructions = null,
        int DurationDays = 30,
        string? PdfDocumentUrl = null);

    public sealed record PrescriptionItemDto(
        Guid Id,
        string ItemType,
        Guid? HerbId,
        string Name,
        string Dosage,
        string? Frequency,
        string? Duration,
        string? Instructions);

    public sealed record ConsultationResponse(
        Guid Id,
        Guid PatientId,
        Guid ConsultantProfileId,
        Guid? TenantId,
        decimal AgreedFeeAmount,
        string? ChiefComplaintAndSymptoms,
        bool ClinicalSummaryConsentGranted,
        string Status,
        string? RejectionReason,
        DateTimeOffset RequestedAtUtc,
        DateTimeOffset ExpiresAtUtc,
        DateTimeOffset? AcceptedAtUtc,
        DateTimeOffset? CompletedAtUtc,
        string? PatientName = null,
        string? ConsultantName = null,
        string? ConsultantSpecialization = null,
        Guid? ChatRoomId = null,
        int UnreadMessageCount = 0,
        DateTimeOffset? LastMessageAtUtc = null,
        Guid? AvailabilitySlotId = null,
        DateTimeOffset? ScheduledStartUtc = null,
        DateTimeOffset? ScheduledEndUtc = null,
        string? CancellationReason = null,
        DateTimeOffset? CancelledAtUtc = null,
        DateTimeOffset? RefundedAtUtc = null,
        decimal? RequestedFeeAmount = null,
        DateTimeOffset? FeeApprovedAtUtc = null,
        bool IsForDependent = false,
        Guid? ActingGuardianPatientId = null,
        decimal? DependentWeightKg = null,
        DateTimeOffset? DependentWeightRecordedAtUtc = null,
        DateOnly? DependentDateOfBirth = null,
        int? DependentAgeYears = null,
        int? DependentAgeMonths = null);

    // Status is Sent, Delivered or Read (receipts of the other participant). Attachment carries the file state; signed
    // links come from GET .../attachments/{fileId} because they expire within minutes.
    public sealed record ChatMessageResponse(
        Guid Id,
        Guid ChatRoomId,
        Guid SenderUserId,
        string SenderRole,
        string MessageType,
        string? MessageContent,
        string? AttachmentUrl,
        bool IsRead,
        DateTimeOffset SentAtUtc,
        string Status = "Sent",
        DateTimeOffset? DeliveredAtUtc = null,
        DateTimeOffset? ReadAtUtc = null,
        Guid? AttachmentFileId = null,
        ChatAttachmentSummary? Attachment = null);

    public sealed record ChatAttachmentSummary(
        Guid FileId,
        string Kind,
        string FileName,
        string ContentType,
        long SizeBytes,
        string Status,
        string? RejectionCode,
        int? DurationSeconds,
        bool HasThumbnail,
        bool HasPreview);

    public sealed record SendChatMessageRequest(
        string? MessageContent,
        Guid? AttachmentFileId = null,
        string? MessageType = null,
        Guid? Id = null);

    public sealed record ChatHistoryPage(
        IReadOnlyList<ChatMessageResponse> Items,
        bool HasMore,
        Guid? NextBefore);

    public sealed record MarkMessagesRequest(Guid? UpToMessageId = null);

    public sealed record MessagesMarkedResponse(Guid ChatRoomId, int MarkedCount, DateTimeOffset AtUtc);

    public sealed record ChatRoomDetailResponse(
        Guid Id,
        bool IsReadOnly,
        DateTimeOffset OpenedAtUtc,
        DateTimeOffset? ClosedAtUtc);

    public sealed record PrescriptionDetailResponse(
        Guid Id,
        string PrescriptionNumber,
        string? ClinicalDiagnosisSummary,
        string? InteractionWarnings,
        string? DietaryAndLifestyleInstructions,
        int DurationDays,
        string? PdfDocumentUrl,
        DateTimeOffset IssuedAtUtc,
        IReadOnlyList<PrescriptionItemDto> Items);

    // RoomName, JoinUrl and ExternalRoomName are null for SuperAdmin: knowing the room is enough to join it.
    public sealed record VideoSessionDetailResponse(
        Guid VideoSessionId,
        Guid Id,
        string Provider,
        string ServerUrl,
        string? RoomName,
        string? JoinUrl,
        string ProviderType,
        string? ExternalRoomName,
        string SessionStatus,
        DateTimeOffset? StartedAtUtc,
        DateTimeOffset? EndedAtUtc,
        int? DurationSeconds);

    public sealed record ConsultationDetailResponse(
        ConsultationResponse Consultation,
        Guid? ChatRoomId,
        bool IsChatReadOnly,
        ChatRoomDetailResponse? ChatRoom,
        PrescriptionDetailResponse? Prescription,
        VideoSessionDetailResponse? VideoSession,
        int UnreadMessageCount = 0);

    // The caller's own Jitsi JWT (room-scoped, short-lived); returned only to that caller, never broadcast.
    public sealed record VideoJoinResponse(
        Guid VideoSessionId,
        Guid ConsultationId,
        string Provider,
        string ServerUrl,
        string RoomName,
        string JoinUrl,
        string Token,
        DateTimeOffset TokenExpiresAtUtc,
        bool IsModerator,
        string Status,
        DateTimeOffset? StartedAtUtc);

    // Hub broadcast when a call starts: no room name and no token; each participant calls join-video for its own token.
    public sealed record VideoCallStartedEvent(
        Guid VideoSessionId,
        Guid ConsultationId,
        string Provider,
        string Status,
        DateTimeOffset? StartedAtUtc);

    public sealed record EndVideoResponse(
        Guid ConsultationId,
        Guid? VideoSessionId,
        string Status,
        DateTimeOffset? EndedAtUtc,
        int? DurationSeconds);

    public sealed record PrescriptionResponse(
        Guid PrescriptionId,
        string PrescriptionNumber,
        Guid ConsultationId,
        Guid PatientId,
        Guid ConsultantProfileId,
        string? ClinicalDiagnosisSummary,
        string? InteractionWarnings,
        string? DietaryAndLifestyleInstructions,
        int DurationDays,
        string? PdfDocumentUrl,
        DateTimeOffset IssuedAtUtc,
        string ConsultationStatus,
        bool ChatRoomClosed,
        IReadOnlyList<PrescriptionItemDto> Items);

    public sealed record RequestAttachmentUploadRequest(
        string FileName,
        string ContentType,
        long SizeBytes,
        int? DurationSeconds = null,
        Guid? FileId = null);

    // AttachmentUrl is the reference a message or prescription uses ("/api/v1/consultations/{id}/attachments/{fileId}").
    public sealed record AttachmentUploadTicketResponse(
        string AttachmentUrl,
        MediaUploadTicket Upload);

    public sealed record AttachmentResponse(
        string AttachmentUrl,
        MediaFileInfo File,
        MediaFileLinks? Links = null);

    public sealed record AttachFromDocumentRequest(Guid DocumentId, Guid? FileId = null);

    // DocumentId names the caller's own copy; DependentDocumentId the child's copy, used only in a dependent's consultation.
    public sealed record SaveAttachmentToDocumentsRequest(string? Title = null, Guid? DocumentId = null, Guid? DependentDocumentId = null);

    // The caller's own document; DependentCopy is the child's copy when the consultation is for a dependent, otherwise null.
    public sealed record SavedConsultationDocumentResponse(
        Guid Id,
        Guid PatientId,
        string Title,
        string Source,
        Guid? SourceConsultationId,
        MediaFileInfo File,
        DateTimeOffset CreatedAtUtc,
        PatientDocumentInfo? DependentCopy = null)
    {
        public static SavedConsultationDocumentResponse From(PatientDocumentInfo own, PatientDocumentInfo? dependentCopy = null)
            => new(own.Id, own.PatientId, own.Title, own.Source, own.SourceConsultationId, own.File, own.CreatedAtUtc, dependentCopy);
    }
}
