using System.Text.RegularExpressions;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Consultations.Hubs;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using static Erp.Modules.Consultations.Endpoints.ConsultationEndpoints;

namespace Erp.Modules.Consultations.Services;

public sealed record ChatParticipant(Guid UserId, string? Role, Guid? PatientId);

// Code and status serve the REST endpoints; HubMessage is the stable text the hub throws (docs/SignalR_Contract.md).
public sealed record ChatError(string Code, int StatusCode, string Message, string HubMessage);

public sealed record ChatOutcome<T>(T? Value, ChatError? Error)
{
    public static ChatOutcome<T> Ok(T value) => new(value, null);

    public static ChatOutcome<T> Fail(ChatError error) => new(default, error);
}

// One implementation of the chat rules for the hub and the REST endpoints (offline clients and API-first callers):
// participants only, messages only while the paid consultation is in progress, attachments only from this
// consultation's uploads, and receipts recorded for the other participant's messages.
public sealed partial class ChatService
{
    public const int MaxMessageLength = 4000;

    private static readonly string[] UnusableAttachmentStatuses =
        [nameof(MediaFileStatus.PendingUpload), nameof(MediaFileStatus.Rejected), nameof(MediaFileStatus.Failed), nameof(MediaFileStatus.Expired)];

    private readonly ConsultationsDbContext _db;
    private readonly IMediaFileService _media;
    private readonly IHubContext<ConsultationHub> _hub;
    private readonly IPatientGuardianshipReader _guardianships;

    public ChatService(ConsultationsDbContext db, IMediaFileService media, IHubContext<ConsultationHub> hub, IPatientGuardianshipReader guardianships)
    {
        _db = db;
        _media = media;
        _hub = hub;
        _guardianships = guardianships;
    }

    public static MediaScope ScopeOf(Guid consultationId) => new(MediaScopeTypes.Consultation, consultationId);

    // Files of a hospital consultation count against the tenant; an independent consultant has its own partition.
    public static StoragePartition PartitionOf(Consultation consultation) => consultation.TenantId is { } tenantId
        ? new StoragePartition(StoragePartitionKind.Tenant, tenantId)
        : new StoragePartition(StoragePartitionKind.Consultant, consultation.ConsultantProfileId);

    public static string AttachmentReference(Guid consultationId, Guid fileId)
        => $"/api/v1/consultations/{consultationId}/attachments/{fileId}";

    // Accepts the file id itself or the attachment reference of this consultation, with or without /v1.
    public static bool TryParseAttachmentReference(string? value, Guid consultationId, out Guid fileId)
    {
        fileId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        if (Guid.TryParse(trimmed, out fileId))
            return true;

        var match = AttachmentReferencePattern().Match(trimmed);
        return match.Success &&
               Guid.TryParse(match.Groups[1].Value, out var referencedConsultation) &&
               referencedConsultation == consultationId &&
               Guid.TryParse(match.Groups[2].Value, out fileId);
    }

    public async Task<(Consultation? Consultation, ChatError? Error)> AuthorizeAsync(Guid consultationId, ChatParticipant participant, CancellationToken ct)
    {
        var consultation = await _db.Consultations.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == consultationId && !c.IsDeleted, ct);
        if (consultation is null)
            return (null, new ChatError("CONSULTATION_NOT_FOUND", StatusCodes.Status404NotFound, "The requested consultation could not be found.", "Consultation not found."));

        // Chat is private to the two participants (for a dependent: the acting guardian while the link is open); no admin
        // role, SuperAdmin included, passes this check.
        if (string.Equals(participant.Role, Roles.Patient, StringComparison.OrdinalIgnoreCase))
            return await IsPatientSideAsync(consultation, participant.PatientId, _guardianships, ct) ? (consultation, null) : (null, AccessDenied());

        if (string.Equals(participant.Role, Roles.Consultant, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(participant.Role, Roles.Pharmacist, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(participant.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase))
        {
            var ownsProfile = await _db.ConsultantProfiles.AsNoTracking()
                .AnyAsync(p => p.Id == consultation.ConsultantProfileId && p.UserId == participant.UserId && !p.IsDeleted, ct);
            return ownsProfile ? (consultation, null) : (null, AccessDenied());
        }

        return (null, AccessDenied());
    }

    public Task<ChatRoom?> FindRoomAsync(Guid consultationId, CancellationToken ct)
        => _db.ChatRooms.AsNoTracking().FirstOrDefaultAsync(r => r.ConsultationId == consultationId && !r.IsDeleted, ct);

    public async Task<ChatOutcome<ChatMessageResponse>> SendAsync(
        Consultation consultation,
        ChatRoom room,
        ChatParticipant participant,
        SendChatMessageRequest request,
        CancellationToken ct)
    {
        if (room.IsReadOnly)
            return Fail<ChatMessageResponse>("CHAT_CLOSED", StatusCodes.Status409Conflict, "The chat room is closed.", "Chat room is closed.");

        // Messages are accepted only while the paid consultation is in progress (not before payment, nor after cancel, reject, expiry or completion).
        if (!consultation.IsChatOpen)
            return Fail<ChatMessageResponse>("CHAT_CLOSED", StatusCodes.Status409Conflict, "Chat is open only while the consultation is in progress.", "Chat is closed for this consultation.");

        var content = string.IsNullOrWhiteSpace(request.MessageContent) ? null : request.MessageContent;
        if (content is null && request.AttachmentFileId is null)
            return Fail<ChatMessageResponse>("VALIDATION_ERROR", StatusCodes.Status400BadRequest, "Message content or attachment is required.", "Message content or attachment is required.");
        if (content is { Length: > MaxMessageLength })
            return Fail<ChatMessageResponse>("VALIDATION_ERROR", StatusCodes.Status400BadRequest, $"A message can be at most {MaxMessageLength} characters.", $"A message can be at most {MaxMessageLength} characters.");

        // Messages are part of the medical record: a client can never author a system message or send as "System".
        if (!Enum.TryParse<ChatSenderRole>(participant.Role, true, out var senderRole) || senderRole == ChatSenderRole.System)
            return ChatOutcome<ChatMessageResponse>.Fail(AccessDenied());

        if (Enum.TryParse<ChatMessageType>(request.MessageType, true, out var requestedType) && requestedType == ChatMessageType.SystemNotice)
            return Fail<ChatMessageResponse>("VALIDATION_ERROR", StatusCodes.Status400BadRequest, "System notices cannot be sent by participants.", "System notices cannot be sent by participants.");

        if (request.Id is { } clientId && await _db.ChatMessages.IgnoreQueryFilters().AnyAsync(m => m.Id == clientId, ct))
            return Fail<ChatMessageResponse>("DUPLICATE_RESOURCE", StatusCodes.Status409Conflict, "A message with this id already exists.", "A message with this id already exists.");

        var messageType = ChatMessageType.Text;
        MediaFileInfo? attachment = null;
        if (request.AttachmentFileId is { } fileId)
        {
            attachment = await _media.GetAsync(ScopeOf(consultation.Id), fileId, ct);

            // Only the sender's own confirmed upload to this consultation, attached once; a pending scan is fine.
            if (attachment is null ||
                attachment.UploadedByUserId != participant.UserId ||
                UnusableAttachmentStatuses.Contains(attachment.Status) ||
                await _db.ChatMessages.AnyAsync(m => m.AttachmentFileId == fileId, ct))
            {
                return Fail<ChatMessageResponse>("INVALID_ATTACHMENT", StatusCodes.Status400BadRequest, "Attachments must be your own confirmed uploads to this consultation, attached once.", "Attachments must be files uploaded to this consultation.");
            }

            messageType = attachment.Kind switch
            {
                nameof(MediaKind.Image) => ChatMessageType.Image,
                nameof(MediaKind.Video) => ChatMessageType.Video,
                nameof(MediaKind.VoiceNote) => ChatMessageType.VoiceNote,
                _ => ChatMessageType.File
            };
        }

        var message = ChatMessage.Create(
            room.Id,
            participant.UserId,
            senderRole,
            messageType,
            content,
            attachment is null ? null : AttachmentReference(consultation.Id, attachment.Id),
            attachment?.Id,
            request.Id);

        // Shared row lock, then the status again: a patient cancellation holds the exclusive lock while it decides the
        // refund, so a first consultant message either commits before it (no refund) or sees the cancellation.
        await using (var tx = await _db.Database.BeginTransactionAsync(ct))
        {
            await LockConsultationRowAsync(_db, consultation.Id, exclusive: false, ct);
            var current = await _db.Consultations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == consultation.Id && !c.IsDeleted, ct);
            if (current is null || !current.IsChatOpen)
                return Fail<ChatMessageResponse>("CHAT_CLOSED", StatusCodes.Status409Conflict, "Chat is open only while the consultation is in progress.", "Chat is closed for this consultation.");

            _db.ChatMessages.Add(message);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        var response = Map(message, attachment);
        await _hub.Clients.Group(room.Id.ToString()).SendAsync("ReceiveMessage", response, CancellationToken.None);
        return ChatOutcome<ChatMessageResponse>.Ok(response);
    }

    // Records receipts for the other participant's messages up to the given message (all when null) and tells the room.
    public async Task<MessagesMarkedResponse> MarkAsync(ChatRoom room, ChatParticipant participant, bool read, Guid? upToMessageId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var messages = _db.ChatMessages.Where(m => m.ChatRoomId == room.Id && !m.IsDeleted && m.SenderUserId != participant.UserId);

        if (upToMessageId is { } upTo)
        {
            var boundary = await _db.ChatMessages.AsNoTracking()
                .Where(m => m.Id == upTo && m.ChatRoomId == room.Id)
                .Select(m => (DateTimeOffset?)m.SentAtUtc)
                .FirstOrDefaultAsync(ct);
            if (boundary is null)
                return new MessagesMarkedResponse(room.Id, 0, now);
            messages = messages.Where(m => m.SentAtUtc <= boundary.Value);
        }

        var marked = read
            ? await messages.Where(m => !m.IsRead).ExecuteUpdateAsync(s => s
                .SetProperty(m => m.IsRead, true)
                .SetProperty(m => m.ReadAtUtc, now)
                .SetProperty(m => m.DeliveredAtUtc, m => m.DeliveredAtUtc ?? now)
                .SetProperty(m => m.UpdatedAt, now), ct)
            : await messages.Where(m => m.DeliveredAtUtc == null).ExecuteUpdateAsync(s => s
                .SetProperty(m => m.DeliveredAtUtc, now)
                .SetProperty(m => m.UpdatedAt, now), ct);

        if (marked > 0)
        {
            object payload = read
                ? new { ChatRoomId = room.Id, ReadByUserId = participant.UserId, MarkedCount = marked, ReadAtUtc = now, UpToMessageId = upToMessageId }
                : new { ChatRoomId = room.Id, DeliveredToUserId = participant.UserId, MarkedCount = marked, DeliveredAtUtc = now, UpToMessageId = upToMessageId };
            await _hub.Clients.Group(room.Id.ToString()).SendAsync(read ? "MessagesRead" : "MessagesDelivered", payload, CancellationToken.None);
        }

        return new MessagesMarkedResponse(room.Id, marked, now);
    }

    // Newest first, keyset on (SentAtUtc, Id), so new messages arriving while a client scrolls never shift its pages.
    public async Task<ChatHistoryPage> HistoryAsync(Consultation consultation, ChatRoom room, Guid? before, int limit, CancellationToken ct)
    {
        var query = _db.ChatMessages.AsNoTracking().Where(m => m.ChatRoomId == room.Id && !m.IsDeleted);
        if (before is { } beforeId)
        {
            var anchor = await _db.ChatMessages.AsNoTracking()
                .Where(m => m.Id == beforeId && m.ChatRoomId == room.Id)
                .Select(m => new { m.SentAtUtc, m.Id })
                .FirstOrDefaultAsync(ct);
            if (anchor is not null)
                query = query.Where(m => m.SentAtUtc < anchor.SentAtUtc || (m.SentAtUtc == anchor.SentAtUtc && m.Id.CompareTo(anchor.Id) < 0));
        }

        var rows = await query
            .OrderByDescending(m => m.SentAtUtc)
            .ThenByDescending(m => m.Id)
            .Take(limit + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > limit;
        var items = await MapManyAsync(consultation.Id, rows.Take(limit).ToList(), ct);
        return new ChatHistoryPage(items, hasMore, hasMore ? items[^1].Id : null);
    }

    public async Task<IReadOnlyList<ChatMessageResponse>> MapManyAsync(Guid consultationId, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        var fileIds = messages.Where(m => m.AttachmentFileId.HasValue).Select(m => m.AttachmentFileId!.Value).ToList();
        var files = await _media.GetManyAsync(ScopeOf(consultationId), fileIds, ct);
        return messages
            .Select(m => Map(m, m.AttachmentFileId is { } id ? files.GetValueOrDefault(id) : null))
            .ToList();
    }

    public static ChatMessageResponse Map(ChatMessage message, MediaFileInfo? attachment) => new(
        message.Id,
        message.ChatRoomId,
        message.SenderUserId,
        message.SenderRole.ToString(),
        message.MessageType.ToString(),
        message.MessageContent,
        message.AttachmentUrl,
        message.IsRead,
        message.SentAtUtc,
        message.Status,
        message.DeliveredAtUtc,
        message.ReadAtUtc,
        message.AttachmentFileId,
        attachment is null ? null : Summarize(attachment));

    public static ChatAttachmentSummary Summarize(MediaFileInfo file) => new(
        file.Id, file.Kind, file.FileName, file.ContentType, file.SizeBytes, file.Status, file.RejectionCode, file.DurationSeconds, file.HasThumbnail, file.HasPreview);

    private static ChatError AccessDenied()
        => new("FORBIDDEN", StatusCodes.Status403Forbidden, "You do not have permission to perform this action.", "Access denied.");

    private static ChatOutcome<T> Fail<T>(string code, int status, string message, string hubMessage)
        => ChatOutcome<T>.Fail(new ChatError(code, status, message, hubMessage));

    [GeneratedRegex(@"^/api(?:/v1)?/consultations/([0-9a-fA-F-]{32,36})/attachments/([0-9a-fA-F-]{32,36})$", RegexOptions.IgnoreCase)]
    private static partial Regex AttachmentReferencePattern();
}
