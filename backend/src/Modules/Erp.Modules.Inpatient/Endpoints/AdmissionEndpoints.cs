using System.Text.Json;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Data.Configurations;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Erp.Modules.Inpatient.Endpoints;

// Admission, transfer, discharge order, discharge and cancellation in error. Each change runs in one transaction: the
// admission aggregate and the bed change state together (xmin on both, the open-stay and open-admission indexes as the
// last guard), with their history rows and outbox events. Writes on an open admission finish work already started, so
// they stay allowed while the module is read-only; a new admission does not.
public static class AdmissionEndpoints
{
    public static IEndpointRouteBuilder MapAdmissionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inpatient/admissions");

        group.MapPost("/", Admit).RequireAuthorization(Policies.InpatientAdmissionWrite)
            .WithName("AdmitPatient")
            .WithSummary("Admits a patient into a bed, from an admission request or direct (patient, attending doctor, admission type). An elective admission into a room type with a required deposit needs initialDeposit (desk only) when the tenant turned the rule on. Accepts a client-generated id.")
            .WithErrorCodes("ADMISSION_REQUEST_NOT_FOUND", "BED_NOT_FOUND", "BED_NOT_AVAILABLE", "PATIENT_NOT_FOUND", "DOCTOR_NOT_FOUND", "PAYER_NOT_FOUND",
                "PATIENT_ALREADY_ADMITTED", "WARD_GENDER_MISMATCH", "ELECTIVE_DEPOSIT_REQUIRED", "INVALID_STATUS_TRANSITION", "INVALID_AMOUNT", "DUPLICATE_RESOURCE")
            .Produces<AdmissionResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/", List).RequireAuthorization(Policies.TenantStaff)
            .WithName("ListAdmissions").WithSummary("Paged admissions of the tenant (filters branchId, wardId, status, attendingDoctorUserId); operational fields only.")
            .Produces<PagedResult<AdmissionResponse>>(StatusCodes.Status200OK);

        group.MapGet("/{admissionId:guid}", Get).RequireAuthorization(Policies.TenantStaff)
            .WithName("GetAdmission").WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/{admissionId:guid}/history", History).RequireAuthorization(Policies.TenantStaff)
            .WithName("GetAdmissionHistory").WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<List<AdmissionHistoryResponse>>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{admissionId:guid}/transfer", Transfer).RequireAuthorization(Policies.InpatientAdmissionWrite).AllowWhenModuleReadOnly()
            .WithName("TransferPatient").WithSummary("Moves the patient to a free bed of the same branch; the old bed goes to cleaning (reason required, audited).")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "BED_NOT_FOUND", "BED_NOT_AVAILABLE", "TRANSFER_NOT_ALLOWED", "WARD_GENDER_MISMATCH", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/{admissionId:guid}/attending-doctor", ChangeAttending).RequireAuthorization(Policies.HospitalCareTeamWrite).AllowWhenModuleReadOnly()
            .WithName("ChangeAttendingDoctor").WithSummary("TenantAdmin, Reception or the current attending doctor names another doctor of the tenant (audited).")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "DOCTOR_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status403Forbidden).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{admissionId:guid}/care-team", AddCareTeamMember).RequireAuthorization(Policies.HospitalCareTeamWrite).AllowWhenModuleReadOnly()
            .WithName("AddAdmissionCareTeamMember")
            .WithSummary("The attending doctor adds consulting doctors and primary nurses; TenantAdmin and Reception add primary nurses only. Adding an open member again returns it. Accepts a client-generated id.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "DOCTOR_NOT_FOUND", "NURSE_NOT_ELIGIBLE", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status400BadRequest).Produces<ErrorResponse>(StatusCodes.Status403Forbidden).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapDelete("/{admissionId:guid}/care-team/{memberId:guid}", RemoveCareTeamMember).RequireAuthorization(Policies.HospitalCareTeamWrite).AllowWhenModuleReadOnly()
            .WithName("RemoveAdmissionCareTeamMember").WithSummary("Same roles as adding; the attending doctor is changed, never removed.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "CARE_TEAM_MEMBER_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status403Forbidden).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{admissionId:guid}/discharge-order", OrderDischarge).RequireAuthorization(Policies.HospitalClinicalWrite).AllowWhenModuleReadOnly()
            .WithName("OrderDischarge").WithSummary("The attending or a consulting doctor orders the discharge with the discharge summary (a new version if one exists).")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status403Forbidden).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapDelete("/{admissionId:guid}/discharge-order", WithdrawDischargeOrder).RequireAuthorization(Policies.HospitalClinicalWrite).AllowWhenModuleReadOnly()
            .WithName("WithdrawDischargeOrder").WithErrorCodes("ADMISSION_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status403Forbidden).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/{admissionId:guid}/discharge-summary", GetSummary).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("GetDischargeSummary").WithSummary("Latest discharge summary: a doctor on the care team, or a nurse of the tenant while the admission is open or discharged within 30 days (audited ReadInpatientChart).")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "DISCHARGE_SUMMARY_NOT_FOUND")
            .Produces<DischargeSummaryResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status403Forbidden).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{admissionId:guid}/discharge", Discharge).RequireAuthorization(Policies.InpatientAdmissionWrite).AllowWhenModuleReadOnly()
            .WithName("DischargePatient")
            .WithSummary("Records the departure: after an order by any admitting role; without an order only AgainstMedicalAdvice (doctor or nurse) or Death (doctor). Never blocked by money. Records the remaining census days (at least the tenant's minimum).")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status403Forbidden).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{admissionId:guid}/cancel", CancelAdmission).RequireAuthorization(Policies.HospitalFrontDeskWrite).AllowWhenModuleReadOnly()
            .WithName("CancelAdmission").WithSummary("Cancels an admission made in error (reason; within Inpatient:AdmissionCancelWindowHours; no discharge summary yet). The bed is free at once and the admission's charge items are voided.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "ADMISSION_CANCEL_NOT_ALLOWED", "CONCURRENCY_CONFLICT")
            .Produces<AdmissionResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> Admit(
        AdmitPatientRequest request,
        InpatientAccessGuard guard,
        InpatientDbContext db,
        IBranchDirectory branches,
        IUserLookupService users,
        IHospitalCareRelationshipReader care,
        IPriceListReader prices,
        InpatientCharges charges,
        PaymentOptions payments,
        ICashDrawerDirectory cashDrawers,
        IAuditLogService audit,
        IIntegrationEventDispatcher dispatcher,
        HttpContext http,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        if (request.InitialDeposit is not null && !guard.IsDesk)
            return InpatientAccessGuard.Forbidden(http, "Deposits are taken at the desk (Reception or TenantAdmin).");
        if (request.Id is { } clientId && await db.Admissions.AnyAsync(a => a.Id == clientId, ct))
            return InpatientAccessGuard.Conflict(http, "An admission with this id already exists.", "DUPLICATE_RESOURCE");

        AdmissionRequest? admissionRequest = null;
        Guid patientId, attendingId;
        AdmissionType admissionType;
        Guid? payerId = request.PayerId;
        if (request.AdmissionRequestId is { } requestId)
        {
            admissionRequest = await db.AdmissionRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.TenantId == tenantId, ct);
            if (admissionRequest is null)
                return InpatientAccessGuard.NotFound(http, "The admission request could not be found.", "ADMISSION_REQUEST_NOT_FOUND");
            if (!admissionRequest.IsOpen)
                return InpatientAccessGuard.Conflict(http, "The admission request is no longer open.", "INVALID_STATUS_TRANSITION");
            patientId = admissionRequest.PatientId;
            attendingId = admissionRequest.AttendingDoctorUserId;
            admissionType = admissionRequest.AdmissionType;
            payerId ??= admissionRequest.PayerId;
        }
        else
        {
            patientId = request.PatientId!.Value;
            attendingId = request.AttendingDoctorUserId!.Value;
            admissionType = request.AdmissionType!.Value;
            if (!await InpatientStaff.IsActiveDoctorAsync(users, attendingId, tenantId, ct))
                return InpatientAccessGuard.NotFound(http, "The attending doctor could not be found in this tenant.", "DOCTOR_NOT_FOUND");
        }

        var patient = await InpatientStaff.PatientOfTenantAsync(users, care, patientId, tenantId, ct);
        if (patient is null)
            return InpatientAccessGuard.NotFound(http, "The patient could not be found.", "PATIENT_NOT_FOUND");
        if (payerId is { } payer && !await prices.PayerExistsAsync(tenantId, payer, ct))
            return InpatientAccessGuard.NotFound(http, "The payer could not be found.", "PAYER_NOT_FOUND");

        var place = await BedPlaceAsync(db, request.BedId, tenantId, ct);
        if (place is null)
            return InpatientAccessGuard.NotFound(http, "The bed could not be found.", "BED_NOT_FOUND");
        var branch = await branches.GetBranchAsync(place.Ward.BranchId, ct);
        if (!place.Ward.IsActive || !place.Room.IsActive || branch is null || !branch.IsActive ||
            (admissionRequest is not null && place.Ward.BranchId != admissionRequest.BranchId))
            return InpatientAccessGuard.Conflict(http, "The bed is not available for this admission.", "BED_NOT_AVAILABLE");
        if (!place.Ward.Admits(patient.Gender) && !request.OverrideGenderPolicy)
            return InpatientAccessGuard.Conflict(http, $"The ward admits {place.Ward.GenderPolicy} patients only; send overrideGenderPolicy with a reason to admit anyway.", "WARD_GENDER_MISMATCH");

        var settings = await SetupEndpoints.LoadSettingsAsync(db, tenantId, ct);
        if (settings.RequireElectiveDeposit && admissionType == AdmissionType.Elective &&
            place.RoomType.ElectiveDepositAmount is { } required && required > 0 &&
            (request.InitialDeposit?.Amount ?? 0m) < required)
        {
            return InpatientAccessGuard.Conflict(http,
                $"An elective admission into room type {place.RoomType.Code} needs a deposit of at least {required:0.00} {payments.Currency}; record it with the admission (initialDeposit) at the desk.",
                "ELECTIVE_DEPOSIT_REQUIRED");
        }

        var now = DateTimeOffset.UtcNow;
        Admission admission;
        AdmissionDeposit? deposit = null;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var sequence = await InpatientSequences.NextAdmissionNumberAsync(db, place.Ward.BranchId, ct);
            admission = Admission.Admit(
                request.Id, tenantId, place.Ward.BranchId, patientId, admissionRequest?.Id, admissionRequest?.SourceBookingId, sequence,
                attendingId, place.Bed.Id, place.Ward.Id, place.RoomType.Code, payerId, admissionType, request.ExpectedDischargeDate,
                userId, guard.Role, now);
            db.BedStatusHistory.Add(place.Bed.Occupy(admission.Id, admissionRequest?.Id, userId, now));
            admissionRequest?.MarkAdmitted(admission.Id, userId, now);
            db.Admissions.Add(admission);
            db.AddRange(admission.NewRecords);

            if (request.InitialDeposit is { } initial)
            {
                var receipt = await InpatientSequences.NextDepositReceiptAsync(db, admission.BranchId, ct);
                var shiftId = await cashDrawers.GetOpenShiftIdAsync(userId, admission.BranchId, ct);
                deposit = AdmissionDeposit.Record(null, admission, initial.Amount, payments.Currency, initial.Method, receipt, initial.ProvisionalReceiptReference, shiftId, userId, now);
                db.Deposits.Add(deposit);
                db.AddIntegrationEvent(DepositEndpoints.RecordedEvent(deposit));
            }

            await charges.StageAdmissionFeeAsync(db, admission, ct);
            db.AddIntegrationEvent(new PatientAdmittedIntegrationEvent(
                admission.Id, admission.AdmissionNumber, tenantId, admission.BranchId, patientId, admission.CurrentWardId, attendingId, userId,
                [attendingId], now));

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return InpatientAccessGuard.Conflict(http, "The bed was taken by another admission.", "BED_NOT_AVAILABLE");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            return pg.ConstraintName switch
            {
                InpatientConstraints.OpenAdmissionPerPatient => InpatientAccessGuard.Conflict(http, "The patient already has an open admission at this tenant.", "PATIENT_ALREADY_ADMITTED"),
                InpatientConstraints.OpenStayPerBed => InpatientAccessGuard.Conflict(http, "The bed was taken by another admission.", "BED_NOT_AVAILABLE"),
                _ => InpatientAccessGuard.Conflict(http, "A resource with the same unique value already exists.", "DUPLICATE_RESOURCE")
            };
        }

        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "AdmitPatient", null,
            JsonSerializer.Serialize(new { admission.AdmissionNumber, admission.PatientId, admission.CurrentBedId, admission.AttendingDoctorUserId, AdmissionType = admission.AdmissionType.ToString(), admission.AdmissionRequestId, admission.PayerId }), null, ct);
        if (!place.Ward.Admits(patient.Gender))
        {
            await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "OverrideWardGenderPolicy", null,
                JsonSerializer.Serialize(new { place.Ward.Id, GenderPolicy = place.Ward.GenderPolicy.ToString() }), request.OverrideReason, ct);
        }
        if (deposit is not null)
            await DepositEndpoints.AuditDepositAsync(audit, deposit, ct);

        var response = await AdmissionViews.ToResponseAsync(db, users, admission, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admission.Id}", response with { InitialDeposit = deposit is null ? null : DepositEndpoints.ToResponse(deposit) });
    }

    private static async Task<IResult> List(
        [AsParameters] OptionalPaging paged, Guid? branchId, Guid? wardId, AdmissionStatus? status, Guid? attendingDoctorUserId,
        InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var query = db.Admissions.AsNoTracking().Include(a => a.CareTeam).Include(a => a.Stays).Where(a => a.TenantId == tenantId);
        if (branchId is { } branch)
            query = query.Where(a => a.BranchId == branch);
        if (wardId is { } ward)
            query = query.Where(a => a.CurrentWardId == ward);
        if (status is { } s)
            query = query.Where(a => a.Status == s);
        if (attendingDoctorUserId is { } doctor)
            query = query.Where(a => a.AttendingDoctorUserId == doctor);
        var page = await query.OrderByDescending(a => a.AdmittedAtUtc).ThenBy(a => a.Id).ToPagedResultAsync(paged, ct);
        var items = new List<AdmissionResponse>();
        foreach (var admission in page.Items)
            items.Add(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
        return Results.Ok(PagedResult<AdmissionResponse>.Create(items, page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> Get(Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await db.Admissions.AsNoTracking().Include(a => a.CareTeam).Include(a => a.Stays)
            .FirstOrDefaultAsync(a => a.Id == admissionId && a.TenantId == tenantId, ct);
        return admission is null ? AdmissionNotFound(http) : Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static async Task<IResult> History(Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        if (!await db.Admissions.AnyAsync(a => a.Id == admissionId && a.TenantId == tenantId, ct))
            return AdmissionNotFound(http);
        return Results.Ok(await db.AdmissionHistory.AsNoTracking().Where(h => h.AdmissionId == admissionId).OrderBy(h => h.OccurredAtUtc)
            .Select(h => new AdmissionHistoryResponse(h.Id, h.Action.ToString(), h.ActorUserId, h.ActorRole, h.FromBedId, h.ToBedId, h.Reason, h.OccurredAtUtc))
            .ToListAsync(ct));
    }

    private static async Task<IResult> Transfer(
        Guid admissionId, TransferPatientRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionNotFound(http);
        var place = await BedPlaceAsync(db, request.ToBedId, tenantId, ct);
        if (place is null)
            return InpatientAccessGuard.NotFound(http, "The bed could not be found.", "BED_NOT_FOUND");
        if (place.Ward.BranchId != admission.BranchId)
            return InpatientAccessGuard.Conflict(http, "A transfer stays within the branch; discharge and admit again to move to another branch.", "TRANSFER_NOT_ALLOWED");
        if (!place.Ward.IsActive || !place.Room.IsActive)
            return InpatientAccessGuard.Conflict(http, "The bed is not available.", "BED_NOT_AVAILABLE");
        var patient = (await users.GetPatientBasicsAsync([admission.PatientId], null, ct)).GetValueOrDefault(admission.PatientId);
        if (patient is not null && !place.Ward.Admits(patient.Gender) && !request.OverrideGenderPolicy)
            return InpatientAccessGuard.Conflict(http, $"The ward admits {place.Ward.GenderPolicy} patients only; send overrideGenderPolicy to transfer anyway.", "WARD_GENDER_MISMATCH");

        var now = DateTimeOffset.UtcNow;
        var fromBedId = admission.Transfer(request.Id, place.Bed.Id, place.Ward.Id, place.RoomType.Code, request.Reason, userId, guard.Role, now);
        var fromBed = await db.Beds.FirstAsync(b => b.Id == fromBedId, ct);
        db.BedStatusHistory.Add(fromBed.Vacate(true, userId, "Transfer", now));
        db.BedStatusHistory.Add(place.Bed.Occupy(admission.Id, null, userId, now));
        db.AddRange(admission.NewRecords);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;

        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "TransferPatient",
            JsonSerializer.Serialize(new { BedId = fromBedId }), JsonSerializer.Serialize(new { BedId = place.Bed.Id, WardId = place.Ward.Id }), request.Reason, ct);
        return Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static async Task<IResult> ChangeAttending(
        Guid admissionId, ChangeAttendingDoctorRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionNotFound(http);
        if (guard.IsDoctor && admission.AttendingDoctorUserId != userId)
            return InpatientAccessGuard.Forbidden(http, "Only the current attending doctor, Reception or the TenantAdmin names another attending doctor.");
        if (!await InpatientStaff.IsActiveDoctorAsync(users, request.DoctorUserId, tenantId, ct))
            return InpatientAccessGuard.NotFound(http, "The doctor could not be found in this tenant.", "DOCTOR_NOT_FOUND");

        var previous = admission.AttendingDoctorUserId;
        admission.ChangeAttending(request.DoctorUserId, userId, guard.Role, DateTimeOffset.UtcNow);
        db.AddRange(admission.NewRecords);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "ChangeAttendingDoctor",
            JsonSerializer.Serialize(new { AttendingDoctorUserId = previous }), JsonSerializer.Serialize(new { AttendingDoctorUserId = request.DoctorUserId }), request.Reason, ct);
        return Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static async Task<IResult> AddCareTeamMember(
        Guid admissionId, AddCareTeamMemberRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionNotFound(http);
        if (guard.IsDoctor ? admission.AttendingDoctorUserId != userId : request.Role != CareTeamRole.PrimaryNurse)
            return InpatientAccessGuard.Forbidden(http, "The attending doctor adds doctors and nurses; Reception and the TenantAdmin add nurses only.");

        var account = await users.GetUserAccountAsync(request.UserId, ct);
        var expectedRole = request.Role == CareTeamRole.Consulting ? Roles.Doctor : Roles.Nurse;
        if (account is null || !account.IsActive || account.TenantId != tenantId || !string.Equals(account.Role, expectedRole, StringComparison.OrdinalIgnoreCase))
        {
            return request.Role == CareTeamRole.Consulting
                ? InpatientAccessGuard.NotFound(http, "The doctor could not be found in this tenant.", "DOCTOR_NOT_FOUND")
                : InpatientAccessGuard.BadRequest(http, "The user is not an active nurse of this tenant.", "NURSE_NOT_ELIGIBLE");
        }

        var member = admission.AddCareTeamMember(request.Id, request.UserId, request.Role, userId, guard.Role, DateTimeOffset.UtcNow);
        if (admission.NewRecords.Count > 0)
        {
            db.AddRange(admission.NewRecords);
            if (await SaveAsync(db, http, ct) is { } error)
                return error;
            await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(AdmissionCareTeamMember), member.Id.ToString(), "ChangeAdmissionCareTeam", null,
                JsonSerializer.Serialize(new { AdmissionId = admission.Id, admission.PatientId, member.UserId, Role = member.Role.ToString(), Change = "Added" }), null, ct);
        }

        return Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static async Task<IResult> RemoveCareTeamMember(
        Guid admissionId, Guid memberId, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionNotFound(http);
        var target = admission.CareTeam.FirstOrDefault(m => m.Id == memberId && m.IsActive);
        if (target is not null && (guard.IsDoctor ? admission.AttendingDoctorUserId != userId : target.Role != CareTeamRole.PrimaryNurse))
            return InpatientAccessGuard.Forbidden(http, "The attending doctor removes doctors and nurses; Reception and the TenantAdmin remove nurses only.");

        var member = admission.RemoveCareTeamMember(memberId, userId, guard.Role, DateTimeOffset.UtcNow);
        db.AddRange(admission.NewRecords);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(AdmissionCareTeamMember), member.Id.ToString(), "ChangeAdmissionCareTeam", null,
            JsonSerializer.Serialize(new { AdmissionId = admission.Id, admission.PatientId, member.UserId, Role = member.Role.ToString(), Change = "Removed" }), null, ct);
        return Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static async Task<IResult> OrderDischarge(
        Guid admissionId, OrderDischargeRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionNotFound(http);
        if (!admission.IsClinicianOnTeam(userId))
            return InpatientAccessGuard.Forbidden(http, "Only the attending or a consulting doctor of this admission orders its discharge.");

        var now = DateTimeOffset.UtcNow;
        admission.OrderDischarge(request.DischargeType, request.ExpectedDischargeDate, userId, guard.Role, now);
        var version = await db.DischargeSummaries.Where(s => s.AdmissionId == admission.Id).Select(s => (int?)s.Version).MaxAsync(ct) ?? 0;
        admission.WriteSummary(version + 1, Content(request.Summary), userId, now);
        db.AddRange(admission.NewRecords);
        db.AddIntegrationEvent(new DischargeOrderedIntegrationEvent(admission.Id, admission.AdmissionNumber, tenantId, admission.BranchId, now));
        if (await SaveAsync(db, http, ct) is { } error)
            return error;
        await dispatcher.FlushPendingAsync(ct);

        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "OrderDischarge", null,
            JsonSerializer.Serialize(new { DischargeType = request.DischargeType.ToString(), SummaryVersion = version + 1 }), null, ct);
        return Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static async Task<IResult> WithdrawDischargeOrder(
        Guid admissionId, string? reason, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionNotFound(http);
        if (!admission.IsClinicianOnTeam(userId))
            return InpatientAccessGuard.Forbidden(http, "Only the attending or a consulting doctor of this admission withdraws its discharge order.");

        admission.WithdrawDischargeOrder(userId, guard.Role, reason, DateTimeOffset.UtcNow);
        db.AddRange(admission.NewRecords);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "WithdrawDischargeOrder", null, null, reason, ct);
        return Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static async Task<IResult> GetSummary(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await db.Admissions.AsNoTracking().Include(a => a.CareTeam).FirstOrDefaultAsync(a => a.Id == admissionId && a.TenantId == tenantId, ct);
        if (admission is null)
            return AdmissionNotFound(http);

        // Same rule as the rest of the chart: the care team's doctors and (interim) the tenant's nurses, each only until
        // Inpatient:ChartAccessDaysAfterDischarge after the admission closed.
        if (!InpatientCareAccess.CanReadChart(admission, guard, userId, options.Value, DateTimeOffset.UtcNow))
            return InpatientAccessGuard.Forbidden(http, "Only the admission's doctors and the tenant's nurses read its discharge summary, until the access window after discharge ends.");

        var summary = await db.DischargeSummaries.AsNoTracking().Where(s => s.AdmissionId == admissionId).OrderByDescending(s => s.Version).FirstOrDefaultAsync(ct);
        if (summary is null)
            return InpatientAccessGuard.NotFound(http, "The admission has no discharge summary yet.", "DISCHARGE_SUMMARY_NOT_FOUND");

        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(DischargeSummary), summary.Id.ToString(), "ReadInpatientChart", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, Read = "DischargeSummary" }), null, ct);
        return Results.Ok(AdmissionViews.ToResponse(summary));
    }

    private static async Task<IResult> Discharge(
        Guid admissionId, DischargePatientRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        InpatientCharges charges, IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);

        Admission? admission;
        var now = DateTimeOffset.UtcNow;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await InpatientLocks.LockAdmissionAsync(db, admissionId, ct);
            admission = await LoadAsync(db, admissionId, tenantId, ct);
            if (admission is null)
                return AdmissionNotFound(http);
            // A death is a clinical record of the treating doctors only (CLINICAL WRITES).
            if (request.DischargeType == DischargeType.Death && !admission.IsClinicianOnTeam(userId))
                return InpatientAccessGuard.Forbidden(http, "A death is recorded by the attending or a consulting doctor of this admission.");

            var bedId = admission.Discharge(request.DischargeType, request.DischargedAtUtc?.ToUniversalTime() ?? now, userId, guard.Role, now);
            var bed = await db.Beds.FirstAsync(b => b.Id == bedId, ct);
            db.BedStatusHistory.Add(bed.Vacate(true, userId, "Discharge", now));
            db.AddRange(admission.NewRecords);

            var settings = await SetupEndpoints.LoadSettingsAsync(db, tenantId, ct);
            await charges.RecordStayDaysAsync(db, admission, settings, admission.DischargedAtUtc!.Value, settings.MinimumChargedDays, ct);

            foreach (var order in await db.MedicationOrders.Where(o => o.AdmissionId == admission.Id && o.Status == MedicationOrderStatus.Active).ToListAsync(ct))
                order.Discontinue(null, "Discharged", now);
            foreach (var task in await db.WardTasks.Where(t => t.AdmissionId == admission.Id && t.Status == WardTaskStatus.Open).ToListAsync(ct))
                task.Cancel(null, "Discharged", now);

            var death = admission.DischargeType == DischargeType.Death;
            db.AddIntegrationEvent(new InpatientDischargedIntegrationEvent(
                admission.Id, admission.AdmissionNumber, tenantId, admission.BranchId, admission.PatientId, admission.DischargeType!.Value.ToString(),
                NotifyPatient: !death, admission.SummaryPending, admission.AttendingDoctorUserId, [admission.AttendingDoctorUserId], admission.DischargedAtUtc.Value));

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict(http);
        }

        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "DischargePatient", null,
            JsonSerializer.Serialize(new { DischargeType = admission.DischargeType.ToString(), admission.DischargedAtUtc, admission.SummaryPending }), null, ct);
        return Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static async Task<IResult> CancelAdmission(
        Guid admissionId, ReasonRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        IOptions<InpatientOptions> options, IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);

        Admission? admission;
        var now = DateTimeOffset.UtcNow;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await InpatientLocks.LockAdmissionAsync(db, admissionId, ct);
            admission = await LoadAsync(db, admissionId, tenantId, ct);
            if (admission is null)
                return AdmissionNotFound(http);

            var hasSummary = await db.DischargeSummaries.AnyAsync(s => s.AdmissionId == admissionId, ct) ||
                             await db.VitalSigns.AnyAsync(v => v.AdmissionId == admissionId, ct) ||
                             await db.MedicationOrders.AnyAsync(o => o.AdmissionId == admissionId, ct) ||
                             await db.ClinicalNotes.AnyAsync(n => n.AdmissionId == admissionId, ct) ||
                             await db.Procedures.AnyAsync(p => p.AdmissionId == admissionId, ct) ||
                             await db.Consumables.AnyAsync(c => c.AdmissionId == admissionId, ct);
            var bedId = admission.CancelAsError(request.Reason, TimeSpan.FromHours(options.Value.AdmissionCancelWindowHours), hasSummary, userId, guard.Role, now);
            var bed = await db.Beds.FirstAsync(b => b.Id == bedId, ct);
            db.BedStatusHistory.Add(bed.Vacate(false, userId, "Admission cancelled in error", now));
            db.AddRange(admission.NewRecords);
            var days = await db.StayChargeDays.Where(d => d.AdmissionId == admissionId && d.VoidedAtUtc == null).ToListAsync(ct);
            InpatientCharges.StageVoids(db, admission, days, userId, now);

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict(http);
        }

        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "CancelAdmission", null,
            JsonSerializer.Serialize(new { admission.AdmissionNumber, admission.PatientId }), request.Reason, ct);
        return Results.Ok(await AdmissionViews.ToResponseAsync(db, users, admission, ct));
    }

    private static Task<Admission?> LoadAsync(InpatientDbContext db, Guid admissionId, Guid tenantId, CancellationToken ct)
        => db.Admissions.Include(a => a.Stays).Include(a => a.CareTeam).FirstOrDefaultAsync(a => a.Id == admissionId && a.TenantId == tenantId, ct);

    private sealed record BedPlace(Bed Bed, Room Room, Ward Ward, RoomType RoomType);

    private static async Task<BedPlace?> BedPlaceAsync(InpatientDbContext db, Guid bedId, Guid tenantId, CancellationToken ct)
    {
        var bed = await db.Beds.FirstOrDefaultAsync(b => b.Id == bedId && b.TenantId == tenantId, ct);
        if (bed is null)
            return null;
        var room = await db.Rooms.AsNoTracking().FirstAsync(r => r.Id == bed.RoomId, ct);
        var ward = await db.Wards.AsNoTracking().FirstAsync(w => w.Id == room.WardId, ct);
        var roomType = await db.RoomTypes.AsNoTracking().FirstAsync(t => t.Id == room.RoomTypeId, ct);
        return new BedPlace(bed, room, ward, roomType);
    }

    // Null when saved; otherwise the 409 answer.
    private static async Task<IResult?> SaveAsync(InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict(http);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: InpatientConstraints.OpenStayPerBed })
        {
            return InpatientAccessGuard.Conflict(http, "The bed was taken by another admission.", "BED_NOT_AVAILABLE");
        }
    }

    private static DischargeSummaryContent Content(DischargeSummaryRequest r)
        => new(r.PrimaryDiagnosisCode, r.SecondaryDiagnosisCodes ?? [], r.Summary, r.DischargeMedications ?? [], r.FollowUpInstructions);

    private static IResult ConcurrencyConflict(HttpContext http)
        => InpatientAccessGuard.Conflict(http, "The admission or bed was changed by another request. Reload it and try again.", "CONCURRENCY_CONFLICT");

    public static IResult AdmissionNotFound(HttpContext http)
        => InpatientAccessGuard.NotFound(http, "The admission could not be found.", "ADMISSION_NOT_FOUND");
}

public static class AdmissionViews
{
    public static async Task<AdmissionResponse> ToResponseAsync(InpatientDbContext db, IUserLookupService users, Admission a, CancellationToken ct)
    {
        var patient = (await users.GetPatientBasicsAsync([a.PatientId], a.TenantId, ct)).GetValueOrDefault(a.PatientId);
        var team = a.CareTeam.Where(m => m.IsActive).ToList();
        var names = await users.GetUserNamesByIdsAsync(team.Select(m => m.UserId).Append(a.AttendingDoctorUserId), ct);
        var ward = await db.Wards.AsNoTracking().Where(w => w.Id == a.CurrentWardId).Select(w => w.Name).FirstOrDefaultAsync(ct);
        var bed = await db.Beds.AsNoTracking().Where(b => b.Id == a.CurrentBedId).Select(b => b.Label).FirstOrDefaultAsync(ct);
        var roomType = a.Stays.OrderBy(s => s.StartedAtUtc).LastOrDefault()?.RoomTypeCode;
        return new AdmissionResponse(
            a.Id, a.AdmissionNumber, a.BranchId, a.PatientId, patient?.FullName, patient?.FileNumber, a.AdmissionRequestId, a.SourceBookingId,
            a.CurrentWardId, ward, a.CurrentBedId, bed, roomType, a.AttendingDoctorUserId, names.GetValueOrDefault(a.AttendingDoctorUserId),
            a.PayerId, a.AdmissionType.ToString(), a.Status.ToString(), a.AdmittedAtUtc, a.ExpectedDischargeDate, a.DischargeType?.ToString(),
            a.DischargeOrderedAtUtc, a.DischargedAtUtc, a.SummaryPending, a.CancelReason,
            team.Select(m => new CareTeamMemberResponse(m.Id, m.UserId, names.GetValueOrDefault(m.UserId), m.Role.ToString(), m.AddedAtUtc)).ToList());
    }

    public static DischargeSummaryResponse ToResponse(DischargeSummary s)
        => new(s.Id, s.AdmissionId, s.Version, s.PrimaryDiagnosisCode,
            JsonSerializer.Deserialize<List<string>>(s.SecondaryDiagnosisCodesJson) ?? [],
            s.Summary,
            JsonSerializer.Deserialize<List<DischargeMedication>>(s.DischargeMedicationsJson) ?? [],
            s.FollowUpInstructions, s.AuthorDoctorUserId, s.CreatedAtUtc);
}
