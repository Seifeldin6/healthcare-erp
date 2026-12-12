using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Consultations.Hubs;
using Erp.Modules.Consultations.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Modules.Consultations.Endpoints;

public static partial class ConsultationEndpoints
{
    internal const int MinRequestDurationHours = 1;
    internal const int MaxRequestDurationHours = 72;

    public static IEndpointRouteBuilder MapConsultationEndpoints(this IEndpointRouteBuilder app)
    {
        // Every write here except accepting a request finishes a consultation that already exists (reject, cancel,
        // video, prescription, chat), so it stays allowed while a tenant's Consultations module is read-only.
        var group = app.MapGroup("/api/consultations").AllowWhenModuleReadOnly();

        group.MapPost("/", CreateConsultation)
            .RequireAuthorization(Policies.PatientOnly)
            .RequireLegalAcceptance(LegalActivity.ConsultationRequest)
            .WithName("CreateConsultation")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DEPENDENT_NOT_LINKED", "DEPENDENT_WEIGHT_INVALID", "CONSULTANT_NOT_FOUND", "SUBSCRIPTION_INACTIVE", "MODULE_NOT_ENABLED", "CONSULTANT_UNAVAILABLE", "SLOT_UNAVAILABLE")
            .Produces<ConsultationResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/accept", AcceptConsultation)
            .RequireAuthorization(Policies.ClinicalStaff)
            .RequireLegalAcceptance()
            .BlockWhenModuleReadOnly()
            .WithName("AcceptConsultation")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "CONSULTATION_NOT_FOUND", "SUBSCRIPTION_INACTIVE", "CONSULTANT_SUSPENDED", "CONSULTANT_NOT_VERIFIED", "INVALID_STATUS_TRANSITION", "CONSULTATION_EXPIRED", "INVALID_AMOUNT", "SLOT_UNAVAILABLE")
            .Produces<ConsultationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/approve-fee", ApproveConsultationFee)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("ApproveConsultationFee")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<ConsultationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/reject", RejectConsultation)
            .RequireAuthorization(Policies.ClinicalStaff)
            .WithName("RejectConsultation")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "CONSULTATION_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<ConsultationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/cancel", CancelConsultation)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient, Roles.Consultant, Roles.Pharmacist, Roles.Doctor))
            .WithName("CancelConsultation")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "ALREADY_CANCELLED", "CANNOT_CANCEL_COMPLETED", "INVALID_STATUS_TRANSITION")
            .Produces<ConsultationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/", GetMyConsultations)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient, Roles.Consultant, Roles.Pharmacist, Roles.SuperAdmin, Roles.Doctor))
            .WithName("GetMyConsultations")
            .WithErrorCodes("CONSULTANT_NOT_FOUND")
            .Produces<PagedResult<ConsultationResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}", GetConsultationById)
            .RequireAuthorization()
            .WithName("GetConsultationById")
            .WithErrorCodes("CONSULTATION_NOT_FOUND")
            .Produces<ConsultationDetailResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/start-video", StartVideo)
            .RequireAuthorization(Policies.ClinicalStaff)
            .WithName("StartVideo")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "CONSULTATION_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            // The response holds the caller's video token.
            .WithoutIdempotency()
            .Produces<VideoJoinResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/join-video", JoinVideo)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient, Roles.Consultant, Roles.Pharmacist, Roles.Doctor))
            .WithName("JoinVideo")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "VIDEO_CALL_NOT_ACTIVE")
            // The response holds the caller's video token.
            .WithoutIdempotency()
            .Produces<VideoJoinResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/end-video", EndVideo)
            .RequireAuthorization(Policies.ClinicalStaff)
            .WithName("EndVideo")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "CONSULTATION_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<EndVideoResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/prescriptions", IssuePrescription)
            .RequireAuthorization(Policies.ClinicalStaff)
            .WithName("IssuePrescription")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "CONSULTATION_NOT_FOUND", "INVALID_STATUS_TRANSITION", "HERB_NOT_FOUND", "HERB_NOT_APPROVED", "INVALID_ATTACHMENT")
            .Produces<PrescriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/{id:guid}/messages", GetConsultationMessages)
            .RequireAuthorization()
            .WithName("GetConsultationMessages")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "CHAT_ROOM_NOT_FOUND")
            .Produces<PagedResult<ChatMessageResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        MapChatAndAttachmentEndpoints(group);

        return app;
    }

    private static async Task<IResult> CreateConsultation(
        CreateConsultationRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IIntegrationEventDispatcher events,
        ITenantModuleAccess moduleAccess,
        IPatientGuardianshipReader guardianships,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        // The patient always comes from the token; a client-supplied patient id is never trusted.
        var callerPatientId = currentUser.PatientId;
        if (!callerPatientId.HasValue || callerPatientId.Value == Guid.Empty)
            return Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));

        // For a dependent the consultation's patient is the child and the caller is recorded as the acting guardian. Anyone
        // without an open link gets the same answer whether or not the child exists.
        Guid? patientId = callerPatientId;
        if (request.DependentPatientId is { } dependentId)
        {
            if (dependentId == callerPatientId.Value || !await guardianships.IsGuardianOfAsync(callerPatientId.Value, dependentId, ct))
                return DependentNotLinked(httpContext);
            patientId = dependentId;
        }

        var consultant = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.ConsultantProfileId && !p.IsDeleted, ct);

        if (consultant is null)
            return Results.NotFound(ErrorResponse.NotFound("The selected consultant could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // A consultant who belongs to a tenant takes requests only while that tenant's Consultations access is Enabled;
        // independent consultants are not gated by modules.
        if (consultant.TenantId is { } consultantTenantId)
        {
            var access = await moduleAccess.GetAccessAsync(consultantTenantId, ModuleNames.Consultations, ct);
            if (access != ModuleAccess.Enabled)
                return ModuleGate.Denied(access, httpContext);
        }

        // A suspended consultant answers exactly like an unverified or unavailable one, so a patient
        // never learns that the platform suspended the account (owner decision, task 15b).
        if (!consultant.IsBookableByPatients)
            return Results.BadRequest(ErrorResponse.BadRequest("This consultant is currently unavailable for new consultations.", code: "CONSULTANT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

        var expiresAtUtc = DateTimeOffset.UtcNow.AddHours(request.DurationHours ?? 24);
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
            ApplyDependent(consultation, request, callerPatientId.Value, currentUser.UserId.Value);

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
            AddRequestedEvents(db, consultation, consultant.UserId);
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
            ApplyDependent(consultation, request, callerPatientId.Value, currentUser.UserId.Value);

            db.Consultations.Add(consultation);
            AddRequestedEvents(db, consultation, consultant.UserId);
            await db.SaveChangesAsync(ct);
        }

        await events.FlushPendingAsync(ct);

        if (consultation.IsForDependent)
        {
            await auditLogService.LogAsync(
                currentUser.UserId,
                consultation.TenantId,
                ModuleNames.Consultations,
                nameof(Consultation),
                consultation.Id.ToString(),
                "RequestConsultationForDependent",
                null,
                JsonSerializer.Serialize(new
                {
                    DependentPatientId = consultation.PatientId,
                    GuardianPatientId = consultation.ActingGuardianPatientId,
                    consultation.DependentWeightKg,
                    consultation.DependentWeightRecordedAtUtc,
                    consultation.ClinicalSummaryConsentGranted
                }),
                null,
                ct);
        }

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct, redactClinicalFields: IsSuperAdmin(currentUser));
        return Results.Created($"/api/consultations/{consultation.Id}", enriched[0]);
    }

    private static async Task<IResult> AcceptConsultation(
        Guid id,
        AcceptConsultationRequest? request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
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

        // A suspended consultant cannot take new paid work, even for requests that arrived earlier.
        if (profile.IsSuspended)
            return ConsultantEndpoints.Suspended(httpContext);

        if (!profile.IsVerified)
            return Results.Json(ErrorResponse.Forbidden("Only verified consultants can accept consultation requests.", code: "CONSULTANT_NOT_VERIFIED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (consultation.Status is not (ConsultationStatus.Pending or ConsultationStatus.PendingApproval))
        {
            return Results.Conflict(ErrorResponse.Conflict(
                $"Cannot accept consultation in status '{consultation.Status}'. Must be Pending or PendingApproval.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));
        }

        if (consultation.ExpiresAtUtc <= DateTimeOffset.UtcNow)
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

        var requestedFee = consultation.RequestedFeeAmount;
        var agreedFee = request?.Fee ?? requestedFee;
        if (agreedFee <= 0)
            return Results.BadRequest(ErrorResponse.BadRequest("The consultation fee must be greater than zero.", code: "INVALID_AMOUNT", traceId: httpContext.TraceIdentifier));

        consultation.Accept(agreedFee);

        if (consultation.AvailabilitySlotId.HasValue)
        {
            var slot = await db.AvailabilitySlots
                .FirstOrDefaultAsync(s => s.Id == consultation.AvailabilitySlotId.Value && !s.IsDeleted, ct);

            if (slot is null || slot.Status != SlotStatus.Held || slot.ConsultationId != consultation.Id)
                return Results.Conflict(ErrorResponse.Conflict("The held calendar slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

            slot.ExtendHold(DateTimeOffset.UtcNow.AddMinutes(30));
        }

        db.AddIntegrationEvent(new ConsultationAcceptedIntegrationEvent(
            consultation.Id,
            consultation.PatientId,
            currentUser.UserId.Value,
            agreedFee,
            agreedFee != requestedFee,
            DateTimeOffset.UtcNow));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(ErrorResponse.Conflict("The consultation was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));
        }

        await events.FlushPendingAsync(ct);

        if (agreedFee != requestedFee)
        {
            await auditLogService.LogAsync(
                currentUser.UserId,
                consultation.TenantId,
                ModuleNames.Consultations,
                nameof(Consultation),
                consultation.Id.ToString(),
                "ConsultationFeeOverride",
                JsonSerializer.Serialize(new { RequestedFeeAmount = requestedFee }),
                JsonSerializer.Serialize(new { AgreedFeeAmount = agreedFee, Status = consultation.Status.ToString() }),
                null,
                ct);
        }

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct, redactClinicalFields: IsSuperAdmin(currentUser));
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> ApproveConsultationFee(
        Guid id,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null || !currentUser.PatientId.HasValue)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var consultation = await db.Consultations.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, ct);
        if (consultation is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!await IsPatientSideAsync(consultation, currentUser.PatientId, httpContext.RequestServices.GetRequiredService<IPatientGuardianshipReader>(), ct))
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (consultation.Status != ConsultationStatus.AwaitingFeeApproval)
            return Results.Conflict(ErrorResponse.Conflict($"There is no fee change to approve in status '{consultation.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        consultation.ApproveFee();
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            consultation.TenantId,
            ModuleNames.Consultations,
            nameof(Consultation),
            consultation.Id.ToString(),
            "ApproveConsultationFee",
            JsonSerializer.Serialize(new { consultation.RequestedFeeAmount }),
            JsonSerializer.Serialize(new { consultation.AgreedFeeAmount, consultation.FeeApprovedAtUtc }),
            null,
            ct);

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> RejectConsultation(
        Guid id,
        RejectConsultationRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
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
                $"Cannot reject consultation in status '{consultation.Status}'. Must be Pending or PendingApproval.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));
        }

        consultation.Reject(request.RejectionReason);
        await CloseChatRoomAsync(db, consultation.Id, ct);

        if (consultation.AvailabilitySlotId.HasValue)
        {
            var slot = await db.AvailabilitySlots
                .FirstOrDefaultAsync(s => s.Id == consultation.AvailabilitySlotId.Value && !s.IsDeleted, ct);

            if (slot is not null && slot.ConsultationId == consultation.Id)
                slot.Release();
        }

        db.AddIntegrationEvent(new ConsultationRejectedIntegrationEvent(
            consultation.Id,
            consultation.PatientId,
            currentUser.UserId.Value,
            DateTimeOffset.UtcNow));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(ErrorResponse.Conflict("The consultation was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));
        }

        await events.FlushPendingAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            consultation.TenantId,
            ModuleNames.Consultations,
            nameof(Consultation),
            consultation.Id.ToString(),
            "RejectConsultation",
            null,
            JsonSerializer.Serialize(new { Status = consultation.Status.ToString() }),
            request.RejectionReason,
            ct);

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct, redactClinicalFields: IsSuperAdmin(currentUser));
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> CancelConsultation(
        Guid id,
        CancelConsultationRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        VideoCallService videoCalls,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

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
        var isPatient = string.Equals(currentUser.Role, Roles.Patient, StringComparison.OrdinalIgnoreCase);

        var consultantUserId = await db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => p.Id == consultation.ConsultantProfileId)
            .Select(p => (Guid?)p.UserId)
            .FirstOrDefaultAsync(ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockConsultationRowAsync(db, consultation.Id, exclusive: true, ct);

        // Patient cancellation is refundable only while the consultant has not started (no consultant message, no video
        // session) and, for a scheduled consultation, at least 24 hours before the start. After that only the consultant
        // can issue a refund (from its own payments). A consultant cancellation is always refundable. Decided under the
        // row lock, so a first consultant message committing at the same time is either seen here or refused.
        var isRefundEligible = true;
        if (isPatient)
        {
            var consultantStarted = await HasConsultantStartedAsync(db, consultation.Id, consultantUserId, ct);
            var scheduledWindowOk = !consultation.ScheduledStartUtc.HasValue ||
                                    (consultation.ScheduledStartUtc.Value - now) >= TimeSpan.FromHours(24);
            isRefundEligible = !consultantStarted && scheduledWindowOk;
        }

        consultation.Cancel(reason, currentUser.UserId.Value);
        await CloseChatRoomAsync(db, consultation.Id, ct);

        var endedVideoSessions = await videoCalls.EndActiveSessionsAsync(consultation.Id, ct);

        // Only release the slot while it still belongs to this consultation: after an expired hold it may already be
        // held or booked by another patient.
        if (consultation.AvailabilitySlotId.HasValue)
        {
            await db.AvailabilitySlots
                .Where(s => s.Id == consultation.AvailabilitySlotId.Value &&
                            s.ConsultationId == consultation.Id &&
                            !s.IsDeleted &&
                            s.StartAtUtc > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Status, SlotStatus.Available)
                    .SetProperty(s => s.ConsultationId, (Guid?)null)
                    .SetProperty(s => s.HeldUntilUtc, (DateTimeOffset?)null), ct);
        }

        db.AddIntegrationEvent(new ConsultationCancelledIntegrationEvent(
            consultation.Id,
            consultation.PatientId,
            null,
            isRefundEligible,
            currentUser.Role ?? SystemActor.UnknownRole,
            currentUser.UserId.Value,
            reason,
            now,
            consultantUserId,
            consultation.TenantId));

        // xmin on the consultation: of two concurrent cancellations (or a cancellation racing a payment confirmation)
        // only one commits; the other rolls back, including its slot release.
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct);
            return Results.Conflict(ErrorResponse.Conflict("The consultation was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));
        }

        await tx.CommitAsync(ct);
        await events.FlushPendingAsync(ct);
        await videoCalls.CloseEndedRoomsAsync(consultation.Id, consultation.Status.ToString(), endedVideoSessions);

        await auditLogService.LogAsync(
            currentUser.UserId,
            consultation.TenantId,
            ModuleNames.Consultations,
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

        var enriched = await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct, redactClinicalFields: IsSuperAdmin(currentUser));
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

        if (string.Equals(currentUser.Role, Roles.Patient, StringComparison.OrdinalIgnoreCase))
        {
            var patientId = currentUser.PatientId;
            if (!patientId.HasValue)
                return Results.BadRequest(ErrorResponse.BadRequest("Your session is missing patient details. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier));

            // Own consultations, and those the caller requested for a dependent while the family link is still open.
            var me = patientId.Value;
            var dependentIds = (await httpContext.RequestServices.GetRequiredService<IPatientGuardianshipReader>().GetDependentIdsAsync(me, ct)).ToArray();
            query = query.Where(c =>
                (c.ActingGuardianPatientId == null && c.PatientId == me) ||
                (c.ActingGuardianPatientId == me && dependentIds.Contains(c.PatientId)));
        }
        else if (string.Equals(currentUser.Role, Roles.Consultant, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(currentUser.Role, Roles.Pharmacist, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(currentUser.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase))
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
        var enrichedItems = await EnrichConsultationsAsync(paged.Items, db, userLookup, currentUser.UserId, ct, redactClinicalFields: IsSuperAdmin(currentUser));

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

        var chatRoomDto = chatRoom is null ? null : new ChatRoomDetailResponse(
            chatRoom.Id,
            chatRoom.IsReadOnly,
            chatRoom.OpenedAtUtc,
            chatRoom.ClosedAtUtc);

        PrescriptionDetailResponse? prescriptionDto = null;
        if (prescription is not null && !IsSuperAdmin(currentUser))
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

        // Room details go to the two participants only; a token is never part of the detail (join-video issues it).
        var exposeRoom = !IsSuperAdmin(currentUser);
        var roomAddress = latestVideoSession is null ? null : videoProvider.GetRoomAddress(latestVideoSession.ExternalRoomName);
        var videoSessionDto = latestVideoSession is null ? null : new VideoSessionDetailResponse(
            latestVideoSession.Id,
            latestVideoSession.Id,
            videoProvider.ProviderName,
            roomAddress!.ServerUrl,
            exposeRoom ? roomAddress.RoomName : null,
            exposeRoom ? roomAddress.JoinUrl : null,
            latestVideoSession.ProviderType.ToString(),
            exposeRoom ? latestVideoSession.ExternalRoomName : null,
            latestVideoSession.SessionStatus.ToString(),
            latestVideoSession.StartedAtUtc,
            latestVideoSession.EndedAtUtc,
            latestVideoSession.DurationSeconds);

        var enrichedConsultation = (await EnrichConsultationsAsync([consultation], db, userLookup, currentUser.UserId, ct, redactClinicalFields: IsSuperAdmin(currentUser)))[0];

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
        VideoCallService videoCalls,
        IAuditLogService auditLogService,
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

        // Room names are random and stored on the session: a consultation id (visible to more roles) never reveals the room.
        // Starting again replaces the previous call: its session ends in the same transaction and its room is closed.
        var previousSessions = await videoCalls.EndActiveSessionsAsync(consultation.Id, ct);

        var videoSession = VideoSession.Create(
            consultation.Id,
            currentUser.UserId.Value,
            VideoProviderType.Jitsi,
            videoProvider.CreateRoomName());

        videoSession.Start();
        db.VideoSessions.Add(videoSession);

        // Always writes the consultation row, so its xmin token turns a concurrent start, end or cancellation into
        // 409 CONCURRENCY_CONFLICT instead of a second active session.
        consultation.StartVideo();
        await db.SaveChangesAsync(ct);

        await videoCalls.CloseEndedRoomsAsync(consultation.Id, consultation.Status.ToString(), previousSessions);

        var ticket = await videoCalls.IssueTicketAsync(videoSession, currentUser.UserId.Value, isModerator: true, ct);

        var chatRoom = await db.ChatRooms
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ConsultationId == consultation.Id && !r.IsDeleted, ct);

        // The broadcast carries neither the room nor a token; each participant gets its own token from join-video.
        if (chatRoom is not null)
        {
            var broadcast = new VideoCallStartedEvent(
                videoSession.Id,
                consultation.Id,
                videoProvider.ProviderName,
                videoSession.SessionStatus.ToString(),
                videoSession.StartedAtUtc);

            await hubContext.Clients.Group(chatRoom.Id.ToString())
                .SendAsync("VideoCallStarted", broadcast, ct);

            await hubContext.Clients.Group(chatRoom.Id.ToString())
                .SendAsync("IncomingVideoCall", broadcast, ct);
        }

        await auditLogService.LogAsync(
            currentUser.UserId,
            consultation.TenantId,
            ModuleNames.Consultations,
            nameof(VideoSession),
            videoSession.Id.ToString(),
            "StartVideoCall",
            null,
            JsonSerializer.Serialize(new { ConsultationId = consultation.Id, Provider = videoProvider.ProviderName, ReplacedSessions = previousSessions.Count, TokenExpiresAtUtc = ticket.ExpiresAtUtc }),
            null,
            ct);

        return Results.Ok(ToVideoJoinResponse(videoSession, consultation.Id, videoProvider.ProviderName, ticket));
    }

    // The patient or the consultant of the consultation gets its own token for the active call. Anyone else, SuperAdmin
    // included, is refused; once the call ends no token is issued for it again.
    private static async Task<IResult> JoinVideo(
        Guid id,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IVideoProvider videoProvider,
        VideoCallService videoCalls,
        IAuditLogService auditLogService,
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

        var forbiddenResult = await EnsureConsultationParticipantAsync(consultation, currentUser, db, httpContext, ct, allowSuperAdmin: false);
        if (forbiddenResult is not null)
            return forbiddenResult;

        var activeSession = consultation.Status != ConsultationStatus.InVideoCall ? null : await db.VideoSessions
            .AsNoTracking()
            .Where(v => v.ConsultationId == consultation.Id && v.SessionStatus == VideoSessionStatus.Active && !v.IsDeleted)
            .OrderByDescending(v => v.StartedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (activeSession is null)
            return Results.Conflict(ErrorResponse.Conflict("No video call is in progress for this consultation.", code: "VIDEO_CALL_NOT_ACTIVE", traceId: httpContext.TraceIdentifier));

        var isModerator = !string.Equals(currentUser.Role, Roles.Patient, StringComparison.OrdinalIgnoreCase);
        var ticket = await videoCalls.IssueTicketAsync(activeSession, currentUser.UserId.Value, isModerator, ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            consultation.TenantId,
            ModuleNames.Consultations,
            nameof(VideoSession),
            activeSession.Id.ToString(),
            "JoinVideoCall",
            null,
            JsonSerializer.Serialize(new { ConsultationId = consultation.Id, Role = currentUser.Role, IsModerator = isModerator, TokenExpiresAtUtc = ticket.ExpiresAtUtc }),
            null,
            ct);

        return Results.Ok(ToVideoJoinResponse(activeSession, consultation.Id, videoProvider.ProviderName, ticket));
    }

    private static VideoJoinResponse ToVideoJoinResponse(VideoSession session, Guid consultationId, string provider, VideoJoinTicket ticket) => new(
        session.Id,
        consultationId,
        provider,
        ticket.Address.ServerUrl,
        ticket.Address.RoomName,
        ticket.Address.JoinUrl,
        ticket.Token,
        ticket.ExpiresAtUtc,
        ticket.IsModerator,
        session.SessionStatus.ToString(),
        session.StartedAtUtc);

    private static async Task<IResult> EndVideo(
        Guid id,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        VideoCallService videoCalls,
        IAuditLogService auditLogService,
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

        // Returning to chat from any other status would revive unpaid, cancelled or completed consultations.
        if (consultation.Status != ConsultationStatus.InVideoCall)
        {
            return Results.Conflict(ErrorResponse.Conflict(
                $"Cannot end a video call in consultation status '{consultation.Status}'. Must be InVideoCall.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));
        }

        var endedSessions = await videoCalls.EndActiveSessionsAsync(consultation.Id, ct);

        consultation.ReturnToChat();
        await db.SaveChangesAsync(ct);

        // After commit: the room is closed on the video server (when supported) and VideoCallEnded goes to the room.
        await videoCalls.CloseEndedRoomsAsync(consultation.Id, consultation.Status.ToString(), endedSessions);

        var endedSession = endedSessions.OrderByDescending(s => s.StartedAtUtc).FirstOrDefault();
        await auditLogService.LogAsync(
            currentUser.UserId,
            consultation.TenantId,
            ModuleNames.Consultations,
            nameof(VideoSession),
            endedSession?.Id.ToString() ?? consultation.Id.ToString(),
            "EndVideoCall",
            null,
            JsonSerializer.Serialize(new { ConsultationId = consultation.Id, EndedSessions = endedSessions.Count, endedSession?.DurationSeconds }),
            null,
            ct);

        return Results.Ok(new EndVideoResponse(
            consultation.Id,
            endedSession?.Id,
            consultation.Status.ToString(),
            endedSession?.EndedAtUtc,
            endedSession?.DurationSeconds));
    }

    private static async Task<IResult> IssuePrescription(
        Guid id,
        IssuePrescriptionRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IMediaFileService media,
        IAuditLogService auditLogService,
        VideoCallService videoCalls,
        IIntegrationEventDispatcher events,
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

        var parsedItems = new List<(PrescriptionItemType Type, Guid? HerbId, CreatePrescriptionItemRequest Raw)>();
        var herbIdsToVerify = new HashSet<Guid>();

        foreach (var item in request.Items)
        {
            var itemType = Enum.Parse<PrescriptionItemType>(item.ItemType, ignoreCase: true);

            if (itemType == PrescriptionItemType.Herb && item.HerbId.HasValue)
                herbIdsToVerify.Add(item.HerbId.Value);

            parsedItems.Add((itemType, itemType == PrescriptionItemType.Herb ? item.HerbId : null, item));
        }

        if (herbIdsToVerify.Count > 0)
        {
            var herbs = await db.HerbsCatalog
                .AsNoTracking()
                .Where(h => herbIdsToVerify.Contains(h.Id) && !h.IsDeleted)
                .Select(h => new { h.Id, h.IsApprovedForPrescription })
                .ToListAsync(ct);

            if (herbs.Count != herbIdsToVerify.Count)
                return Results.NotFound(ErrorResponse.NotFound("One or more referenced herbs could not be found.", code: "HERB_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            if (herbs.Any(h => !h.IsApprovedForPrescription))
                return Results.BadRequest(ErrorResponse.BadRequest("One or more referenced herbs are not approved for prescription.", code: "HERB_NOT_APPROVED", traceId: httpContext.TraceIdentifier));
        }

        // A prescription document must be a PDF the consultant uploaded to this consultation, never an arbitrary link.
        string? pdfDocumentUrl = null;
        if (!string.IsNullOrWhiteSpace(request.PdfDocumentUrl))
        {
            var document = ChatService.TryParseAttachmentReference(request.PdfDocumentUrl, consultation.Id, out var documentFileId)
                ? await media.GetAsync(ChatService.ScopeOf(consultation.Id), documentFileId, ct)
                : null;
            if (document is null ||
                document.UploadedByUserId != currentUser.UserId.Value ||
                document.Kind != nameof(MediaKind.Pdf) ||
                document.Status is nameof(MediaFileStatus.PendingUpload) or nameof(MediaFileStatus.Rejected) or nameof(MediaFileStatus.Failed) or nameof(MediaFileStatus.Expired))
            {
                return Results.BadRequest(ErrorResponse.BadRequest("The prescription document must be a PDF you uploaded to this consultation.", code: "INVALID_ATTACHMENT", traceId: httpContext.TraceIdentifier));
            }

            pdfDocumentUrl = ChatService.AttachmentReference(consultation.Id, document.Id);
        }

        var prescriptionNumber = $"RX-{DateTimeOffset.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();

        var prescription = Prescription.Create(
            consultation.Id,
            consultation.PatientId,
            profile.Id,
            prescriptionNumber,
            request.ClinicalDiagnosisSummary,
            request.InteractionWarnings,
            request.DietaryAndLifestyleInstructions,
            request.DurationDays,
            pdfDocumentUrl);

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

        // Completing from a video call ends the call too, so no session stays open after the consultation.
        var endedVideoSessions = await videoCalls.EndActiveSessionsAsync(consultation.Id, ct);

        var itemDtos = prescription.Items.Select(MapPrescriptionItem).ToList();
        var herbsJson = JsonSerializer.Serialize(itemDtos.Where(i => i.ItemType == PrescriptionItemType.Herb.ToString()));
        var medsJson = JsonSerializer.Serialize(itemDtos.Where(i => i.ItemType == PrescriptionItemType.Medication.ToString()));

        db.AddIntegrationEvent(new PrescriptionIssuedIntegrationEvent(
            prescription.Id,
            consultation.Id,
            consultation.PatientId,
            profile.Id,
            prescriptionNumber,
            herbsJson,
            prescription.IssuedAtUtc,
            medsJson));

        // Core starts the payout hold of the consultant's earnings for this consultation from this moment.
        db.AddIntegrationEvent(new ConsultationCompletedIntegrationEvent(
            consultation.Id,
            profile.UserId,
            consultation.PatientId,
            consultation.CompletedAtUtc!.Value));

        await db.SaveChangesAsync(ct);
        await events.FlushPendingAsync(ct);

        await videoCalls.CloseEndedRoomsAsync(consultation.Id, consultation.Status.ToString(), endedVideoSessions);

        await auditLogService.LogAsync(
            currentUser.UserId,
            consultation.TenantId,
            ModuleNames.Consultations,
            nameof(Prescription),
            prescription.Id.ToString(),
            "IssueConsultationPrescription",
            null,
            JsonSerializer.Serialize(new
            {
                ConsultationId = consultation.Id,
                prescription.PrescriptionNumber,
                Items = itemDtos.Select(i => new { i.ItemType, i.HerbId, i.Name, i.Dosage, i.Frequency, i.Duration }),
                HasDocument = pdfDocumentUrl is not null
            }),
            null,
            ct);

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
        ChatService chat,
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

        var forbiddenResult = await EnsureConsultationParticipantAsync(consultation, currentUser, db, httpContext, ct, allowSuperAdmin: false);
        if (forbiddenResult is not null)
            return forbiddenResult;

        var chatRoom = await db.ChatRooms
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ConsultationId == id && !r.IsDeleted, ct);

        if (chatRoom is null)
            return Results.NotFound(ErrorResponse.NotFound("Chat room could not be found for this consultation.", code: "CHAT_ROOM_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var page = await db.ChatMessages
            .AsNoTracking()
            .Where(m => m.ChatRoomId == chatRoom.Id && !m.IsDeleted)
            .OrderBy(m => m.SentAtUtc)
            .ThenBy(m => m.Id)
            .ToPagedResultAsync(pagedRequest, ct);

        var items = await chat.MapManyAsync(consultation.Id, page.Items, ct);
        return Results.Ok(PagedResult<ChatMessageResponse>.Create(items, page.TotalCount, page.PageNumber, page.PageSize));
    }

    internal static async Task<IResult?> EnsureConsultationParticipantAsync(
        Consultation consultation,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        HttpContext httpContext,
        CancellationToken ct,
        bool allowSuperAdmin = true)
    {
        // Chat messages and attachments are visible only to the patient and the consultant; SuperAdmin never reads chat content.
        if (string.Equals(currentUser.Role, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase))
        {
            return allowSuperAdmin
                ? null
                : Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        if (string.Equals(currentUser.Role, Roles.Patient, StringComparison.OrdinalIgnoreCase))
        {
            var guardianships = httpContext.RequestServices.GetRequiredService<IPatientGuardianshipReader>();
            if (await IsPatientSideAsync(consultation, currentUser.PatientId, guardianships, ct))
                return null;

            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        if (string.Equals(currentUser.Role, Roles.Consultant, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(currentUser.Role, Roles.Pharmacist, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(currentUser.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase))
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

    // The patient of an own consultation, or the acting guardian of a dependent's consultation while the family link is open.
    internal static async Task<bool> IsPatientSideAsync(Consultation consultation, Guid? callerPatientId, IPatientGuardianshipReader guardianships, CancellationToken ct)
    {
        if (!consultation.IsPatientSide(callerPatientId))
            return false;

        return !consultation.IsForDependent ||
               await guardianships.IsGuardianOfAsync(callerPatientId!.Value, consultation.PatientId, ct);
    }

    // Orders a patient cancellation (exclusive, deciding refund eligibility) against chat messages (shared): a chat message
    // does not change the consultation's xmin, so the row version alone cannot catch a first consultant message.
    internal static Task LockConsultationRowAsync(ConsultationsDbContext db, Guid consultationId, bool exclusive, CancellationToken ct)
        => exclusive
            ? db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM consultations.consultations WHERE \"Id\" = {consultationId} FOR UPDATE", ct)
            : db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM consultations.consultations WHERE \"Id\" = {consultationId} FOR SHARE", ct);

    internal static async Task<bool> HasConsultantStartedAsync(ConsultationsDbContext db, Guid consultationId, Guid? consultantUserId, CancellationToken ct)
    {
        if (await db.VideoSessions.AsNoTracking().AnyAsync(v => v.ConsultationId == consultationId && !v.IsDeleted, ct))
            return true;

        if (!consultantUserId.HasValue)
            return false;

        var consultantId = consultantUserId.Value;
        return await (
            from m in db.ChatMessages.AsNoTracking()
            join r in db.ChatRooms.AsNoTracking() on m.ChatRoomId equals r.Id
            where r.ConsultationId == consultationId && !m.IsDeleted && m.SenderUserId == consultantId
            select m.Id).AnyAsync(ct);
    }

    internal static async Task CloseChatRoomAsync(ConsultationsDbContext db, Guid consultationId, CancellationToken ct)
    {
        var room = await db.ChatRooms.FirstOrDefaultAsync(r => r.ConsultationId == consultationId && !r.IsDeleted, ct);
        if (room is not null && !room.IsReadOnly)
            room.Close();
    }

    private static void AddRequestedEvents(ConsultationsDbContext db, Consultation consultation, Guid consultantUserId)
    {
        db.AddIntegrationEvent(new ConsultationRequestedIntegrationEvent(consultation.Id, consultation.PatientId, consultantUserId, consultation.ExpiresAtUtc, DateTimeOffset.UtcNow));
        if (consultation.IsForDependent)
        {
            db.AddIntegrationEvent(new DependentWeightRecordedIntegrationEvent(
                consultation.Id,
                consultation.PatientId,
                consultation.ActingGuardianPatientId!.Value,
                consultation.ActingGuardianUserId!.Value,
                consultation.DependentWeightKg!.Value,
                consultation.DependentWeightRecordedAtUtc!.Value));
        }
    }

    private static void ApplyDependent(Consultation consultation, CreateConsultationRequest request, Guid guardianPatientId, Guid guardianUserId)
    {
        if (request.DependentPatientId.HasValue)
            consultation.RequestedByGuardian(guardianPatientId, guardianUserId, request.DependentWeightKg ?? 0m, DateTimeOffset.UtcNow);
    }

    internal static IResult DependentNotLinked(HttpContext httpContext)
        => Results.Json(ErrorResponse.Forbidden("You are not linked to this patient as a guardian.", code: "DEPENDENT_NOT_LINKED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

    private static PrescriptionItemDto MapPrescriptionItem(PrescriptionItem item) => new(
        item.Id,
        item.ItemType.ToString(),
        item.HerbId,
        item.Name,
        item.Dosage,
        item.Frequency,
        item.Duration,
        item.Instructions);

    // Chief complaint, symptoms, free-text reasons, prescriptions and patient names: SuperAdmin never receives them.
    private static bool IsSuperAdmin(ICurrentUserService currentUser)
        => string.Equals(currentUser.Role, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase);

    private static async Task<IReadOnlyList<ConsultationResponse>> EnrichConsultationsAsync(
        IReadOnlyList<Consultation> consultations,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        Guid? currentUserId,
        CancellationToken ct,
        bool redactClinicalFields = false)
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
            ? new Dictionary<Guid, (int UnreadCount, DateTimeOffset? LastMessageAtUtc)>()
            : await db.ChatMessages
                .AsNoTracking()
                .Where(m => chatRoomIds.Contains(m.ChatRoomId) && !m.IsDeleted)
                .GroupBy(m => m.ChatRoomId)
                .Select(g => new
                {
                    ChatRoomId = g.Key,
                    UnreadCount = g.Count(m => !m.IsRead && (!currentUserId.HasValue || m.SenderUserId != currentUserId.Value)),
                    LastMessageAtUtc = g.Max(m => (DateTimeOffset?)m.SentAtUtc)
                })
                .ToDictionaryAsync(x => x.ChatRoomId, x => (x.UnreadCount, x.LastMessageAtUtc), ct);

        var patientNames = await userLookup.GetPatientNamesByIdsAsync(patientIds, ct);

        // The consultant sees a child's age next to the weight before prescribing.
        var dependentIds = consultations.Where(c => c.IsForDependent).Select(c => c.PatientId).Distinct().ToArray();
        IReadOnlyDictionary<Guid, PatientBasicInfo> dependentBasics = dependentIds.Length == 0 || redactClinicalFields
            ? new Dictionary<Guid, PatientBasicInfo>()
            : await userLookup.GetPatientBasicsAsync(dependentIds, null, ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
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
            DateTimeOffset? lastMessageAtUtc = null;
            if (chatRoomId.HasValue && messageStats.TryGetValue(chatRoomId.Value, out var stats))
            {
                unreadCount = stats.UnreadCount;
                lastMessageAtUtc = stats.LastMessageAtUtc;
            }

            DateOnly? dependentDateOfBirth = c.IsForDependent && dependentBasics.TryGetValue(c.PatientId, out var basics) ? basics.DateOfBirth : null;
            var ageMonths = dependentDateOfBirth is { } dob ? AgeInMonths(dob, today) : (int?)null;

            return new ConsultationResponse(
                c.Id,
                c.PatientId,
                c.ConsultantProfileId,
                c.TenantId,
                c.AgreedFeeAmount,
                redactClinicalFields ? null : c.ChiefComplaintAndSymptoms,
                c.ClinicalSummaryConsentGranted,
                c.Status.ToString(),
                redactClinicalFields ? null : c.RejectionReason,
                c.RequestedAtUtc,
                c.ExpiresAtUtc,
                c.AcceptedAtUtc,
                c.CompletedAtUtc,
                redactClinicalFields ? null : patientNames.GetValueOrDefault(c.PatientId),
                consultantName,
                consultant?.Specialization,
                chatRoomId,
                unreadCount,
                lastMessageAtUtc,
                c.AvailabilitySlotId,
                c.ScheduledStartUtc,
                c.ScheduledEndUtc,
                redactClinicalFields ? null : c.CancellationReason,
                c.CancelledAtUtc,
                c.RefundedAtUtc,
                c.RequestedFeeAmount,
                c.FeeApprovedAtUtc,
                c.IsForDependent,
                c.ActingGuardianPatientId,
                redactClinicalFields ? null : c.DependentWeightKg,
                redactClinicalFields ? null : c.DependentWeightRecordedAtUtc,
                dependentDateOfBirth,
                ageMonths / 12,
                ageMonths);
        }).ToList();
    }

    private static int AgeInMonths(DateOnly dateOfBirth, DateOnly today)
    {
        var months = (today.Year - dateOfBirth.Year) * 12 + today.Month - dateOfBirth.Month;
        if (today.Day < dateOfBirth.Day)
            months--;
        return Math.Max(months, 0);
    }
}
