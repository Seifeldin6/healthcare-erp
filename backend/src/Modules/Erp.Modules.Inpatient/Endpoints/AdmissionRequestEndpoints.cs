using System.Text.Json;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Inpatient.Endpoints;

// Admission requests, from an outpatient booking of the same tenant (checked in, or its visit completed within
// Inpatient:AdmissionFromVisitHours) or direct. The clinical reason comes only from a doctor and is returned only to a
// doctor or nurse reading one request (audited); lists never carry it.
public static class AdmissionRequestEndpoints
{
    public static IEndpointRouteBuilder MapAdmissionRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inpatient/admission-requests");

        group.MapPost("/", Create).RequireAuthorization(Policies.InpatientAdmissionRequestWrite)
            .WithName("CreateAdmissionRequest")
            .WithSummary("Requests an admission (Doctor, Reception, TenantAdmin). From a booking (sourceBookingId) or direct; admissionType Elective or Emergency; the clinical reason only from a doctor. Accepts a client-generated id.")
            .WithErrorCodes("PATIENT_NOT_FOUND", "BRANCH_NOT_FOUND", "DOCTOR_NOT_FOUND", "PAYER_NOT_FOUND", "BOOKING_NOT_FOUND", "ADMISSION_SOURCE_INVALID", "ROOM_TYPE_NOT_FOUND", "DUPLICATE_RESOURCE")
            .Produces<AdmissionRequestResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/", List).RequireAuthorization(Policies.TenantStaff)
            .WithName("ListAdmissionRequests").WithSummary("Paged admission requests of the tenant (filters branchId, status); never the clinical reason.")
            .Produces<PagedResult<AdmissionRequestResponse>>(StatusCodes.Status200OK);

        group.MapGet("/{requestId:guid}", Get).RequireAuthorization(Policies.TenantStaff)
            .WithName("GetAdmissionRequest").WithSummary("One request; Doctor and Nurse callers also get the clinical reason (audited ReadInpatientChart).")
            .WithErrorCodes("ADMISSION_REQUEST_NOT_FOUND")
            .Produces<AdmissionRequestResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{requestId:guid}/cancel", Cancel).RequireAuthorization(Policies.InpatientAdmissionWrite).AllowWhenModuleReadOnly()
            .WithName("CancelAdmissionRequest").WithSummary("Cancels an open request (reason required).")
            .WithErrorCodes("ADMISSION_REQUEST_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionRequestResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> Create(
        CreateAdmissionRequestRequest request,
        InpatientAccessGuard guard,
        InpatientDbContext db,
        IBranchDirectory branches,
        IUserLookupService users,
        IHospitalCareRelationshipReader care,
        IOutpatientEncounterReader encounters,
        IPriceListReader prices,
        IOptions<InpatientOptions> options,
        IAuditLogService audit,
        IIntegrationEventDispatcher dispatcher,
        HttpContext http,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        if (!guard.IsDoctor && (!string.IsNullOrWhiteSpace(request.ClinicalReason) || !string.IsNullOrWhiteSpace(request.ProvisionalDiagnosisCode)))
            return InpatientAccessGuard.Forbidden(http, "Only a doctor may write the clinical reason of an admission request.");
        if (request.Id is { } clientId && await db.AdmissionRequests.AnyAsync(r => r.Id == clientId, ct))
            return InpatientAccessGuard.Conflict(http, "An admission request with this id already exists.", "DUPLICATE_RESOURCE");

        var branch = await branches.GetBranchAsync(request.BranchId, ct);
        if (branch is null || branch.TenantId != tenantId || !branch.IsActive)
            return InpatientAccessGuard.NotFound(http, "The branch could not be found.", "BRANCH_NOT_FOUND");
        if (await InpatientStaff.PatientOfTenantAsync(users, care, request.PatientId, tenantId, ct) is null)
            return InpatientAccessGuard.NotFound(http, "The patient could not be found.", "PATIENT_NOT_FOUND");
        if (!await InpatientStaff.IsActiveDoctorAsync(users, request.AttendingDoctorUserId, tenantId, ct))
            return InpatientAccessGuard.NotFound(http, "The attending doctor could not be found in this tenant.", "DOCTOR_NOT_FOUND");
        if (request.PayerId is { } payerId && !await prices.PayerExistsAsync(tenantId, payerId, ct))
            return InpatientAccessGuard.NotFound(http, "The payer could not be found.", "PAYER_NOT_FOUND");
        if (request.RequestedRoomTypeId is { } roomTypeId && !await db.RoomTypes.AnyAsync(r => r.Id == roomTypeId && r.TenantId == tenantId, ct))
            return InpatientAccessGuard.NotFound(http, "The room type could not be found.", "ROOM_TYPE_NOT_FOUND");

        var now = DateTimeOffset.UtcNow;
        if (request.SourceBookingId is { } bookingId)
        {
            var encounter = await encounters.GetEncounterAsync(bookingId, ct);
            if (encounter is null || encounter.TenantId != tenantId)
                return InpatientAccessGuard.NotFound(http, "The booking could not be found.", "BOOKING_NOT_FOUND");
            if (guard.IsDoctor && encounter.DoctorUserId != userId)
                return InpatientAccessGuard.Forbidden(http, "Only the booking's own doctor may request an admission from it.");
            var window = TimeSpan.FromHours(options.Value.AdmissionFromVisitHours);
            var valid = encounter.PatientId == request.PatientId &&
                        (encounter.Status == OutpatientEncounterInfo.CheckedIn ||
                         (encounter.Status == OutpatientEncounterInfo.Completed && encounter.VisitCompletedAtUtc is { } completed && now - completed <= window));
            if (!valid)
                return InpatientAccessGuard.Conflict(http, "This booking cannot be the source of an admission (another patient, not checked in, or the visit ended too long ago).", "ADMISSION_SOURCE_INVALID");
        }

        var admissionRequest = AdmissionRequest.Create(
            request.Id, tenantId, branch.Id, request.PatientId,
            request.SourceBookingId is null ? AdmissionSourceType.Direct : AdmissionSourceType.OutpatientBooking,
            request.SourceBookingId, userId, guard.Role, request.AttendingDoctorUserId, request.AdmissionType,
            request.RequestedWardType, request.RequestedRoomTypeId, request.ExpectedAdmissionDate, request.ExpectedLengthOfStayDays,
            request.PayerId, request.ClinicalReason, request.ProvisionalDiagnosisCode,
            now.AddHours(options.Value.AdmissionRequestExpiryHours), now);
        db.AdmissionRequests.Add(admissionRequest);
        db.AddIntegrationEvent(new AdmissionRequestedIntegrationEvent(
            admissionRequest.Id, tenantId, branch.Id, request.PatientId, request.AdmissionType.ToString(), [request.AttendingDoctorUserId], now));
        await db.SaveChangesAsync(ct);
        await dispatcher.FlushPendingAsync(ct);

        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(AdmissionRequest), admissionRequest.Id.ToString(), "CreateAdmissionRequest", null,
            JsonSerializer.Serialize(new { admissionRequest.PatientId, admissionRequest.BranchId, admissionRequest.SourceBookingId, AdmissionType = admissionRequest.AdmissionType.ToString(), admissionRequest.AttendingDoctorUserId }), null, ct);

        return Results.Created($"/api/v1/inpatient/admission-requests/{admissionRequest.Id}", (await ToResponsesAsync([admissionRequest], users, guard.IsClinician, ct))[0]);
    }

    private static async Task<IResult> List(
        [AsParameters] OptionalPaging paged, Guid? branchId, AdmissionRequestStatus? status,
        InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var query = db.AdmissionRequests.AsNoTracking().Where(r => r.TenantId == tenantId);
        if (branchId is { } branch)
            query = query.Where(r => r.BranchId == branch);
        if (status is { } s)
            query = query.Where(r => r.Status == s);
        var page = await query.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).ToPagedResultAsync(paged, ct);
        return Results.Ok(PagedResult<AdmissionRequestResponse>.Create(await ToResponsesAsync(page.Items, users, false, ct), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> Get(Guid requestId, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var admissionRequest = await db.AdmissionRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId && r.TenantId == tenantId, ct);
        if (admissionRequest is null)
            return InpatientAccessGuard.NotFound(http, "The admission request could not be found.", "ADMISSION_REQUEST_NOT_FOUND");

        var includeClinical = await CanReadClinicalReasonAsync(db, guard, admissionRequest, ct);
        if (includeClinical && admissionRequest.ClinicalReason is not null)
        {
            await audit.LogAsync(guard.UserId, tenantId, ModuleNames.Inpatient, nameof(AdmissionRequest), admissionRequest.Id.ToString(), "ReadInpatientChart", null,
                JsonSerializer.Serialize(new { admissionRequest.PatientId, Read = "AdmissionRequestClinicalReason" }), null, ct);
        }

        return Results.Ok((await ToResponsesAsync([admissionRequest], users, includeClinical, ct))[0]);
    }

    // A doctor reads the clinical reason only when treating the patient: the attending or requesting doctor, or a doctor
    // on the care team of the admission the request became. Nurses keep the tenant-wide interim rule (INPATIENT CLINICAL
    // DEFAULTS) until ward shift assignments exist.
    private static async Task<bool> CanReadClinicalReasonAsync(InpatientDbContext db, InpatientAccessGuard guard, AdmissionRequest request, CancellationToken ct)
    {
        if (guard.IsNurse)
            return true;
        if (!guard.IsDoctor || guard.UserId is not { } userId)
            return false;
        if (request.AttendingDoctorUserId == userId || request.RequestedByUserId == userId)
            return true;
        if (request.AdmissionId is not { } admissionId)
            return false;
        var admission = await db.Admissions.AsNoTracking().Include(a => a.CareTeam).FirstOrDefaultAsync(a => a.Id == admissionId && a.TenantId == request.TenantId, ct);
        return admission is not null && admission.IsClinicianOnTeam(userId);
    }

    private static async Task<IResult> Cancel(Guid requestId, ReasonRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admissionRequest = await db.AdmissionRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.TenantId == tenantId, ct);
        if (admissionRequest is null)
            return InpatientAccessGuard.NotFound(http, "The admission request could not be found.", "ADMISSION_REQUEST_NOT_FOUND");

        admissionRequest.Cancel(userId, request.Reason, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(AdmissionRequest), admissionRequest.Id.ToString(), "CancelAdmissionRequest", null, null, request.Reason, ct);
        return Results.Ok((await ToResponsesAsync([admissionRequest], users, await CanReadClinicalReasonAsync(db, guard, admissionRequest, ct), ct))[0]);
    }

    private static async Task<List<AdmissionRequestResponse>> ToResponsesAsync(IReadOnlyList<AdmissionRequest> requests, IUserLookupService users, bool includeClinical, CancellationToken ct)
    {
        var patients = await users.GetPatientNamesByIdsAsync(requests.Select(r => r.PatientId), ct);
        var doctors = await users.GetUserNamesByIdsAsync(requests.Select(r => r.AttendingDoctorUserId), ct);
        return requests.Select(r => new AdmissionRequestResponse(
            r.Id, r.BranchId, r.PatientId, patients.GetValueOrDefault(r.PatientId), r.SourceType.ToString(), r.SourceBookingId,
            r.RequestedByUserId, r.RequestedByRole, r.AttendingDoctorUserId, doctors.GetValueOrDefault(r.AttendingDoctorUserId),
            r.AdmissionType.ToString(), r.RequestedWardType?.ToString(), r.RequestedRoomTypeId, r.ExpectedAdmissionDate, r.ExpectedLengthOfStayDays,
            r.PayerId, r.Status.ToString(), r.ExpiresAtUtc, r.AdmissionId, r.CancelReason, r.CreatedAt,
            includeClinical ? r.ClinicalReason : null,
            includeClinical ? r.ProvisionalDiagnosisCode : null)).ToList();
    }
}

public static class InpatientStaff
{
    public static async Task<bool> IsActiveDoctorAsync(IUserLookupService users, Guid userId, Guid tenantId, CancellationToken ct)
    {
        var account = await users.GetUserAccountAsync(userId, ct);
        return account is not null && account.IsActive && account.TenantId == tenantId &&
               string.Equals(account.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase);
    }

    // A tenant admits, or requests an admission for, only a patient it already has a relationship with: a file at the
    // tenant or a booking at one of its centers. Any other patient id reads as not found, so ids cannot be probed for names.
    public static async Task<PatientBasicInfo?> PatientOfTenantAsync(
        IUserLookupService users, IHospitalCareRelationshipReader care, Guid patientId, Guid tenantId, CancellationToken ct)
    {
        var patient = (await users.GetPatientBasicsAsync([patientId], tenantId, ct)).GetValueOrDefault(patientId);
        if (patient is null)
            return null;
        return patient.FileNumber is not null || await care.HasTenantBookingAsync(patientId, tenantId, ct) ? patient : null;
    }
}
