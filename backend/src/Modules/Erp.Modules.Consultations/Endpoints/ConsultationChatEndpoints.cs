using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Consultations.Endpoints;

// Chat and attachments over REST: the same rules as the hub (ChatService), plus the direct-to-storage upload flow.
// Every route is for the two participants only; admin roles, SuperAdmin included, are refused by the role policy.
public static partial class ConsultationEndpoints
{
    public const int DefaultHistoryLimit = 50;
    public const int MaxHistoryLimit = 100;

    private static void MapChatAndAttachmentEndpoints(RouteGroupBuilder group)
    {
        static void Participants(Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder policy)
            => policy.RequireRole(Roles.Patient, Roles.Consultant, Roles.Pharmacist, Roles.Doctor);

        group.MapPost("/{id:guid}/messages", SendMessage)
            .RequireAuthorization(Participants)
            .WithName("SendConsultationMessage")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "CHAT_ROOM_NOT_FOUND", "CHAT_CLOSED", "INVALID_ATTACHMENT")
            .Produces<ChatMessageResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/{id:guid}/messages/history", GetMessageHistory)
            .RequireAuthorization(Participants)
            .WithName("GetConsultationMessageHistory")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "CHAT_ROOM_NOT_FOUND")
            .Produces<ChatHistoryPage>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/messages/delivered", MarkMessagesDelivered)
            .RequireAuthorization(Participants)
            .WithName("MarkConsultationMessagesDelivered")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "CHAT_ROOM_NOT_FOUND")
            .Produces<MessagesMarkedResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/messages/read", MarkMessagesRead)
            .RequireAuthorization(Participants)
            .WithName("MarkConsultationMessagesRead")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "CHAT_ROOM_NOT_FOUND")
            .Produces<MessagesMarkedResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/attachments/uploads", RequestAttachmentUpload)
            .RequireAuthorization(Participants)
            .WithName("RequestConsultationAttachmentUpload")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "CHAT_CLOSED", "FILE_TOO_LARGE", "INVALID_FILE_TYPE", "MEDIA_DURATION_TOO_LONG", "ATTACHMENT_QUOTA_EXCEEDED", "STORAGE_QUOTA_EXCEEDED", "UPLOAD_RATE_LIMITED", "STORAGE_UNAVAILABLE")
            .Produces<AttachmentUploadTicketResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{id:guid}/attachments/{fileId:guid}/confirm", ConfirmAttachmentUpload)
            .RequireAuthorization(Participants)
            .WithName("ConfirmConsultationAttachmentUpload")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "CHAT_CLOSED", "FILE_NOT_FOUND", "UPLOAD_NOT_RECEIVED", "UPLOAD_EXPIRED", "FILE_TOO_LARGE", "STORAGE_UNAVAILABLE")
            .Produces<AttachmentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/{id:guid}/attachments", ListAttachments)
            .RequireAuthorization(Participants)
            .WithName("ListConsultationAttachments")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "STORAGE_UNAVAILABLE")
            .Produces<PagedResult<AttachmentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/{id:guid}/attachments/{fileId:guid}", GetAttachment)
            .RequireAuthorization(Participants)
            .WithName("GetConsultationAttachment")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "FILE_NOT_FOUND", "STORAGE_UNAVAILABLE")
            .Produces<AttachmentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{id:guid}/attachments/from-document", AttachFromDocument)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("AttachPatientDocumentToConsultation")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "CHAT_CLOSED", "INVALID_PATIENT_IDENTITY", "DOCUMENT_NOT_FOUND", "ATTACHMENT_NOT_READY", "ATTACHMENT_QUOTA_EXCEEDED", "STORAGE_QUOTA_EXCEEDED", "UPLOAD_RATE_LIMITED", "STORAGE_UNAVAILABLE")
            .Produces<AttachmentResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{id:guid}/attachments/{fileId:guid}/save-to-documents", SaveAttachmentToDocuments)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("SaveConsultationAttachmentToDocuments")
            .WithSummary("Saves a ready chat file to the caller's documents; in a dependent's consultation also to the child's documents (dependentCopy).")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "INVALID_PATIENT_IDENTITY", "FILE_NOT_FOUND", "ATTACHMENT_NOT_READY", "STORAGE_QUOTA_EXCEEDED", "UPLOAD_RATE_LIMITED", "STORAGE_UNAVAILABLE", "DUPLICATE_RESOURCE")
            .Produces<SavedConsultationDocumentResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<IResult> SendMessage(
        Guid id,
        SendChatMessageRequest request,
        ICurrentUserService currentUser,
        ChatService chat,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (consultation, room, failure) = await ResolveChatAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        var outcome = await chat.SendAsync(consultation!, room!, ParticipantOf(currentUser), request, ct);
        if (outcome.Error is not null)
            return ToResult(outcome.Error, httpContext);

        return Results.Created($"/api/v1/consultations/{id}/messages/history", outcome.Value);
    }

    private static async Task<IResult> GetMessageHistory(
        Guid id,
        Guid? before,
        int? limit,
        ICurrentUserService currentUser,
        ChatService chat,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (consultation, room, failure) = await ResolveChatAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        var page = await chat.HistoryAsync(consultation!, room!, before, Math.Clamp(limit ?? DefaultHistoryLimit, 1, MaxHistoryLimit), ct);
        return Results.Ok(page);
    }

    private static Task<IResult> MarkMessagesDelivered(Guid id, MarkMessagesRequest? request, ICurrentUserService currentUser, ChatService chat, HttpContext httpContext, CancellationToken ct)
        => MarkAsync(id, read: false, request, currentUser, chat, httpContext, ct);

    private static Task<IResult> MarkMessagesRead(Guid id, MarkMessagesRequest? request, ICurrentUserService currentUser, ChatService chat, HttpContext httpContext, CancellationToken ct)
        => MarkAsync(id, read: true, request, currentUser, chat, httpContext, ct);

    private static async Task<IResult> MarkAsync(Guid id, bool read, MarkMessagesRequest? request, ICurrentUserService currentUser, ChatService chat, HttpContext httpContext, CancellationToken ct)
    {
        var (_, room, failure) = await ResolveChatAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        return Results.Ok(await chat.MarkAsync(room!, ParticipantOf(currentUser), read, request?.UpToMessageId, ct));
    }

    private static async Task<IResult> RequestAttachmentUpload(
        Guid id,
        RequestAttachmentUploadRequest request,
        ICurrentUserService currentUser,
        ChatService chat,
        IMediaFileService media,
        IOptions<ConsultationMediaOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (consultation, failure) = await ResolveParticipantAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        // Files can be added only while the paid consultation is in progress, the same window as chat messages.
        if (!consultation!.IsChatOpen)
            return ChatClosed(httpContext);

        var ticket = await media.RequestUploadAsync(new MediaUploadRequest(
            request.FileId,
            ChatService.ScopeOf(consultation.Id),
            ChatService.PartitionOf(consultation),
            currentUser.UserId!.Value,
            request.FileName,
            request.ContentType,
            request.SizeBytes,
            request.DurationSeconds,
            options.Value.ConsultationQuotaBytes), ct);
        if (!ticket.Succeeded)
            return ticket.Error!.ToResult(httpContext);

        var reference = ChatService.AttachmentReference(consultation.Id, ticket.Value!.FileId);
        return Results.Created(reference, new AttachmentUploadTicketResponse(reference, ticket.Value));
    }

    private static async Task<IResult> ConfirmAttachmentUpload(
        Guid id,
        Guid fileId,
        ICurrentUserService currentUser,
        ChatService chat,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (consultation, failure) = await ResolveParticipantAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        if (!consultation!.IsChatOpen)
            return ChatClosed(httpContext);

        var confirmed = await media.ConfirmUploadAsync(ChatService.ScopeOf(consultation.Id), fileId, currentUser.UserId!.Value, ct);
        if (!confirmed.Succeeded)
            return confirmed.Error!.ToResult(httpContext);

        return Results.Ok(new AttachmentResponse(ChatService.AttachmentReference(consultation.Id, fileId), confirmed.Value!));
    }

    private static async Task<IResult> ListAttachments(
        Guid id,
        int? pageNumber,
        int? pageSize,
        ICurrentUserService currentUser,
        ChatService chat,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (consultation, failure) = await ResolveParticipantAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        var scope = ChatService.ScopeOf(consultation!.Id);
        var page = await media.ListAsync(scope, new PagedRequest { PageNumber = pageNumber ?? 1, PageSize = pageSize ?? 20 }, ct);
        var items = new List<AttachmentResponse>(page.Items.Count);
        foreach (var file in page.Items)
        {
            var (response, error) = await WithLinksAsync(media, scope, consultation.Id, file, ct);
            if (error is not null)
                return error.ToResult(httpContext);
            items.Add(response!);
        }

        return Results.Ok(PagedResult<AttachmentResponse>.Create(items, page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> GetAttachment(
        Guid id,
        Guid fileId,
        ICurrentUserService currentUser,
        ChatService chat,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (consultation, failure) = await ResolveParticipantAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        var scope = ChatService.ScopeOf(consultation!.Id);
        var file = await media.GetAsync(scope, fileId, ct);
        if (file is null)
            return Results.NotFound(ErrorResponse.NotFound("The file could not be found.", code: "FILE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var (response, error) = await WithLinksAsync(media, scope, consultation.Id, file, ct);
        return error is not null ? error.ToResult(httpContext) : Results.Ok(response);
    }

    private static async Task<IResult> AttachFromDocument(
        Guid id,
        AttachFromDocumentRequest request,
        ICurrentUserService currentUser,
        ChatService chat,
        IMediaFileService media,
        IPatientDocumentService documents,
        IOptions<ConsultationMediaOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (consultation, failure) = await ResolveParticipantAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        if (!consultation!.IsChatOpen)
            return ChatClosed(httpContext);

        // The document must belong to the caller: the patient id comes from the token, never from the request. For a
        // dependent's consultation that is the acting guardian's own document library, which holds a copy of every file
        // saved from the child's consultations.
        var source = await documents.FindDocumentFileAsync(currentUser.PatientId!.Value, request.DocumentId, ct);
        if (source is null)
            return Results.NotFound(ErrorResponse.NotFound("The document could not be found.", code: "DOCUMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var copied = await media.CopyAsync(
            source.Value.Scope,
            source.Value.FileId,
            new MediaCopyTarget(request.FileId, ChatService.ScopeOf(consultation.Id), ChatService.PartitionOf(consultation), currentUser.UserId!.Value, options.Value.ConsultationQuotaBytes),
            ct);
        if (!copied.Succeeded)
            return copied.Error!.ToResult(httpContext);

        var reference = ChatService.AttachmentReference(consultation.Id, copied.Value!.Id);
        return Results.Created(reference, new AttachmentResponse(reference, copied.Value));
    }

    private static async Task<IResult> SaveAttachmentToDocuments(
        Guid id,
        Guid fileId,
        SaveAttachmentToDocumentsRequest? request,
        ICurrentUserService currentUser,
        ChatService chat,
        IPatientDocumentService documents,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (consultation, failure) = await ResolveParticipantAsync(id, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return failure;

        // For a dependent's consultation the caller passed the acting-guardian and open-link check above; the file goes to
        // the child's record and to the guardian's own library.
        if (consultation!.IsForDependent)
        {
            var both = await documents.SaveFromFileForDependentAsync(
                consultation.PatientId,
                currentUser.PatientId!.Value,
                currentUser.UserId!.Value,
                ChatService.ScopeOf(consultation.Id),
                fileId,
                request?.Title,
                consultation.Id,
                request?.DocumentId,
                request?.DependentDocumentId,
                ct);
            if (!both.Succeeded)
                return both.Error!.ToResult(httpContext);

            var copies = both.Value!;
            return Results.Created($"/api/v1/core/patients/me/documents/{copies.GuardianCopy.Id}",
                SavedConsultationDocumentResponse.From(copies.GuardianCopy, copies.DependentCopy));
        }

        var saved = await documents.SaveFromFileAsync(
            currentUser.PatientId!.Value,
            currentUser.UserId!.Value,
            ChatService.ScopeOf(consultation.Id),
            fileId,
            request?.Title,
            consultation.Id,
            request?.DocumentId,
            ct);
        if (!saved.Succeeded)
            return saved.Error!.ToResult(httpContext);

        return Results.Created($"/api/v1/core/patients/me/documents/{saved.Value!.Id}", SavedConsultationDocumentResponse.From(saved.Value));
    }

    private static async Task<(AttachmentResponse? Response, MediaError? Error)> WithLinksAsync(
        IMediaFileService media, MediaScope scope, Guid consultationId, MediaFileInfo file, CancellationToken ct)
    {
        MediaFileLinks? links = null;
        if (file.Status == nameof(MediaFileStatus.Ready))
        {
            var created = await media.CreateLinksAsync(scope, file.Id, ct);
            if (!created.Succeeded)
                return (null, created.Error);
            links = created.Value;
        }

        return (new AttachmentResponse(ChatService.AttachmentReference(consultationId, file.Id), file, links), null);
    }

    private static async Task<(Consultation? Consultation, IResult? Failure)> ResolveParticipantAsync(
        Guid consultationId, ICurrentUserService currentUser, ChatService chat, HttpContext httpContext, CancellationToken ct)
    {
        if (currentUser.UserId is null)
            return (null, Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized));

        if (string.Equals(currentUser.Role, Roles.Patient, StringComparison.OrdinalIgnoreCase) && currentUser.PatientId is null)
            return (null, Results.BadRequest(ErrorResponse.BadRequest("The patient identity could not be determined from your session.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier)));

        var (consultation, error) = await chat.AuthorizeAsync(consultationId, ParticipantOf(currentUser), ct);
        return error is not null ? (null, ToResult(error, httpContext)) : (consultation, null);
    }

    private static async Task<(Consultation? Consultation, ChatRoom? Room, IResult? Failure)> ResolveChatAsync(
        Guid consultationId, ICurrentUserService currentUser, ChatService chat, HttpContext httpContext, CancellationToken ct)
    {
        var (consultation, failure) = await ResolveParticipantAsync(consultationId, currentUser, chat, httpContext, ct);
        if (failure is not null)
            return (null, null, failure);

        var room = await chat.FindRoomAsync(consultation!.Id, ct);
        if (room is null)
            return (null, null, Results.NotFound(ErrorResponse.NotFound("Chat room could not be found for this consultation.", code: "CHAT_ROOM_NOT_FOUND", traceId: httpContext.TraceIdentifier)));

        return (consultation, room, null);
    }

    private static ChatParticipant ParticipantOf(ICurrentUserService currentUser)
        => new(currentUser.UserId!.Value, currentUser.Role, currentUser.PatientId);

    private static IResult ToResult(ChatError error, HttpContext httpContext)
        => Results.Json(new ErrorResponse(false, error.StatusCode, error.Code, error.Message, null, httpContext.TraceIdentifier), statusCode: error.StatusCode);

    private static IResult ChatClosed(HttpContext httpContext)
        => Results.Conflict(ErrorResponse.Conflict("Attachments can be added only while the consultation is in progress.", code: "CHAT_CLOSED", traceId: httpContext.TraceIdentifier));
}
