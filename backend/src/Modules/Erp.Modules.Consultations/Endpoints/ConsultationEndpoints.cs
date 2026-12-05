using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Consultations.Hubs;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Endpoints;

public static partial class ConsultationEndpoints
{
    private const long MaxAttachmentBytes = 5 * 1024 * 1024;

    private static readonly IReadOnlyDictionary<string, string[]> AllowedContentTypes =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = [".jpg", ".jpeg"],
            ["image/png"] = [".png"],
            ["image/webp"] = [".webp"],
            ["application/pdf"] = [".pdf"]
        };

    public static IEndpointRouteBuilder MapConsultationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/consultations");

        group.MapPost("/", CreateConsultation)
            .RequireAuthorization("PatientOnly")
            .WithName("CreateConsultation")
            .Produces<ConsultationResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/accept", AcceptConsultation)
            .RequireAuthorization("ClinicalStaff")
            .WithName("AcceptConsultation")
            .Produces<ConsultationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/reject", RejectConsultation)
            .RequireAuthorization("ClinicalStaff")
            .WithName("RejectConsultation")
            .Produces<ConsultationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/cancel", CancelConsultation)
            .RequireAuthorization(policy => policy.RequireRole("Patient", "Consultant", "Pharmacist", "Doctor", "SuperAdmin"))
            .WithName("CancelConsultation")
            .Produces<ConsultationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/", GetMyConsultations)
            .RequireAuthorization(policy => policy.RequireRole("Patient", "Consultant", "Pharmacist", "SuperAdmin", "Doctor"))
            .WithName("GetMyConsultations")
            .Produces<PagedResult<ConsultationResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}", GetConsultationById)
            .RequireAuthorization()
            .WithName("GetConsultationById")
            .Produces<ConsultationDetailResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/start-video", StartVideo)
            .RequireAuthorization("ClinicalStaff")
            .WithName("StartVideo")
            .Produces<StartVideoResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/end-video", EndVideo)
            .RequireAuthorization("ClinicalStaff")
            .WithName("EndVideo")
            .Produces<EndVideoResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/prescriptions", IssuePrescription)
            .RequireAuthorization("ClinicalStaff")
            .WithName("IssuePrescription")
            .Produces<PrescriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/{id:guid}/messages", GetConsultationMessages)
            .RequireAuthorization()
            .WithName("GetConsultationMessages")
            .Produces<PagedResult<ChatMessageResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/attachments", UploadAttachment)
            .RequireAuthorization()
            .DisableAntiforgery()
            .WithName("UploadConsultationAttachment")
            .Produces<AttachmentUploadResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}/attachments/{storedFileName}", DownloadAttachment)
            .RequireAuthorization()
            .WithName("DownloadConsultationAttachment")
            .Produces(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> CreateConsultation(
        CreateConsultationRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var patientId = currentUser.PatientId ?? request.PatientId;
        if (!patientId.HasValue || patientId.Value == Guid.Empty)
            return Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));

        if (string.IsNullOrWhiteSpace(request.ChiefComplaintAndSymptoms))
            return Results.BadRequest(ErrorResponse.BadRequest("Please describe your main complaint and symptoms.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var consultant = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.ConsultantProfileId && !p.IsDeleted, ct);

        if (consultant is null)
            return Results.NotFound(ErrorResponse.NotFound("The selected consultant could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!consultant.HasActiveSubscription(DateTimeOffset.UtcNow))
            return Results.Json(ErrorResponse.Forbidden("Consultant subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (consultant.VerificationStatus != VerificationStatus.Approved || !consultant.IsAvailableForRequests)
            return Results.BadRequest(ErrorResponse.BadRequest("This consultant is currently unavailable for new consultations.", code: "CONSULTANT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

        var expiresAtUtc = DateTime.UtcNow.AddHours(request.DurationHours ?? 24);
        Consultation consultation;

        if (request.AvailabilitySlotId.HasValue)
        {
            var now = DateTimeOffset.UtcNow;
            var slot = await db.AvailabilitySlots
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.AvailabilitySlotId.Value && !s.IsDeleted, ct);

            if (slot is null ||
                slot.ConsultantProfileId != consultant.Id ||
                slot.Status != SlotStatus.Available ||
                slot.StartAtUtc <= now)
            {
                return Results.Conflict(ErrorResponse.Conflict("The selected calendar slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));
            }

            consultation = Consultation.Create(
                patientId.Value,
                consultant.Id,
                consultant.TenantId,
                consultant.ConsultationFee,
                request.ChiefComplaintAndSymptoms,
                request.ClinicalSummaryConsentGranted,
                expiresAtUtc,
                slot.Id,
                slot.StartAtUtc,
                slot.EndAtUtc);

            var holdUntil = now.AddMinutes(30);
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            var affected = await db.AvailabilitySlots
                .Where(s => s.Id == slot.Id &&
                            s.ConsultantProfileId == consultant.Id &&
                            s.Status == SlotStatus.Available &&
                            s.StartAtUtc > now &&
                            !s.IsDeleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Status, SlotStatus.Held)
                    .SetProperty(s => s.ConsultationId, consultation.Id)
                    .SetProperty(s => s.HeldUntilUtc, holdUntil), ct);

            if (affected == 0)
            {
                await tx.RollbackAsync(ct);
                return Results.Conflict(ErrorResponse.Conflict("The selected calendar slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));
            }

            db.Consultations.Add(consultation);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        else
        {
            consultation = Consultation.Create(
                patientId.Value,
                consultant.Id,
                consultant.TenantId,
                consultant.ConsultationFee,
                request.ChiefComplaintAndSymptoms,
                request.ClinicalSummaryConsentGranted,
                expiresAtUtc);

            db.Consultations.Add(consultation);
            await db.SaveChangesAsync(ct);
        }

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct);
        return Results.Created($"/api/consultations/{consultation.Id}", enriched[0]);
    }

    private static async Task<IResult> AcceptConsultation(
        Guid id,
        AcceptConsultationRequest? request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var consultation = await db.Consultations
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (consultation.ConsultantProfileId != profile.Id)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (consultation.Status is not (ConsultationStatus.Pending or ConsultationStatus.PendingApproval))
        {
            return Results.Conflict(ErrorResponse.Conflict(
                $"Cannot accept consultation in status '{consultation.Status}'. Must be Pending or PendingApproval.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));
        }

        if (consultation.ExpiresAtUtc <= DateTime.UtcNow)
        {
            consultation.Expire();
            if (consultation.AvailabilitySlotId.HasValue)
            {
                var expiredSlot = await db.AvailabilitySlots
                    .FirstOrDefaultAsync(s => s.Id == consultation.AvailabilitySlotId.Value && !s.IsDeleted, ct);
                if (expiredSlot is not null && expiredSlot.ConsultationId == consultation.Id)
                    expiredSlot.Release();
            }
            await db.SaveChangesAsync(ct);
            return Results.Conflict(ErrorResponse.Conflict("This consultation request has expired.", code: "CONSULTATION_EXPIRED", traceId: httpContext.TraceIdentifier));
        }

        var agreedFee = request?.Fee ?? profile.ConsultationFee;
        consultation.Accept(agreedFee);

        if (consultation.AvailabilitySlotId.HasValue)
        {
            var slot = await db.AvailabilitySlots
                .FirstOrDefaultAsync(s => s.Id == consultation.AvailabilitySlotId.Value && !s.IsDeleted, ct);

            if (slot is null || slot.Status != SlotStatus.Held || slot.ConsultationId != consultation.Id)
                return Results.Conflict(ErrorResponse.Conflict("The held calendar slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

            slot.ExtendHold(DateTimeOffset.UtcNow.AddMinutes(30));
        }

        await db.SaveChangesAsync(ct);

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> RejectConsultation(
        Guid id,
        RejectConsultationRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        if (string.IsNullOrWhiteSpace(request.RejectionReason))
            return Results.BadRequest(ErrorResponse.BadRequest("Please provide a reason for rejecting the consultation.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var consultation = await db.Consultations
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (consultation.ConsultantProfileId != profile.Id)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (consultation.Status is not (ConsultationStatus.Pending or ConsultationStatus.PendingApproval))
        {
            return Results.Conflict(ErrorResponse.Conflict(
                $"Cannot reject consultation in status '{consultation.Status}'. Must be Pending or PendingApproval.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));
        }

        consultation.Reject(request.RejectionReason);

        if (consultation.AvailabilitySlotId.HasValue)
        {
            var slot = await db.AvailabilitySlots
                .FirstOrDefaultAsync(s => s.Id == consultation.AvailabilitySlotId.Value && !s.IsDeleted, ct);

            if (slot is not null && slot.ConsultationId == consultation.Id)
                slot.Release();
        }

        await db.SaveChangesAsync(ct);

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> CancelConsultation(
        Guid id,
        CancelConsultationRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        if (string.IsNullOrWhiteSpace(request.CancellationReason))
            return Results.BadRequest(ErrorResponse.BadRequest("Please provide a cancellation reason.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var consultation = await db.Consultations.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);
        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var forbiddenResult = await EnsureConsultationParticipantAsync(consultation, currentUser, db, httpContext, ct);
        if (forbiddenResult is not null)
            return forbiddenResult;

        if (consultation.Status == ConsultationStatus.Cancelled)
            return Results.Conflict(ErrorResponse.Conflict("This consultation has already been cancelled.", code: "ALREADY_CANCELLED", traceId: httpContext.TraceIdentifier));

        if (consultation.Status == ConsultationStatus.Completed)
            return Results.Conflict(ErrorResponse.Conflict("Completed consultations cannot be cancelled.", code: "CANNOT_CANCEL_COMPLETED", traceId: httpContext.TraceIdentifier));

        if (consultation.Status is ConsultationStatus.Rejected or ConsultationStatus.Expired)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot cancel consultation in status '{consultation.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var reason = request.CancellationReason.Trim();
        var isPatient = string.Equals(currentUser.Role, "Patient", StringComparison.OrdinalIgnoreCase);
        var isRefundEligible = !isPatient ||
                               (consultation.ScheduledStartUtc.HasValue &&
                                (consultation.ScheduledStartUtc.Value - now) >= TimeSpan.FromHours(24));

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        consultation.Cancel(reason, currentUser.UserId.Value);

        if (consultation.AvailabilitySlotId.HasValue)
        {
            await db.AvailabilitySlots
                .Where(s => s.Id == consultation.AvailabilitySlotId.Value &&
                            !s.IsDeleted &&
                            s.StartAtUtc > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Status, SlotStatus.Available)
                    .SetProperty(s => s.ConsultationId, (Guid?)null)
                    .SetProperty(s => s.HeldUntilUtc, (DateTimeOffset?)null), ct);
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            consultation.TenantId,
            "Consultations",
            "Consultation",
            consultation.Id.ToString(),
            "CancelConsultation",
            null,
            JsonSerializer.Serialize(new
            {
                Status = consultation.Status.ToString(),
                IsRefundEligible = isRefundEligible,
                CancelledByRole = currentUser.Role
            }),
            reason,
            ct);

        var consultantUserId = await db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => p.Id == consultation.ConsultantProfileId)
            .Select(p => (Guid?)p.UserId)
            .FirstOrDefaultAsync(ct);

        await publisher.Publish(new ConsultationCancelledIntegrationEvent(
            consultation.Id,
            consultation.PatientId,
            null,
            isRefundEligible,
            currentUser.Role ?? "User",
            currentUser.UserId.Value,
            reason,
            now,
            consultantUserId,
            consultation.TenantId), ct);

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> GetMyConsultations(
        [AsParameters] PagedRequest pagedRequest,
        ConsultationStatus? status,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var query = db.Consultations.AsNoTracking().Where(c => !c.IsDeleted);

        if (string.Equals(currentUser.Role, "Patient", StringComparison.OrdinalIgnoreCase))
        {
            var patientId = currentUser.PatientId;
            if (!patientId.HasValue)
                return Results.BadRequest(ErrorResponse.BadRequest("Your session is missing patient details. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier));

            query = query.Where(c => c.PatientId == patientId.Value);
        }
        else if (string.Equals(currentUser.Role, "Consultant", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(currentUser.Role, "Pharmacist", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(currentUser.Role, "Doctor", StringComparison.OrdinalIgnoreCase))
        {
            var profile = await db.ConsultantProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

            if (profile is null)
                return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            query = query.Where(c => c.ConsultantProfileId == profile.Id);
        }

        if (status.HasValue)
            query = query.Where(c => c.Status == status.Value);

        query = query.OrderByDescending(c => c.RequestedAtUtc);

        var paged = await query.ToPagedResultAsync(pagedRequest, ct);
        var enrichedItems = await EnrichConsultationsAsync(paged.Items, db, userLookup, currentUser.UserId, ct);

        return Results.Ok(PagedResult<ConsultationResponse>.Create(
            enrichedItems,
            paged.TotalCount,
            paged.PageNumber,
            paged.PageSize));
    }

    private static async Task<IResult> GetConsultationById(
        Guid id,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IVideoProvider videoProvider,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var consultation = await db.Consultations
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var forbiddenResult = await EnsureConsultationParticipantAsync(consultation, currentUser, db, httpContext, ct);
        if (forbiddenResult is not null)
            return forbiddenResult;

        var chatRoom = await db.ChatRooms
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ConsultationId == consultation.Id && !r.IsDeleted, ct);

        var prescription = await db.Prescriptions
            .AsNoTracking()
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.ConsultationId == consultation.Id && !p.IsDeleted, ct);

        var activeVideoSession = await db.VideoSessions
            .AsNoTracking()
            .Where(v => v.ConsultationId == consultation.Id && !v.IsDeleted && v.SessionStatus == VideoSessionStatus.Active)
            .OrderByDescending(v => v.StartedAtUtc)
            .FirstOrDefaultAsync(ct);

        var latestVideoSession = activeVideoSession ?? await db.VideoSessions
            .AsNoTracking()
            .Where(v => v.ConsultationId == consultation.Id && !v.IsDeleted)
            .OrderByDescending(v => v.CreatedAt)
            .FirstOrDefaultAsync(ct);

        var serverUrl = videoProvider.ServerUrl;

        var chatRoomDto = chatRoom is null ? null : new ChatRoomDetailResponse(
            chatRoom.Id,
            chatRoom.IsReadOnly,
            chatRoom.OpenedAtUtc,
            chatRoom.ClosedAtUtc);

        PrescriptionDetailResponse? prescriptionDto = null;
        if (prescription is not null)
        {
            var itemDtos = prescription.Items.Select(MapPrescriptionItem).ToList();
            prescriptionDto = new PrescriptionDetailResponse(
                prescription.Id,
                prescription.PrescriptionNumber,
                prescription.ClinicalDiagnosisSummary,
                prescription.InteractionWarnings,
                prescription.DietaryAndLifestyleInstructions,
                prescription.DurationDays,
                prescription.PdfDocumentUrl,
                prescription.IssuedAtUtc,
                itemDtos);
        }

        var videoSessionDto = latestVideoSession is null ? null : new VideoSessionDetailResponse(
            latestVideoSession.Id,
            latestVideoSession.Id,
            "Jitsi",
            serverUrl,
            latestVideoSession.ExternalRoomName,
            $"{serverUrl}/{latestVideoSession.ExternalRoomName}",
            latestVideoSession.ProviderType.ToString(),
            latestVideoSession.ExternalRoomName,
            latestVideoSession.SessionStatus.ToString(),
            latestVideoSession.StartedAtUtc,
            latestVideoSession.EndedAtUtc,
            latestVideoSession.DurationSeconds);

        var enrichedConsultation = (await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct))[0];

        var response = new ConsultationDetailResponse(
            enrichedConsultation,
            chatRoom?.Id,
            chatRoom?.IsReadOnly ?? false,
            chatRoomDto,
            prescriptionDto,
            videoSessionDto,
            enrichedConsultation.UnreadMessageCount);

        return Results.Ok(response);
    }

    private static async Task<IResult> StartVideo(
        Guid id,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IVideoProvider videoProvider,
        IHubContext<ConsultationHub> hubContext,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var consultation = await db.Consultations
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (consultation.ConsultantProfileId != profile.Id)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (consultation.Status is not (ConsultationStatus.ActiveChat or ConsultationStatus.Confirmed or ConsultationStatus.InVideoCall))
        {
            return Results.Conflict(ErrorResponse.Conflict(
                $"Cannot start video call in consultation status '{consultation.Status}'. Must be ActiveChat, Confirmed, or InVideoCall.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));
        }

        var roomName = await videoProvider.CreateRoomAsync($"consultation-{consultation.Id:N}", ct);
        var consultantToken = await videoProvider.GenerateTokenAsync(
            roomName, currentUser.UserId.Value.ToString(), ct);

        var videoSession = VideoSession.Create(
            consultation.Id,
            currentUser.UserId.Value,
            VideoProviderType.Jitsi,
            roomName);

        videoSession.Start();
        db.VideoSessions.Add(videoSession);

        consultation.StartVideo();
        await db.SaveChangesAsync(ct);

        var chatRoom = await db.ChatRooms
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ConsultationId == consultation.Id && !r.IsDeleted, ct);

        var serverUrl = videoProvider.ServerUrl;
        var joinUrl = $"{serverUrl}/{roomName}";

        var videoPayload = new StartVideoResponse(
            videoSession.Id,
            consultation.Id,
            "Jitsi",
            serverUrl,
            roomName,
            joinUrl,
            consultantToken,
            VideoSessionStatus.Active.ToString(),
            videoSession.StartedAtUtc);

        if (chatRoom is not null)
        {
            await hubContext.Clients.Group(chatRoom.Id.ToString())
                .SendAsync("VideoCallStarted", videoPayload, ct);

            await hubContext.Clients.Group(chatRoom.Id.ToString())
                .SendAsync("IncomingVideoCall", videoPayload, ct);
        }

        return Results.Ok(videoPayload);
    }

    private static async Task<IResult> EndVideo(
        Guid id,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IVideoProvider videoProvider,
        IHubContext<ConsultationHub> hubContext,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var consultation = await db.Consultations
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (consultation.ConsultantProfileId != profile.Id)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var activeVideoSession = await db.VideoSessions
            .Where(v => v.ConsultationId == consultation.Id &&
                        v.SessionStatus == VideoSessionStatus.Active &&
                        !v.IsDeleted)
            .OrderByDescending(v => v.StartedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (activeVideoSession is not null)
        {
            activeVideoSession.End();
            await videoProvider.EndRoomAsync(activeVideoSession.ExternalRoomName, ct);
        }

        consultation.ReturnToChat();
        await db.SaveChangesAsync(ct);

        var chatRoom = await db.ChatRooms
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ConsultationId == consultation.Id && !r.IsDeleted, ct);

        var endEvent = new EndVideoResponse(
            consultation.Id,
            activeVideoSession?.Id,
            consultation.Status.ToString(),
            activeVideoSession?.EndedAtUtc,
            activeVideoSession?.DurationSeconds);

        if (chatRoom is not null)
        {
            await hubContext.Clients.Group(chatRoom.Id.ToString())
                .SendAsync("VideoCallEnded", endEvent, ct);
        }

        return Results.Ok(endEvent);
    }

    private static async Task<IResult> IssuePrescription(
        Guid id,
        IssuePrescriptionRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IPublisher publisher,
        IHubContext<ConsultationHub> hubContext,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var consultation = await db.Consultations
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (consultation.ConsultantProfileId != profile.Id)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (consultation.Status is not (ConsultationStatus.ActiveChat or ConsultationStatus.Confirmed or ConsultationStatus.InVideoCall))
        {
            return Results.Conflict(ErrorResponse.Conflict(
                $"Cannot issue prescription for consultation in status '{consultation.Status}'. Must be ActiveChat, Confirmed, or InVideoCall.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));
        }

        if (request.DurationDays <= 0)
            return Results.BadRequest(ErrorResponse.BadRequest("Prescription duration must be at least 1 day.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        if (request.Items is null || request.Items.Count == 0)
            return Results.BadRequest(ErrorResponse.BadRequest("Please add at least one item to the prescription.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var parsedItems = new List<(PrescriptionItemType Type, Guid? HerbId, CreatePrescriptionItemRequest Raw)>();
        var herbIdsToVerify = new HashSet<Guid>();

        foreach (var item in request.Items)
        {
            if (!Enum.TryParse<PrescriptionItemType>(item.ItemType, true, out var itemType))
                return Results.BadRequest(ErrorResponse.BadRequest("Item type must be Herb or Medication.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

            if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Dosage))
                return Results.BadRequest(ErrorResponse.BadRequest("Each prescription item must include a name and dosage.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

            if (itemType == PrescriptionItemType.Herb && item.HerbId.HasValue)
                herbIdsToVerify.Add(item.HerbId.Value);

            parsedItems.Add((itemType, itemType == PrescriptionItemType.Herb ? item.HerbId : null, item));
        }

        if (herbIdsToVerify.Count > 0)
        {
            var existingHerbIds = await db.HerbsCatalog
                .AsNoTracking()
                .Where(h => herbIdsToVerify.Contains(h.Id) && !h.IsDeleted)
                .Select(h => h.Id)
                .ToListAsync(ct);

            if (existingHerbIds.Count != herbIdsToVerify.Count)
                return Results.NotFound(ErrorResponse.NotFound("One or more referenced herbs could not be found.", code: "HERB_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        }

        var prescriptionNumber = $"RX-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();

        var prescription = Prescription.Create(
            consultation.Id,
            consultation.PatientId,
            profile.Id,
            prescriptionNumber,
            request.ClinicalDiagnosisSummary,
            request.InteractionWarnings,
            request.DietaryAndLifestyleInstructions,
            request.DurationDays,
            request.PdfDocumentUrl);

        foreach (var (itemType, herbId, raw) in parsedItems)
        {
            prescription.AddItem(PrescriptionItem.Create(
                prescription.Id,
                itemType,
                herbId,
                raw.Name.Trim(),
                raw.Dosage.Trim(),
                raw.Frequency,
                raw.Duration,
                raw.Instructions));
        }

        db.Prescriptions.Add(prescription);

        var chatRoom = await db.ChatRooms
            .FirstOrDefaultAsync(r => r.ConsultationId == consultation.Id && !r.IsDeleted, ct);

        chatRoom?.Close();
        consultation.Complete();

        await db.SaveChangesAsync(ct);

        var itemDtos = prescription.Items.Select(MapPrescriptionItem).ToList();
        var herbsJson = JsonSerializer.Serialize(itemDtos.Where(i => i.ItemType == PrescriptionItemType.Herb.ToString()));
        var medsJson = JsonSerializer.Serialize(itemDtos.Where(i => i.ItemType == PrescriptionItemType.Medication.ToString()));

        var integrationEvent = new PrescriptionIssuedIntegrationEvent(
            prescription.Id,
            consultation.Id,
            consultation.PatientId,
            profile.Id,
            prescriptionNumber,
            herbsJson,
            new DateTimeOffset(prescription.IssuedAtUtc, TimeSpan.Zero),
            medsJson);

        await publisher.Publish(integrationEvent, ct);

        if (chatRoom is not null)
        {
            await hubContext.Clients.Group(chatRoom.Id.ToString()).SendAsync("PrescriptionIssued", new
            {
                PrescriptionId = prescription.Id,
                PrescriptionNumber = prescription.PrescriptionNumber,
                ConsultationId = consultation.Id,
                IssuedAtUtc = prescription.IssuedAtUtc,
                IsChatClosed = true
            }, ct);
        }

        return Results.Ok(new PrescriptionResponse(
            prescription.Id,
            prescription.PrescriptionNumber,
            consultation.Id,
            consultation.PatientId,
            profile.Id,
            prescription.ClinicalDiagnosisSummary,
            prescription.InteractionWarnings,
            prescription.DietaryAndLifestyleInstructions,
            prescription.DurationDays,
            prescription.PdfDocumentUrl,
            prescription.IssuedAtUtc,
            consultation.Status.ToString(),
            chatRoom?.IsReadOnly ?? true,
            itemDtos));
    }

    private static async Task<IResult> GetConsultationMessages(
        Guid id,
        [AsParameters] PagedRequest pagedRequest,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var consultation = await db.Consultations
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var forbiddenResult = await EnsureConsultationParticipantAsync(consultation, currentUser, db, httpContext, ct);
        if (forbiddenResult is not null)
            return forbiddenResult;

        var chatRoom = await db.ChatRooms
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ConsultationId == id && !r.IsDeleted, ct);

        if (chatRoom is null)
            return Results.NotFound(ErrorResponse.NotFound("Chat room could not be found for this consultation.", code: "CHAT_ROOM_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var messages = await db.ChatMessages
            .AsNoTracking()
            .Where(m => m.ChatRoomId == chatRoom.Id && !m.IsDeleted)
            .OrderBy(m => m.SentAtUtc)
            .Select(m => new ChatMessageResponse(
                m.Id,
                m.ChatRoomId,
                m.SenderUserId,
                m.SenderRole.ToString(),
                m.MessageType.ToString(),
                m.MessageContent,
                m.AttachmentUrl,
                m.IsRead,
                m.SentAtUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(messages);
    }

    private static async Task<IResult> UploadAttachment(
        Guid id,
        IFormFile? file,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IFileStorageService fileStorage,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var consultation = await db.Consultations
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var forbiddenResult = await EnsureConsultationParticipantAsync(consultation, currentUser, db, httpContext, ct);
        if (forbiddenResult is not null)
            return forbiddenResult;

        if (file is null || file.Length == 0)
            return Results.BadRequest(ErrorResponse.BadRequest("Please attach a non-empty file.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        if (file.Length > MaxAttachmentBytes)
            return Results.BadRequest(ErrorResponse.BadRequest("Attachment size exceeds the 5 MB limit.", code: "FILE_TOO_LARGE", traceId: httpContext.TraceIdentifier));

        var extension = Path.GetExtension(file.FileName);
        if (!AllowedContentTypes.TryGetValue(file.ContentType, out var allowedExtensions) ||
            !allowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return Results.BadRequest(ErrorResponse.BadRequest("Only JPEG, PNG, WEBP images and PDF files are allowed.", code: "INVALID_FILE_TYPE", traceId: httpContext.TraceIdentifier));
        }

        await using var stream = file.OpenReadStream();
        var stored = await fileStorage.SaveAsync(
            stream,
            file.FileName,
            file.ContentType,
            $"consultations/{consultation.Id:N}",
            ct);

        var attachmentUrl = $"/api/consultations/{consultation.Id}/attachments/{stored.StoredFileName}";

        return Results.Ok(new AttachmentUploadResponse(
            attachmentUrl,
            stored.OriginalFileName,
            stored.ContentType,
            stored.SizeBytes));
    }

    private static async Task<IResult> DownloadAttachment(
        Guid id,
        string storedFileName,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IFileStorageService fileStorage,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var consultation = await db.Consultations
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);

        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var forbiddenResult = await EnsureConsultationParticipantAsync(consultation, currentUser, db, httpContext, ct);
        if (forbiddenResult is not null)
            return forbiddenResult;

        var fileResult = await fileStorage.OpenReadAsync($"consultations/{consultation.Id:N}", storedFileName, ct);
        if (fileResult is null)
            return Results.NotFound(ErrorResponse.NotFound("Attachment could not be found.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        return Results.File(fileResult.Value.Stream, fileResult.Value.ContentType);
    }

    private static async Task<IResult?> EnsureConsultationParticipantAsync(
        Consultation consultation,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.Equals(currentUser.Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
            return null;

        if (string.Equals(currentUser.Role, "Patient", StringComparison.OrdinalIgnoreCase))
        {
            if (currentUser.PatientId.HasValue && consultation.PatientId == currentUser.PatientId.Value)
                return null;

            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        if (string.Equals(currentUser.Role, "Consultant", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(currentUser.Role, "Pharmacist", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(currentUser.Role, "Doctor", StringComparison.OrdinalIgnoreCase))
        {
            var profile = await db.ConsultantProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId!.Value && !p.IsDeleted, ct);

            if (profile is not null && consultation.ConsultantProfileId == profile.Id)
                return null;

            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
    }

    private static PrescriptionItemDto MapPrescriptionItem(PrescriptionItem item) => new(
        item.Id,
        item.ItemType.ToString(),
        item.HerbId,
        item.Name,
        item.Dosage,
        item.Frequency,
        item.Duration,
        item.Instructions);

    private static async Task<IReadOnlyList<ConsultationResponse>> EnrichConsultationsAsync(
        IReadOnlyList<Consultation> consultations,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        Guid? currentUserId,
        CancellationToken ct)
    {
        if (consultations.Count == 0)
            return [];

        var consultantIds = consultations.Select(c => c.ConsultantProfileId).Distinct().ToArray();
        var consultationIds = consultations.Select(c => c.Id).Distinct().ToArray();
        var patientIds = consultations.Select(c => c.PatientId).Distinct().ToArray();

        var consultantProfiles = await db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => consultantIds.Contains(p.Id) && !p.IsDeleted)
            .Select(p => new { p.Id, p.UserId, Specialization = p.Specialization.ToString() })
            .ToDictionaryAsync(p => p.Id, ct);

        var chatRooms = await db.ChatRooms
            .AsNoTracking()
            .Where(r => consultationIds.Contains(r.ConsultationId) && !r.IsDeleted)
            .Select(r => new { r.ConsultationId, r.Id })
            .ToDictionaryAsync(r => r.ConsultationId, r => r.Id, ct);

        var chatRoomIds = chatRooms.Values.Distinct().ToArray();
        var messageStats = chatRoomIds.Length == 0
            ? new Dictionary<Guid, (int UnreadCount, DateTime? LastMessageAtUtc)>()
            : await db.ChatMessages
                .AsNoTracking()
                .Where(m => chatRoomIds.Contains(m.ChatRoomId) && !m.IsDeleted)
                .GroupBy(m => m.ChatRoomId)
                .Select(g => new
                {
                    ChatRoomId = g.Key,
                    UnreadCount = g.Count(m => !m.IsRead && (!currentUserId.HasValue || m.SenderUserId != currentUserId.Value)),
                    LastMessageAtUtc = g.Max(m => (DateTime?)m.SentAtUtc)
                })
                .ToDictionaryAsync(x => x.ChatRoomId, x => (x.UnreadCount, x.LastMessageAtUtc), ct);

        var patientNames = await userLookup.GetPatientNamesByIdsAsync(patientIds, ct);
        var consultantUserNames = await userLookup.GetUserNamesByIdsAsync(
            consultantProfiles.Values.Select(p => p.UserId),
            ct);

        return consultations.Select(c =>
        {
            consultantProfiles.TryGetValue(c.ConsultantProfileId, out var consultant);
            string? consultantName = null;
            if (consultant is not null)
                consultantUserNames.TryGetValue(consultant.UserId, out consultantName);

            Guid? chatRoomId = chatRooms.TryGetValue(c.Id, out var roomId) ? roomId : null;
            var unreadCount = 0;
            DateTime? lastMessageAtUtc = null;
            if (chatRoomId.HasValue && messageStats.TryGetValue(chatRoomId.Value, out var stats))
            {
                unreadCount = stats.UnreadCount;
                lastMessageAtUtc = stats.LastMessageAtUtc;
            }

            return new ConsultationResponse(
                c.Id,
                c.PatientId,
                c.ConsultantProfileId,
                c.TenantId,
                c.AgreedFeeAmount,
                c.ChiefComplaintAndSymptoms,
                c.ClinicalSummaryConsentGranted,
                c.Status.ToString(),
                c.RejectionReason,
                c.RequestedAtUtc,
                c.ExpiresAtUtc,
                c.AcceptedAtUtc,
                c.CompletedAtUtc,
                patientNames.GetValueOrDefault(c.PatientId),
                consultantName,
                consultant?.Specialization,
                chatRoomId,
                unreadCount,
                lastMessageAtUtc,
                c.AvailabilitySlotId,
                c.ScheduledStartUtc,
                c.ScheduledEndUtc,
                c.CancellationReason,
                c.CancelledAtUtc);
        }).ToList();
    }
}
