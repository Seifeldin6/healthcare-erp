using System.Text.Json;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Erp.SharedKernel.Sync;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Inpatient.Endpoints;

// The bed management board (no clinical fields, so the desk reads it), the patient app's view of admissions, and the
// offline change feeds of beds and admissions.
public static class BoardPatientAndSyncEndpoints
{
    public const string BedsCollection = "inpatient-beds";
    public const string AdmissionsCollection = "inpatient-admissions";

    public static IEndpointRouteBuilder MapBoardPatientAndSyncEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inpatient");

        group.MapGet("/bed-board", BedBoard).RequireAuthorization(Policies.TenantStaff)
            .WithName("GetBedBoard")
            .WithSummary("Per ward of the branch: beds by status, occupancy, expected discharges today, and each bed with its patient (name, file number, admission number, attending doctor). No clinical fields.")
            .WithErrorCodes("BRANCH_NOT_FOUND")
            .Produces<BedBoardResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/patients/me/admissions", MyAdmissions).RequireAuthorization(Policies.PatientOnly)
            .WithName("GetMyAdmissions")
            .WithSummary("The patient's own admissions (branch, ward, times, status; discharge summary and medications after discharge). With dependentPatientId a guardian gets status rows only: a minor's admissions, open ones included; an adult dependent's closed ones only.")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DEPENDENT_NOT_LINKED")
            .Produces<List<PatientAdmissionResponse>>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status400BadRequest).Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/sync/beds", SyncBeds).RequireAuthorization(Policies.TenantStaff)
            .WithName("SyncInpatientBeds").WithSummary("Changes to the tenant's beds since the cursor (status, current admission).")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .Produces<SyncFeedResponse<BedSyncDto>>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        group.MapGet("/sync/admissions", SyncAdmissions).RequireAuthorization(Policies.TenantStaff)
            .WithName("SyncInpatientAdmissions").WithSummary("Changes to the tenant's admissions since the cursor (operational fields only).")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .Produces<SyncFeedResponse<AdmissionSyncDto>>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<IResult> BedBoard(
        Guid branchId, InpatientAccessGuard guard, InpatientDbContext db, IBranchDirectory branches, IUserLookupService users,
        IOptions<InpatientOptions> options, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var branch = await branches.GetBranchAsync(branchId, ct);
        if (branch is null || branch.TenantId != tenantId)
            return InpatientAccessGuard.NotFound(http, "The branch could not be found.", "BRANCH_NOT_FOUND");

        var today = LocalTime.Today(options.Value.ResolveTimeZone(), DateTimeOffset.UtcNow);
        var wards = await db.Wards.AsNoTracking().Where(w => w.TenantId == tenantId && w.BranchId == branchId && w.IsActive).OrderBy(w => w.Code).ToListAsync(ct);
        var wardIds = wards.Select(w => w.Id).ToList();
        var beds = await (from b in db.Beds.AsNoTracking()
                          join r in db.Rooms.AsNoTracking() on b.RoomId equals r.Id
                          join t in db.RoomTypes.AsNoTracking() on r.RoomTypeId equals t.Id
                          where wardIds.Contains(r.WardId) && b.IsActive && r.IsActive
                          orderby r.Code, b.Label
                          select new { Bed = b, r.WardId, RoomCode = r.Code, RoomTypeCode = t.Code }).ToListAsync(ct);
        var open = await db.Admissions.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.BranchId == branchId && (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeOrdered))
            .ToListAsync(ct);
        var byBed = open.ToDictionary(a => a.CurrentBedId);
        var patients = await users.GetPatientBasicsAsync(open.Select(a => a.PatientId), tenantId, ct);
        var doctors = await users.GetUserNamesByIdsAsync(open.Select(a => a.AttendingDoctorUserId), ct);
        var pending = await db.AdmissionRequests.CountAsync(r => r.TenantId == tenantId && r.BranchId == branchId &&
                                                                 (r.Status == AdmissionRequestStatus.Pending || r.Status == AdmissionRequestStatus.BedReserved), ct);

        var result = wards.Select(w =>
        {
            var rows = beds.Where(b => b.WardId == w.Id).Select(b =>
            {
                var admission = byBed.GetValueOrDefault(b.Bed.Id);
                var patient = admission is null ? null : patients.GetValueOrDefault(admission.PatientId);
                return new BedBoardBed(
                    b.Bed.Id, b.Bed.Label, b.Bed.RoomId, b.RoomCode, b.RoomTypeCode, b.Bed.Status.ToString(), b.Bed.StatusChangedAtUtc,
                    admission?.Id, admission?.AdmissionNumber, patient?.FullName, patient?.FileNumber, admission?.AdmittedAtUtc,
                    admission?.ExpectedDischargeDate, admission?.Status == AdmissionStatus.DischargeOrdered,
                    admission is null ? null : doctors.GetValueOrDefault(admission.AttendingDoctorUserId));
            }).ToList();
            var counts = Enum.GetValues<BedStatus>().ToDictionary(s => s.ToString(), s => rows.Count(r => r.Status == s.ToString()));
            var usable = rows.Count(r => r.Status != nameof(BedStatus.OutOfService));
            var occupied = rows.Count(r => r.Status == nameof(BedStatus.Occupied));
            var expected = open.Count(a => a.CurrentWardId == w.Id && (a.Status == AdmissionStatus.DischargeOrdered || a.ExpectedDischargeDate == today));
            return new BedBoardWard(w.Id, w.Code, w.Name, w.WardType.ToString(), w.GenderPolicy.ToString(), counts,
                usable == 0 ? 0m : Math.Round(100m * occupied / usable, 1), expected, rows);
        }).ToList();

        return Results.Ok(new BedBoardResponse(branchId, today, pending, result));
    }

    private static async Task<IResult> MyAdmissions(
        Guid? dependentPatientId, InpatientAccessGuard guard, InpatientDbContext db, IBranchDirectory branches, IUserLookupService users,
        IPatientGuardianshipReader guardianship, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.PatientId is not { } ownPatientId)
            return Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: http.TraceIdentifier));

        var patientId = ownPatientId;
        var asGuardian = dependentPatientId is { } dependent && dependent != ownPatientId;
        var minor = false;
        if (asGuardian)
        {
            if (!await guardianship.IsDeskVerifiedGuardianOfAsync(ownPatientId, dependentPatientId!.Value, ct))
            {
                return Results.Json(
                    ErrorResponse.Forbidden("You are not the verified guardian of this family member.", code: "DEPENDENT_NOT_LINKED", traceId: http.TraceIdentifier),
                    statusCode: StatusCodes.Status403Forbidden);
            }

            patientId = dependentPatientId.Value;
            var basics = (await users.GetPatientBasicsAsync([patientId], null, ct)).GetValueOrDefault(patientId);
            minor = basics is not null && basics.IsMinorOn(LocalTime.Today(options.Value.ResolveTimeZone(), DateTimeOffset.UtcNow));
        }

        var query = db.Admissions.AsNoTracking().Where(a => a.PatientId == patientId);
        // Relatives of an adult never see an open admission (rules.md PATIENT APP).
        if (asGuardian && !minor)
            query = query.Where(a => a.Status == AdmissionStatus.Discharged || a.Status == AdmissionStatus.Cancelled);
        var admissions = await query.OrderByDescending(a => a.AdmittedAtUtc).Take(100).ToListAsync(ct);

        var wardNames = await db.Wards.AsNoTracking().Where(w => admissions.Select(a => a.CurrentWardId).Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.Name, ct);
        var branchNames = new Dictionary<Guid, string?>();
        foreach (var branchId in admissions.Select(a => a.BranchId).Distinct())
            branchNames[branchId] = (await branches.GetBranchAsync(branchId, ct))?.Name;

        var summaries = new Dictionary<Guid, DischargeSummary>();
        if (!asGuardian)
        {
            var discharged = admissions.Where(a => a.Status == AdmissionStatus.Discharged).Select(a => a.Id).ToList();
            var all = await db.DischargeSummaries.AsNoTracking().Where(s => discharged.Contains(s.AdmissionId)).ToListAsync(ct);
            summaries = all.GroupBy(s => s.AdmissionId).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Version).First());
        }

        var rows = admissions.Select(a =>
        {
            PatientDischargeSummary? summary = null;
            if (summaries.TryGetValue(a.Id, out var s))
            {
                summary = new PatientDischargeSummary(s.Summary,
                    JsonSerializer.Deserialize<List<DischargeMedication>>(s.DischargeMedicationsJson) ?? [], s.FollowUpInstructions, s.CreatedAtUtc);
            }

            // A guardian sees an ordered discharge as still admitted: only admitted, discharged or cancelled.
            var status = asGuardian && a.Status == AdmissionStatus.DischargeOrdered ? nameof(AdmissionStatus.Admitted) : a.Status.ToString();
            return new PatientAdmissionResponse(a.Id, status, a.BranchId, branchNames.GetValueOrDefault(a.BranchId), wardNames.GetValueOrDefault(a.CurrentWardId),
                a.AdmittedAtUtc, a.DischargedAtUtc, asGuardian, asGuardian ? null : a.AdmissionNumber, summary);
        }).ToList();

        if (asGuardian)
        {
            await audit.LogAsync(guard.UserId, admissions.FirstOrDefault()?.TenantId, ModuleNames.Inpatient, nameof(Admission), patientId.ToString(), "ReadDependentRecord",
                null, JsonSerializer.Serialize(new { DependentPatientId = patientId, Read = "Admissions", Minor = minor }), null, ct);
        }

        return Results.Ok(rows);
    }

    private static async Task<IResult> SyncBeds([AsParameters] SyncFeedRequest feed, InpatientAccessGuard guard, InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        if (!SyncCursor.TryDecode(feed.Cursor, BedsCollection, $"{userId:N}:tenant", out var cursor))
            return CursorInvalid(http);

        var wardOf = db.Rooms.AsNoTracking();
        return Results.Ok(await SyncFeedReader.ReadAsync(db, db.Beds.Where(b => b.TenantId == tenantId), cursor, feed.EffectiveLimit, b => new BedSyncDto(
            b.RoomId, wardOf.Where(r => r.Id == b.RoomId).Select(r => r.WardId).FirstOrDefault(), b.Label, b.Status.ToString(), b.StatusChangedAtUtc, b.CurrentAdmissionId, b.IsActive), ct));
    }

    private static async Task<IResult> SyncAdmissions([AsParameters] SyncFeedRequest feed, InpatientAccessGuard guard, InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        if (!SyncCursor.TryDecode(feed.Cursor, AdmissionsCollection, $"{userId:N}:tenant", out var cursor))
            return CursorInvalid(http);

        return Results.Ok(await SyncFeedReader.ReadAsync(db, db.Admissions.Where(a => a.TenantId == tenantId), cursor, feed.EffectiveLimit, a => new AdmissionSyncDto(
            a.AdmissionNumber, a.BranchId, a.PatientId, a.CurrentWardId, a.CurrentBedId, a.AttendingDoctorUserId, a.AdmissionType.ToString(), a.Status.ToString(),
            a.AdmittedAtUtc, a.ExpectedDischargeDate, a.DischargedAtUtc), ct));
    }

    private static IResult CursorInvalid(HttpContext http)
        => Results.BadRequest(ErrorResponse.BadRequest("The sync cursor is not valid for this feed. Start again without a cursor.", code: "SYNC_CURSOR_INVALID", traceId: http.TraceIdentifier));
}
