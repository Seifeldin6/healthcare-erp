using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Erp.SharedKernel.Sync;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.HospitalBookings.Endpoints;

// Change feeds for offline staff devices. Each feed returns changes since an opaque cursor, oldest first, with soft-deleted
// records as tombstones. Scopes: the caller's tenant (optionally one center), and for clinical data one patient the caller
// may currently read under PATIENT HISTORY ACCESS. Cursors are bound to the caller, collection and scope.
public static class SyncEndpoints
{
    public const string CentersCollection = "hospital-centers";
    public const string DepartmentsCollection = "departments";
    public const string SlotsCollection = "schedule-slots";
    public const string BookingsCollection = "bookings";
    public const string VisitsCollection = "clinical-visits";
    public const string PrescriptionsCollection = "visit-prescriptions";
    public const string CashDrawerShiftsCollection = "cash-drawer-shifts";

    public static IEndpointRouteBuilder MapSyncEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings/sync");

        group.MapGet("/hospital-centers", GetCenterChanges)
            .RequireAuthorization(Policies.HospitalSyncRead)
            .WithName("SyncHospitalCenters")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .WithSummary("Changes to the caller's tenant centers (branches) since the cursor.")
            .Produces<SyncFeedResponse<HospitalCenterSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/departments", GetDepartmentChanges)
            .RequireAuthorization(Policies.HospitalSyncRead)
            .WithName("SyncDepartments")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .WithSummary("Changes to departments of the caller's tenant, optionally one center, since the cursor.")
            .Produces<SyncFeedResponse<DepartmentSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/schedule-slots", GetSlotChanges)
            .RequireAuthorization(Policies.HospitalSyncRead)
            .WithName("SyncScheduleSlots")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .WithSummary("Changes to schedule slots of the caller's tenant inside the operational window since the cursor.")
            .Produces<SyncFeedResponse<ScheduleSlotSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/bookings", GetBookingChanges)
            .RequireAuthorization(Policies.HospitalSyncRead)
            .WithName("SyncBookings")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .WithSummary("Changes to bookings of the caller's tenant inside the operational window since the cursor (a doctor gets only their own); each booking carries its open care team.")
            .Produces<SyncFeedResponse<BookingSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/cash-drawer-shifts", GetCashDrawerShiftChanges)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .WithName("SyncCashDrawerShifts")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .WithSummary("Changes to cash drawer shifts since the cursor: the TenantAdmin gets every shift of the tenant (optionally one center), Reception only its own.")
            .Produces<SyncFeedResponse<CashDrawerShiftSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/patients/{patientId:guid}/clinical-visits", GetVisitChanges)
            .RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("SyncPatientClinicalVisits")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .WithSummary("Changes to one patient's clinical visits (the caller's tenant, plus other tenants while the patient's history-sharing consent is active), for the doctor or assigned nurse handling the patient.")
            .Produces<SyncFeedResponse<ClinicalVisitSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/patients/{patientId:guid}/visit-prescriptions", GetPrescriptionChanges)
            .RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("SyncPatientVisitPrescriptions")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .WithSummary("Changes to one patient's visit prescriptions (items included), with the same tenant and history-sharing scope as the clinical visits feed.")
            .Produces<SyncFeedResponse<VisitPrescriptionSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        return app;
    }

    private static async Task<IResult> GetCenterChanges(
        [AsParameters] SyncFeedRequest feed,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || currentUser.UserId is not { } userId)
            return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");

        if (!TryCursor(feed, CentersCollection, Scope(userId, null), httpContext, out var cursor, out var error))
            return error;

        var query = db.HospitalCenters.IgnoreQueryFilters().Where(h => h.TenantId == tenantId);
        return Results.Ok(await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, h => new HospitalCenterSyncDto(
            h.TenantId,
            h.Name,
            h.CenterType.ToString(),
            h.Address,
            h.Phone,
            h.AllowReceptionRescheduleOrSwap,
            h.IsActive), ct));
    }

    private static async Task<IResult> GetDepartmentChanges(
        [AsParameters] SyncFeedRequest feed,
        Guid? hospitalCenterId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (scopeError, centerIds, userId) = await ResolveCenterScopeAsync(hospitalCenterId, currentUser, guard, db, httpContext, ct);
        if (scopeError is not null)
            return scopeError;

        if (!TryCursor(feed, DepartmentsCollection, Scope(userId, hospitalCenterId), httpContext, out var cursor, out var error))
            return error;

        var query = db.Departments.IgnoreQueryFilters().Where(d => centerIds.Contains(d.HospitalCenterId));
        return Results.Ok(await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, d => new DepartmentSyncDto(
            d.HospitalCenterId,
            d.Name,
            d.Specialty,
            d.RoomNumber,
            d.IsActive), ct));
    }

    private static async Task<IResult> GetSlotChanges(
        [AsParameters] SyncFeedRequest feed,
        Guid? hospitalCenterId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IOptions<SyncOptions> syncOptions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (scopeError, centerIds, userId) = await ResolveCenterScopeAsync(hospitalCenterId, currentUser, guard, db, httpContext, ct);
        if (scopeError is not null)
            return scopeError;

        if (!TryCursor(feed, SlotsCollection, Scope(userId, hospitalCenterId), httpContext, out var cursor, out var error))
            return error;

        var windowStart = WindowStart(syncOptions.Value);
        var query = db.ScheduleSlots.IgnoreQueryFilters()
            .Where(s => centerIds.Contains(s.HospitalCenterId) && s.StartAtUtc >= windowStart);
        return Results.Ok(await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, s => new ScheduleSlotSyncDto(
            s.HospitalCenterId,
            s.DepartmentId,
            s.DoctorUserId,
            s.DoctorName,
            s.Specialty,
            s.StartAtUtc,
            s.EndAtUtc,
            s.ConsultationFee,
            s.Status.ToString(),
            s.HeldUntilUtc), ct));
    }

    private static async Task<IResult> GetBookingChanges(
        [AsParameters] SyncFeedRequest feed,
        Guid? hospitalCenterId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IOptions<SyncOptions> syncOptions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (scopeError, centerIds, userId) = await ResolveCenterScopeAsync(hospitalCenterId, currentUser, guard, db, httpContext, ct);
        if (scopeError is not null)
            return scopeError;

        if (!TryCursor(feed, BookingsCollection, Scope(userId, hospitalCenterId), httpContext, out var cursor, out var error))
            return error;

        var windowStart = WindowStart(syncOptions.Value);
        var query = db.Bookings.IgnoreQueryFilters()
            .Where(b => centerIds.Contains(b.HospitalCenterId) && b.ScheduledStartUtc >= windowStart);

        // Same visibility as the booking list: a doctor gets only their own bookings and is the only staff role that sees
        // the patient's condition description.
        var isDoctor = guard.IsDoctor;
        if (isDoctor)
            query = query.Where(b => b.DoctorUserId == userId);

        var page = await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, b => new BookingSyncDto(
            b.BookingNumber,
            b.HospitalCenterId,
            b.DepartmentId,
            b.ScheduleSlotId,
            b.PatientId,
            null,
            b.DoctorUserId,
            b.DoctorName,
            b.Specialty,
            b.BookingType.ToString(),
            b.Priority.ToString(),
            b.Status.ToString(),
            b.PaymentMethod.ToString(),
            b.PaymentStatus.ToString(),
            b.PaidAmount,
            b.Currency,
            b.PaidAtUtc,
            b.ScheduledStartUtc,
            b.ScheduledEndUtc,
            b.BookedAtUtc,
            b.ArrivedAtUtc,
            b.QueueNumber,
            b.ReferralSourceType,
            b.ReferralReferenceId,
            b.ReferralNotes,
            b.CancellationReason,
            b.CancelledAtUtc,
            isDoctor ? b.PatientNotes : null,
            null,
            b.ReceiptNumber,
            b.ProvisionalReceiptReference,
            b.CalledInAtUtc,
            b.AttendanceConfirmedAtUtc,
            b.IsFreeFollowUp,
            b.CashDrawerShiftId), ct);

        var patientIds = page.Changes.Where(c => c.Data is not null).Select(c => c.Data!.PatientId).Distinct().ToArray();
        if (patientIds.Length == 0)
            return Results.Ok(page);

        var names = await userLookup.GetPatientNamesByIdsAsync(patientIds, ct);
        var careTeams = await CareTeamEndpoints.LoadOpenCareTeamsAsync(db, userLookup, page.Changes.Where(c => c.Data is not null).Select(c => c.Id).ToList(), ct);
        return Results.Ok(page with
        {
            Changes = page.Changes
                .Select(c => c.Data is null ? c : c with
                {
                    Data = c.Data with
                    {
                        PatientName = names.GetValueOrDefault(c.Data.PatientId),
                        CareTeam = careTeams.GetValueOrDefault(c.Id) ?? []
                    }
                })
                .ToList()
        });
    }

    private static async Task<IResult> GetCashDrawerShiftChanges(
        [AsParameters] SyncFeedRequest feed,
        Guid? hospitalCenterId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (scopeError, centerIds, userId) = await ResolveCenterScopeAsync(hospitalCenterId, currentUser, guard, db, httpContext, ct);
        if (scopeError is not null)
            return scopeError;

        if (!TryCursor(feed, CashDrawerShiftsCollection, Scope(userId, hospitalCenterId), httpContext, out var cursor, out var error))
            return error;

        var query = db.CashDrawerShifts.IgnoreQueryFilters().Where(s => centerIds.Contains(s.HospitalCenterId));
        if (string.Equals(currentUser.Role, Roles.Reception, StringComparison.OrdinalIgnoreCase))
            query = query.Where(s => s.CashierUserId == userId);

        return Results.Ok(await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, s => new CashDrawerShiftSyncDto(
            s.HospitalCenterId,
            s.CashierUserId,
            s.Status.ToString(),
            s.OpeningBalance,
            s.Currency,
            s.OpenedAtUtc,
            s.OpenedOnDeviceAtUtc,
            s.ClosedAtUtc,
            s.ClosedByUserId,
            s.CashCollected,
            s.CashRefunded,
            s.NonCashCollected,
            s.ExpectedCash,
            s.CountedCash,
            s.Variance,
            s.ClosingNotes), ct));
    }

    private static async Task<IResult> GetVisitChanges(
        Guid patientId,
        [AsParameters] SyncFeedRequest feed,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IHospitalCareRelationshipReader careRelationshipReader,
        ICrossTenantHistoryGate historyGate,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (accessError, userId) = await AuthorizeClinicalAsync(patientId, currentUser, guard, careRelationshipReader, httpContext, ct);
        if (accessError is not null)
            return accessError;

        var scope = await ClinicalScopeAsync(patientId, userId, guard, historyGate, ct);
        if (!TryCursor(feed, VisitsCollection, scope.CursorScope, httpContext, out var cursor, out var error))
            return error;

        var ownCenterIds = scope.OwnCenterIds;
        var historySharing = scope.HistorySharing;
        var query = db.ClinicalVisits.IgnoreQueryFilters()
            .Where(v => v.PatientId == patientId && (historySharing || ownCenterIds.Contains(v.HospitalCenterId)) && (v.IsCompleted || v.IsDeleted));

        var page = await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, v => new ClinicalVisitSyncDto(
            v.BookingId,
            v.HospitalCenterId,
            v.DepartmentId,
            v.PatientId,
            v.DoctorUserId,
            v.DoctorName,
            v.Specialty,
            v.ChiefComplaint,
            v.Diagnosis,
            v.DiagnosisCode,
            v.ClinicalNotes,
            v.VitalsJson,
            v.VisitedAtUtc,
            v.CompletedAtUtc,
            v.IsCompleted), ct);

        var crossTenant = page.Changes.Any(c => c.Data is not null && !ownCenterIds.Contains(c.Data.HospitalCenterId));
        await AuditClinicalSyncAsync(auditLogService, currentUser, patientId, VisitsCollection, page.Changes.Count, historySharing, crossTenant, httpContext, ct);
        return Results.Ok(page);
    }

    private static async Task<IResult> GetPrescriptionChanges(
        Guid patientId,
        [AsParameters] SyncFeedRequest feed,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IHospitalCareRelationshipReader careRelationshipReader,
        ICrossTenantHistoryGate historyGate,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (accessError, userId) = await AuthorizeClinicalAsync(patientId, currentUser, guard, careRelationshipReader, httpContext, ct);
        if (accessError is not null)
            return accessError;

        var scope = await ClinicalScopeAsync(patientId, userId, guard, historyGate, ct);
        if (!TryCursor(feed, PrescriptionsCollection, scope.CursorScope, httpContext, out var cursor, out var error))
            return error;

        var ownCenterIds = scope.OwnCenterIds;
        var historySharing = scope.HistorySharing;
        var query = db.VisitPrescriptions.IgnoreQueryFilters()
            .Where(p => p.PatientId == patientId &&
                        (historySharing ||
                         db.ClinicalVisits.IgnoreQueryFilters().Any(v => v.Id == p.ClinicalVisitId && ownCenterIds.Contains(v.HospitalCenterId))));

        var page = await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, p => new VisitPrescriptionSyncDto(
            p.ClinicalVisitId,
            p.PatientId,
            p.DoctorUserId,
            p.PrescriptionNumber,
            p.DiagnosisSummary,
            p.GeneralInstructions,
            p.FollowUpDateUtc,
            p.IssuedAtUtc,
            p.Items
                .Where(i => !i.IsDeleted)
                .OrderBy(i => i.CreatedAt)
                .Select(i => new VisitPrescriptionItemDto(i.Id, i.MedicationName, i.Dosage, i.Frequency, i.Duration, i.Instructions))
                .ToList()), ct);

        var visitIds = page.Changes.Where(c => c.Data is not null).Select(c => c.Data!.ClinicalVisitId).ToList();
        var crossTenant = historySharing && visitIds.Count > 0 &&
                          await db.ClinicalVisits.IgnoreQueryFilters().AsNoTracking().AnyAsync(v => visitIds.Contains(v.Id) && !ownCenterIds.Contains(v.HospitalCenterId), ct);
        await AuditClinicalSyncAsync(auditLogService, currentUser, patientId, PrescriptionsCollection, page.Changes.Count, historySharing, crossTenant, httpContext, ct);
        return Results.Ok(page);
    }

    // Own tenant's records always; other tenants' records only while the patient's history-sharing consent is active and
    // the patient approved this tenant (M-02). The cursor scope records which of the two the device received, so a cursor
    // issued before a consent or approval change is refused (400 SYNC_CURSOR_INVALID) and the device starts again.
    private static async Task<(bool HistorySharing, List<Guid> OwnCenterIds, string CursorScope)> ClinicalScopeAsync(
        Guid patientId,
        Guid userId,
        HospitalAccessGuard guard,
        ICrossTenantHistoryGate historyGate,
        CancellationToken ct)
    {
        var historySharing = (await historyGate.EvaluateAsync(patientId, guard.StaffTenantId ?? Guid.Empty, ct)).Allowed;
        var ownCenterIds = await guard.CallerCenterIds().ToListAsync(ct);
        var scope = $"{userId:N}:patient:{patientId:N}" + (historySharing ? ":shared" : string.Empty);
        return (historySharing, ownCenterIds, scope);
    }

    private static async Task<(IResult? Error, IQueryable<Guid> CenterIds, Guid UserId)> ResolveCenterScopeAsync(
        Guid? hospitalCenterId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || currentUser.UserId is not { } userId)
            return (HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account."), Enumerable.Empty<Guid>().AsQueryable(), Guid.Empty);

        // Deleted centers stay in scope so their records' tombstones still reach devices.
        var centers = db.HospitalCenters.IgnoreQueryFilters().AsNoTracking().Where(h => h.TenantId == tenantId);
        if (hospitalCenterId is { } centerId)
        {
            if (!await centers.AnyAsync(h => h.Id == centerId, ct))
                return (HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND"), Enumerable.Empty<Guid>().AsQueryable(), Guid.Empty);
            centers = centers.Where(h => h.Id == centerId);
        }

        return (null, centers.Select(h => h.Id), userId);
    }

    private static async Task<(IResult? Error, Guid UserId)> AuthorizeClinicalAsync(
        Guid patientId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        IHospitalCareRelationshipReader careRelationshipReader,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is null || currentUser.UserId is not { } userId)
            return (HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account."), Guid.Empty);

        if (!await careRelationshipReader.HasActiveCareRelationshipAsync(patientId, userId, currentUser.Role ?? string.Empty, guard.StaffTenantId, ct))
            return (HospitalAccessGuard.Forbidden(httpContext, "Clinical history is available only to the doctor or nurse handling an active booking for this patient."), Guid.Empty);

        return (null, userId);
    }

    // A page that discloses clinical records is audited like any clinical history read; an empty page discloses nothing.
    private static Task AuditClinicalSyncAsync(
        IAuditLogService auditLogService,
        ICurrentUserService currentUser,
        Guid patientId,
        string collection,
        int changesCount,
        bool historySharing,
        bool crossTenant,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (changesCount == 0)
            return Task.CompletedTask;

        return auditLogService.LogAsync(
            currentUser.UserId,
            currentUser.TenantId,
            ModuleNames.HospitalBookings,
            "PatientClinicalHistory",
            patientId.ToString(),
            "SyncClinicalHistory",
            null,
            JsonSerializer.Serialize(new
            {
                PatientId = patientId,
                Collection = collection,
                ChangesCount = changesCount,
                Endpoint = $"GET {httpContext.Request.Path}",
                ActorRole = currentUser.Role,
                HistorySharing = historySharing,
                CrossTenant = crossTenant
            }),
            null,
            ct);
    }

    private static bool TryCursor(SyncFeedRequest feed, string collection, string scope, HttpContext httpContext, out SyncCursor cursor, out IResult error)
    {
        error = Results.Empty;
        if (SyncCursor.TryDecode(feed.Cursor, collection, scope, out cursor))
            return true;

        error = Results.BadRequest(ErrorResponse.BadRequest(
            "The sync cursor is not valid for this feed. Start again without a cursor.",
            code: "SYNC_CURSOR_INVALID",
            traceId: httpContext.TraceIdentifier));
        return false;
    }

    private static string Scope(Guid userId, Guid? hospitalCenterId)
        => hospitalCenterId is { } centerId ? $"{userId:N}:center:{centerId:N}" : $"{userId:N}:tenant";

    // Whole UTC days, so the window boundary does not move between the pages of one sync run.
    private static DateTimeOffset WindowStart(SyncOptions options)
        => new(DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-Math.Max(1, options.OperationalWindowDays)), TimeSpan.Zero);
}

public sealed record HospitalCenterSyncDto(
    Guid TenantId,
    string Name,
    string CenterType,
    string? Address,
    string? Phone,
    bool AllowReceptionRescheduleOrSwap,
    bool IsActive);

public sealed record DepartmentSyncDto(
    Guid HospitalCenterId,
    string Name,
    string Specialty,
    string? RoomNumber,
    bool IsActive);

public sealed record ScheduleSlotSyncDto(
    Guid HospitalCenterId,
    Guid DepartmentId,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    DateTimeOffset StartAtUtc,
    DateTimeOffset EndAtUtc,
    decimal ConsultationFee,
    string Status,
    DateTimeOffset? HeldUntilUtc);

// The queue position is derived from other bookings, so it is not synced; devices compute it from the synced bookings.
public sealed record BookingSyncDto(
    string BookingNumber,
    Guid HospitalCenterId,
    Guid DepartmentId,
    Guid? ScheduleSlotId,
    Guid PatientId,
    string? PatientName,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    string BookingType,
    string Priority,
    string Status,
    string PaymentMethod,
    string PaymentStatus,
    decimal PaidAmount,
    string Currency,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset ScheduledStartUtc,
    DateTimeOffset ScheduledEndUtc,
    DateTimeOffset BookedAtUtc,
    DateTimeOffset? ArrivedAtUtc,
    int QueueNumber,
    string? ReferralSourceType,
    Guid? ReferralReferenceId,
    string? ReferralNotes,
    string? CancellationReason,
    DateTimeOffset? CancelledAtUtc,
    string? PatientNotes,
    IReadOnlyList<CareTeamMemberDto>? CareTeam = null,
    string? ReceiptNumber = null,
    string? ProvisionalReceiptReference = null,
    DateTimeOffset? CalledInAtUtc = null,
    DateTimeOffset? AttendanceConfirmedAtUtc = null,
    bool IsFreeFollowUp = false,
    Guid? CashDrawerShiftId = null);

public sealed record CashDrawerShiftSyncDto(
    Guid HospitalCenterId,
    Guid CashierUserId,
    string Status,
    decimal OpeningBalance,
    string Currency,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? OpenedOnDeviceAtUtc,
    DateTimeOffset? ClosedAtUtc,
    Guid? ClosedByUserId,
    decimal? CashCollected,
    decimal? CashRefunded,
    decimal? NonCashCollected,
    decimal? ExpectedCash,
    decimal? CountedCash,
    decimal? Variance,
    string? ClosingNotes);

public sealed record ClinicalVisitSyncDto(
    Guid BookingId,
    Guid HospitalCenterId,
    Guid DepartmentId,
    Guid PatientId,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    string? ChiefComplaint,
    string Diagnosis,
    string? DiagnosisCode,
    string? ClinicalNotes,
    string? VitalsJson,
    DateTimeOffset VisitedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    bool IsCompleted);

public sealed record VisitPrescriptionSyncDto(
    Guid ClinicalVisitId,
    Guid PatientId,
    Guid DoctorUserId,
    string PrescriptionNumber,
    string DiagnosisSummary,
    string? GeneralInstructions,
    DateTimeOffset? FollowUpDateUtc,
    DateTimeOffset IssuedAtUtc,
    IReadOnlyList<VisitPrescriptionItemDto> Items);
