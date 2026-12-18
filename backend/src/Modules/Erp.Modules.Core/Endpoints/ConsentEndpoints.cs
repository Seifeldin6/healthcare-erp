using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Legal;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

// Patient consents: health-data processing, history sharing (one platform-wide consent) and telemedicine. The patient
// grants and withdraws them in the app; front desk staff record a consent the patient signed on paper and read only the
// consent status (booleans and dates), never the patient's history.
public static class ConsentEndpoints
{
    public static IEndpointRouteBuilder MapConsentEndpoints(this IEndpointRouteBuilder app)
    {
        var patient = app.MapGroup("/api/core/patients/me/consents").RequireAuthorization(Policies.PatientOnly);

        patient.MapGet("/", GetMyConsents)
            .WithName("GetMyConsents")
            .WithSummary("Own consent grants and withdrawals, newest first.")
            .Produces<PagedResult<PatientConsentResponse>>(StatusCodes.Status200OK);

        patient.MapGet("/status", GetMyConsentStatus)
            .WithName("GetMyConsentStatus")
            .Produces<ConsentStatusResponse>(StatusCodes.Status200OK);

        patient.MapPost("/", GrantMyConsent)
            .WithName("GrantMyConsent")
            .WithSummary("Grants a consent for the given consent text version (the version in force or the upcoming one); also records the acceptance of that text.")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", LegalRecordService.DocumentNotFoundCode, LegalRecordService.VersionOutdatedCode)
            .Produces<PatientConsentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        patient.MapPost("/{consentType}/withdraw", WithdrawMyConsent)
            .WithName("WithdrawMyConsent")
            .WithSummary("Withdraws the active consent of this type. Withdrawing history sharing applies to the next read; withdrawing health-data processing blocks new activity but deletes no record.")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "BAD_REQUEST", "CONSENT_NOT_FOUND")
            .Produces<PatientConsentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        var desk = app.MapGroup("/api/tenant/patients/{patientId:guid}").RequireAuthorization(Policies.PatientConsentDesk);

        desk.MapPost("/consents", RecordSignedConsent)
            .WithName("RecordSignedPatientConsent")
            .WithSummary("Records a consent the patient signed at the desk (scan or paper reference). Accepts a client-generated id and can be sent in an offline sync batch.")
            .WithErrorCodes("TENANT_REQUIRED", "PATIENT_NOT_FOUND", "FILE_NOT_FOUND", "DUPLICATE_RESOURCE", LegalRecordService.DocumentNotFoundCode, LegalRecordService.VersionOutdatedCode)
            .Produces<PatientConsentResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        desk.MapGet("/consent-status", GetPatientConsentStatus)
            .WithName("GetPatientConsentStatus")
            .WithSummary("Whether each consent is active, with dates only.")
            .WithErrorCodes("TENANT_REQUIRED", "PATIENT_NOT_FOUND")
            .Produces<ConsentStatusResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetMyConsents(
        [AsParameters] PagedRequest paged,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } patientId)
            return InvalidPatient(httpContext);

        var query =
            from c in db.PatientConsents.AsNoTracking()
            where c.PatientId == patientId
            join v in db.LegalDocumentVersions.AsNoTracking() on c.DocumentVersionId equals v.Id
            orderby c.GrantedAtUtc descending, c.Id
            select new PatientConsentResponse(
                c.Id,
                c.ConsentType.ToString(),
                c.DocumentVersionId,
                v.VersionNumber,
                c.Method.ToString(),
                c.GrantedAtUtc,
                c.WithdrawnAtUtc,
                c.WithdrawnAtUtc == null,
                c.PaperReference);

        return Results.Ok(await query.ToPagedResultAsync(paged, ct));
    }

    private static async Task<IResult> GetMyConsentStatus(ICurrentUserService currentUser, CoreDbContext db, HttpContext httpContext, CancellationToken ct)
        => currentUser.PatientId is { } patientId
            ? Results.Ok(await StatusAsync(db, patientId, ct))
            : InvalidPatient(httpContext);

    private static async Task<IResult> GrantMyConsent(
        GrantConsentRequest request,
        ICurrentUserService currentUser,
        LegalRecordService records,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } patientId || currentUser.UserId is not { } userId)
            return InvalidPatient(httpContext);

        var consent = await records.GrantByPatientAsync(
            userId, patientId, request.ConsentType, request.DocumentVersionId,
            LegalEndpoints.Context(AcceptanceChannel.PatientApp, request.Locale, request.ClientInfo, httpContext), ct);
        return Results.Ok(await ToResponseAsync(db, consent, ct));
    }

    private static async Task<IResult> WithdrawMyConsent(
        string consentType,
        ICurrentUserService currentUser,
        LegalRecordService records,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } patientId || currentUser.UserId is not { } userId)
            return InvalidPatient(httpContext);

        if (!Enum.TryParse<ConsentType>(consentType, ignoreCase: true, out var type) || !Enum.IsDefined(type))
            return Results.BadRequest(ErrorResponse.BadRequest("The consent type is not valid.", code: "BAD_REQUEST", traceId: httpContext.TraceIdentifier));

        var consent = await records.WithdrawAsync(userId, patientId, type, ct);
        return Results.Ok(await ToResponseAsync(db, consent, ct));
    }

    private static async Task<IResult> RecordSignedConsent(
        Guid patientId,
        StaffConsentRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        LegalRecordService records,
        IHospitalCareRelationshipReader relationships,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, tenantId, patientUserId) = await AuthorizeDeskAsync(patientId, currentUser, db, relationships, httpContext, ct);
        if (error is not null)
            return error;

        if (request.SignedFormFileId is { } fileId &&
            !await db.StoredFiles.AsNoTracking().AnyAsync(f => f.Id == fileId &&
                                                               f.PartitionKind == StoragePartitionKind.Tenant &&
                                                               f.PartitionId == tenantId &&
                                                               f.Status == MediaFileStatus.Ready, ct))
        {
            return Results.NotFound(ErrorResponse.NotFound("The signed form scan could not be found in this tenant's files.", code: "FILE_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        }

        var consent = await records.RecordSignedByStaffAsync(
            request.Id, patientId, patientUserId, request.ConsentType, request.DocumentVersionId,
            currentUser.UserId!.Value, tenantId, request.SignedFormFileId, request.PaperReference, ct);
        return Results.Created($"/api/tenant/patients/{patientId}/consent-status", await ToResponseAsync(db, consent, ct));
    }

    private static async Task<IResult> GetPatientConsentStatus(
        Guid patientId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IHospitalCareRelationshipReader relationships,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, _, _) = await AuthorizeDeskAsync(patientId, currentUser, db, relationships, httpContext, ct);
        return error ?? Results.Ok(await StatusAsync(db, patientId, ct));
    }

    // Desk staff reach a patient only through a current booking at their own tenant (from confirmation until 30 days after
    // the visit); any other patient is answered as not found, so patient ids cannot be probed.
    private static async Task<(IResult? Error, Guid TenantId, Guid PatientUserId)> AuthorizeDeskAsync(
        Guid patientId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IHospitalCareRelationshipReader relationships,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty || currentUser.UserId is null)
            return (Results.BadRequest(ErrorResponse.BadRequest("Tenant context is missing for this account.", code: "TENANT_REQUIRED", traceId: httpContext.TraceIdentifier)), Guid.Empty, Guid.Empty);

        var patientUserId = await db.Patients.AsNoTracking().Where(p => p.Id == patientId).Select(p => (Guid?)p.UserId).FirstOrDefaultAsync(ct);
        var hasTenantFile = patientUserId is not null &&
                            await db.PatientFileNumbers.AsNoTracking().AnyAsync(f => f.TenantId == tenantId && f.PatientId == patientId, ct);
        if (patientUserId is null || (!hasTenantFile && !await relationships.HasTenantBookingAsync(patientId, tenantId, ct)))
            return (Results.NotFound(ErrorResponse.NotFound("Patient profile could not be found.", code: "PATIENT_NOT_FOUND", traceId: httpContext.TraceIdentifier)), Guid.Empty, Guid.Empty);

        return (null, tenantId, patientUserId.Value);
    }

    private static async Task<ConsentStatusResponse> StatusAsync(CoreDbContext db, Guid patientId, CancellationToken ct)
    {
        var active = await db.PatientConsents.AsNoTracking()
            .Where(c => c.PatientId == patientId && c.WithdrawnAtUtc == null)
            .Select(c => new { c.ConsentType, c.GrantedAtUtc, c.Method })
            .ToListAsync(ct);

        ConsentState State(ConsentType type)
        {
            var row = active.FirstOrDefault(c => c.ConsentType == type);
            return new ConsentState(row is not null, row?.GrantedAtUtc, row?.Method.ToString());
        }

        return new ConsentStatusResponse(patientId, State(ConsentType.HealthDataProcessing), State(ConsentType.HistorySharing), State(ConsentType.Telemedicine));
    }

    private static async Task<PatientConsentResponse> ToResponseAsync(CoreDbContext db, PatientConsent consent, CancellationToken ct)
    {
        var versionNumber = await db.LegalDocumentVersions.AsNoTracking()
            .Where(v => v.Id == consent.DocumentVersionId)
            .Select(v => v.VersionNumber)
            .FirstAsync(ct);
        return new PatientConsentResponse(
            consent.Id,
            consent.ConsentType.ToString(),
            consent.DocumentVersionId,
            versionNumber,
            consent.Method.ToString(),
            consent.GrantedAtUtc,
            consent.WithdrawnAtUtc,
            consent.IsActive,
            consent.PaperReference);
    }

    private static IResult InvalidPatient(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));

    public sealed record GrantConsentRequest(ConsentType ConsentType, Guid DocumentVersionId, string? Locale = null, string? ClientInfo = null);

    // Id is an optional client-generated id (offline desk); an existing id is 409 DUPLICATE_RESOURCE. One of
    // SignedFormFileId (a Ready file in the tenant's storage partition) or PaperReference is required.
    public sealed record StaffConsentRequest(
        ConsentType ConsentType,
        Guid DocumentVersionId,
        Guid? Id = null,
        Guid? SignedFormFileId = null,
        string? PaperReference = null);

    public sealed record PatientConsentResponse(
        Guid Id,
        string ConsentType,
        Guid DocumentVersionId,
        int VersionNumber,
        string Method,
        DateTimeOffset GrantedAtUtc,
        DateTimeOffset? WithdrawnAtUtc,
        bool IsActive,
        string? PaperReference);

    public sealed record ConsentState(bool Active, DateTimeOffset? GrantedAtUtc, string? Method);

    public sealed record ConsentStatusResponse(Guid PatientId, ConsentState HealthDataProcessing, ConsentState HistorySharing, ConsentState Telemedicine);
}
