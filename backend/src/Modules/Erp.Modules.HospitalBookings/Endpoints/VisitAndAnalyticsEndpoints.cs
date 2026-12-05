using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Endpoints;

public static class VisitAndAnalyticsEndpoints
{
    public static IEndpointRouteBuilder MapVisitAndAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings");

        group.MapPost("/bookings/{bookingId:guid}/visit", CompleteVisit)
            .RequireAuthorization("HospitalDoctor")
            .WithName("CompleteHospitalVisit")
            .Produces<ClinicalVisitResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/visits/{visitId:guid}/prescription/items", AddPrescriptionItem)
            .RequireAuthorization("HospitalDoctor")
            .WithName("AddHospitalPrescriptionItem")
            .Produces<VisitPrescriptionDto>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPut("/visits/{visitId:guid}/prescription/items/{itemId:guid}", UpdatePrescriptionItem)
            .RequireAuthorization("HospitalDoctor")
            .WithName("UpdateHospitalPrescriptionItem")
            .Produces<VisitPrescriptionDto>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapDelete("/visits/{visitId:guid}/prescription/items/{itemId:guid}", RemovePrescriptionItem)
            .RequireAuthorization("HospitalDoctor")
            .WithName("RemoveHospitalPrescriptionItem")
            .Produces<VisitPrescriptionDto>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/visits/{visitId:guid}/print", PrintVisit)
            .RequireAuthorization()
            .WithName("PrintHospitalVisit")
            .Produces<VisitPrintResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/patients/me/visits", GetMyVisitSummaries)
            .RequireAuthorization("PatientOnly")
            .WithName("GetMyHospitalVisits")
            .Produces<PagedResult<HospitalVisitSummaryResponse>>(StatusCodes.Status200OK);

        group.MapGet("/patients/{patientId:guid}/visits", GetPatientVisitSummaries)
            .RequireAuthorization("HospitalStaff")
            .WithName("GetPatientHospitalVisits")
            .Produces<PagedResult<HospitalVisitSummaryResponse>>(StatusCodes.Status200OK);

        group.MapGet("/reports/visits", GetVisitReports)
            .RequireAuthorization("HospitalStaff")
            .WithName("GetHospitalVisitReports")
            .Produces<PagedResult<VisitReportItemResponse>>(StatusCodes.Status200OK);

        group.MapGet("/analytics/research", GetResearchAnalytics)
            .RequireAuthorization(policy => policy.RequireRole("SuperAdmin", "TenantAdmin", "Doctor"))
            .WithName("GetHospitalResearchAnalytics")
            .Produces<ResearchAnalyticsResponse>(StatusCodes.Status200OK);

        return app;
    }

    private static async Task<IResult> CompleteVisit(
        Guid bookingId,
        CompleteVisitRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        if (string.IsNullOrWhiteSpace(request.Diagnosis))
            return Results.BadRequest(ErrorResponse.BadRequest("Diagnosis is required to record a clinical visit.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null)
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (string.Equals(currentUser.Role, "Doctor", StringComparison.OrdinalIgnoreCase) &&
            booking.DoctorUserId != currentUser.UserId.Value)
        {
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to record a visit for this booking.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        if (booking.Status is BookingStatus.Cancelled or BookingStatus.NoShow)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot record a visit for booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var existingVisit = await db.ClinicalVisits.FirstOrDefaultAsync(v => v.BookingId == booking.Id && !v.IsDeleted, ct);
        if (existingVisit is not null)
            return Results.Conflict(ErrorResponse.Conflict("A clinical visit has already been recorded for this booking.", code: "CONFLICT", traceId: httpContext.TraceIdentifier));

        var visit = ClinicalVisit.Create(
            booking.Id,
            booking.HospitalCenterId,
            booking.DepartmentId,
            booking.PatientId,
            booking.DoctorUserId,
            booking.DoctorName,
            booking.Specialty,
            request.ChiefComplaint,
            request.Diagnosis.Trim(),
            request.ClinicalNotes,
            request.VitalsJson,
            markCompleted: true);

        var prescriptionNumber = $"RXH-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..21].ToUpperInvariant();
        var prescription = VisitPrescription.Create(
            visit.Id,
            booking.PatientId,
            booking.DoctorUserId,
            prescriptionNumber,
            request.Diagnosis.Trim(),
            request.GeneralInstructions,
            request.FollowUpDateUtc);

        if (request.PrescriptionItems is not null)
        {
            foreach (var item in request.PrescriptionItems)
            {
                if (string.IsNullOrWhiteSpace(item.MedicationName) || string.IsNullOrWhiteSpace(item.Dosage))
                    return Results.BadRequest(ErrorResponse.BadRequest("Each prescription item must include medication name and dosage.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

                prescription.AddItem(VisitPrescriptionItem.Create(
                    prescription.Id,
                    item.MedicationName.Trim(),
                    item.Dosage.Trim(),
                    item.Frequency,
                    item.Duration,
                    item.Instructions));
            }
        }

        booking.MarkCompleted();
        db.ClinicalVisits.Add(visit);
        db.VisitPrescriptions.Add(prescription);
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Completed,
            currentUser.UserId.Value,
            currentUser.Role ?? "Doctor",
            notes: "Clinical visit completed."));

        await db.SaveChangesAsync(ct);

        var hospitalName = await db.HospitalCenters
            .AsNoTracking()
            .Where(h => h.Id == booking.HospitalCenterId)
            .Select(h => h.Name)
            .FirstOrDefaultAsync(ct) ?? string.Empty;

        var rxDto = MapPrescription(prescription);
        await publisher.Publish(new HospitalVisitCompletedIntegrationEvent(
            visit.Id,
            booking.Id,
            booking.PatientId,
            booking.HospitalCenterId,
            hospitalName,
            booking.DoctorUserId,
            booking.DoctorName,
            booking.Specialty,
            visit.VisitedAtUtc,
            visit.Diagnosis,
            prescription.PrescriptionNumber,
            JsonSerializer.Serialize(rxDto.Items),
            prescription.IssuedAtUtc), ct);

        return Results.Ok(MapVisit(visit, rxDto));
    }

    private static async Task<IResult> AddPrescriptionItem(
        Guid visitId,
        PrescriptionItemInput request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.MedicationName) || string.IsNullOrWhiteSpace(request.Dosage))
            return Results.BadRequest(ErrorResponse.BadRequest("Medication name and dosage are required.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var (error, prescription) = await LoadAuthorizedVisitPrescriptionAsync(visitId, currentUser, db, httpContext, ct);
        if (error is not null)
            return error;

        var item = VisitPrescriptionItem.Create(
            prescription!.Id,
            request.MedicationName.Trim(),
            request.Dosage.Trim(),
            request.Frequency,
            request.Duration,
            request.Instructions);

        db.VisitPrescriptionItems.Add(item);
        await db.SaveChangesAsync(ct);

        var refreshed = await LoadPrescriptionDtoAsync(prescription.Id, db, ct);
        return Results.Ok(refreshed);
    }

    private static async Task<IResult> UpdatePrescriptionItem(
        Guid visitId,
        Guid itemId,
        PrescriptionItemInput request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.MedicationName) || string.IsNullOrWhiteSpace(request.Dosage))
            return Results.BadRequest(ErrorResponse.BadRequest("Medication name and dosage are required.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var (error, prescription) = await LoadAuthorizedVisitPrescriptionAsync(visitId, currentUser, db, httpContext, ct);
        if (error is not null)
            return error;

        var item = await db.VisitPrescriptionItems
            .FirstOrDefaultAsync(i => i.Id == itemId && i.VisitPrescriptionId == prescription!.Id && !i.IsDeleted, ct);

        if (item is null)
            return Results.NotFound(ErrorResponse.NotFound("Prescription item could not be found.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        item.Update(
            request.MedicationName.Trim(),
            request.Dosage.Trim(),
            request.Frequency,
            request.Duration,
            request.Instructions);

        await db.SaveChangesAsync(ct);

        var refreshed = await LoadPrescriptionDtoAsync(prescription!.Id, db, ct);
        return Results.Ok(refreshed);
    }

    private static async Task<IResult> RemovePrescriptionItem(
        Guid visitId,
        Guid itemId,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, prescription) = await LoadAuthorizedVisitPrescriptionAsync(visitId, currentUser, db, httpContext, ct);
        if (error is not null)
            return error;

        var item = await db.VisitPrescriptionItems
            .FirstOrDefaultAsync(i => i.Id == itemId && i.VisitPrescriptionId == prescription!.Id && !i.IsDeleted, ct);

        if (item is null)
            return Results.NotFound(ErrorResponse.NotFound("Prescription item could not be found.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        item.SoftDelete(currentUser.UserId?.ToString());
        await db.SaveChangesAsync(ct);

        var refreshed = await LoadPrescriptionDtoAsync(prescription!.Id, db, ct);
        return Results.Ok(refreshed);
    }

    private static async Task<IResult> PrintVisit(
        Guid visitId,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var visit = await db.ClinicalVisits.AsNoTracking().FirstOrDefaultAsync(v => v.Id == visitId && !v.IsDeleted, ct);
        if (visit is null)
            return Results.NotFound(ErrorResponse.NotFound("Clinical visit could not be found.", code: "VISIT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var isStaff = currentUser.Role is "SuperAdmin" or "TenantAdmin" or "Doctor" or "Reception" or "Nurse";
        var isOwningPatient = string.Equals(currentUser.Role, "Patient", StringComparison.OrdinalIgnoreCase) &&
                              currentUser.PatientId.HasValue &&
                              visit.PatientId == currentUser.PatientId.Value;

        if (!isStaff && !isOwningPatient)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == visit.BookingId, ct);
        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == visit.HospitalCenterId, ct);
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == visit.DepartmentId, ct);
        var prescription = await db.VisitPrescriptions
            .AsNoTracking()
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.ClinicalVisitId == visit.Id && !p.IsDeleted, ct);

        var patientNames = await userLookup.GetPatientNamesByIdsAsync([visit.PatientId], ct);

        var items = prescription?.Items
            .Where(i => !i.IsDeleted)
            .Select(MapPrescriptionItem)
            .ToList() ?? [];

        return Results.Ok(new VisitPrintResponse(
            visit.Id,
            booking?.BookingNumber ?? string.Empty,
            hospital?.Name ?? string.Empty,
            hospital?.Address,
            hospital?.Phone,
            department?.Name ?? string.Empty,
            department?.RoomNumber,
            visit.DoctorName,
            visit.Specialty,
            visit.PatientId,
            patientNames.GetValueOrDefault(visit.PatientId),
            visit.VisitedAtUtc,
            visit.CompletedAtUtc,
            visit.ChiefComplaint,
            visit.Diagnosis,
            visit.ClinicalNotes,
            visit.VitalsJson,
            prescription?.PrescriptionNumber,
            prescription?.GeneralInstructions,
            prescription?.FollowUpDateUtc,
            items));
    }

    private static async Task<IResult> GetMyVisitSummaries(
        [AsParameters] PagedRequest pagedRequest,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || !currentUser.PatientId.HasValue)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        return await FetchPatientVisitsAsync(currentUser.PatientId.Value, pagedRequest, db, ct);
    }

    private static Task<IResult> GetPatientVisitSummaries(
        Guid patientId,
        [AsParameters] PagedRequest pagedRequest,
        HospitalBookingsDbContext db,
        CancellationToken ct)
        => FetchPatientVisitsAsync(patientId, pagedRequest, db, ct);

    private static async Task<IResult> FetchPatientVisitsAsync(
        Guid patientId,
        PagedRequest pagedRequest,
        HospitalBookingsDbContext db,
        CancellationToken ct)
    {
        var paged = await db.ClinicalVisits
            .AsNoTracking()
            .Where(v => v.PatientId == patientId && !v.IsDeleted && v.IsCompleted)
            .OrderByDescending(v => v.VisitedAtUtc)
            .ToPagedResultAsync(pagedRequest, ct);

        if (paged.Items.Count == 0)
            return Results.Ok(PagedResult<HospitalVisitSummaryResponse>.Create([], paged.TotalCount, paged.PageNumber, paged.PageSize));

        var bookingIds = paged.Items.Select(v => v.BookingId).Distinct().ToArray();
        var hospitalIds = paged.Items.Select(v => v.HospitalCenterId).Distinct().ToArray();
        var departmentIds = paged.Items.Select(v => v.DepartmentId).Distinct().ToArray();
        var visitIds = paged.Items.Select(v => v.Id).Distinct().ToArray();

        var bookingNumbers = await db.Bookings.AsNoTracking()
            .Where(b => bookingIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, b => b.BookingNumber, ct);

        var hospitalNames = await db.HospitalCenters.AsNoTracking()
            .Where(h => hospitalIds.Contains(h.Id))
            .ToDictionaryAsync(h => h.Id, h => h.Name, ct);

        var departmentNames = await db.Departments.AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Name, ct);

        var prescriptions = await db.VisitPrescriptions
            .AsNoTracking()
            .Include(p => p.Items)
            .Where(p => visitIds.Contains(p.ClinicalVisitId) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.ClinicalVisitId, ct);

        var summaries = paged.Items.Select(v =>
        {
            prescriptions.TryGetValue(v.Id, out var rx);
            return new HospitalVisitSummaryResponse(
                v.Id,
                v.BookingId,
                bookingNumbers.GetValueOrDefault(v.BookingId) ?? string.Empty,
                v.VisitedAtUtc,
                v.CompletedAtUtc,
                v.HospitalCenterId,
                hospitalNames.GetValueOrDefault(v.HospitalCenterId) ?? string.Empty,
                departmentNames.GetValueOrDefault(v.DepartmentId) ?? string.Empty,
                v.DoctorUserId,
                v.DoctorName,
                v.Specialty,
                v.Diagnosis,
                v.ClinicalNotes,
                rx is null ? null : MapPrescription(rx));
        }).ToList();

        return Results.Ok(PagedResult<HospitalVisitSummaryResponse>.Create(summaries, paged.TotalCount, paged.PageNumber, paged.PageSize));
    }

    private static async Task<IResult> GetVisitReports(
        [AsParameters] PagedRequest pagedRequest,
        DateTimeOffset? from,
        DateTimeOffset? to,
        Guid? hospitalCenterId,
        Guid? doctorUserId,
        string? specialty,
        BookingType? bookingType,
        BookingStatus? status,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        CancellationToken ct)
    {
        var query = db.Bookings.AsNoTracking().Where(b => !b.IsDeleted);

        if (string.Equals(currentUser.Role, "Doctor", StringComparison.OrdinalIgnoreCase) && !doctorUserId.HasValue)
            query = query.Where(b => b.DoctorUserId == currentUser.UserId!.Value);

        if (from.HasValue)
            query = query.Where(b => b.ScheduledStartUtc >= from.Value.ToUniversalTime());

        if (to.HasValue)
            query = query.Where(b => b.ScheduledStartUtc <= to.Value.ToUniversalTime());

        if (hospitalCenterId.HasValue)
            query = query.Where(b => b.HospitalCenterId == hospitalCenterId.Value);

        if (doctorUserId.HasValue)
            query = query.Where(b => b.DoctorUserId == doctorUserId.Value);

        if (!string.IsNullOrWhiteSpace(specialty))
            query = query.Where(b => EF.Functions.ILike(b.Specialty, specialty.Trim()));

        if (bookingType.HasValue)
            query = query.Where(b => b.BookingType == bookingType.Value);

        if (status.HasValue)
            query = query.Where(b => b.Status == status.Value);

        query = query.OrderByDescending(b => b.ScheduledStartUtc);

        var paged = await query.ToPagedResultAsync(pagedRequest, ct);
        if (paged.Items.Count == 0)
            return Results.Ok(PagedResult<VisitReportItemResponse>.Create([], paged.TotalCount, paged.PageNumber, paged.PageSize));

        var hospitalIds = paged.Items.Select(b => b.HospitalCenterId).Distinct().ToArray();
        var departmentIds = paged.Items.Select(b => b.DepartmentId).Distinct().ToArray();
        var bookingIds = paged.Items.Select(b => b.Id).Distinct().ToArray();
        var patientIds = paged.Items.Select(b => b.PatientId).Distinct().ToArray();

        var hospitalNames = await db.HospitalCenters.AsNoTracking()
            .Where(h => hospitalIds.Contains(h.Id))
            .ToDictionaryAsync(h => h.Id, h => h.Name, ct);

        var departmentNames = await db.Departments.AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Name, ct);

        var visits = await db.ClinicalVisits.AsNoTracking()
            .Where(v => bookingIds.Contains(v.BookingId) && !v.IsDeleted)
            .ToDictionaryAsync(v => v.BookingId, v => new { v.Id, v.Diagnosis, v.CompletedAtUtc }, ct);

        var patientNames = await userLookup.GetPatientNamesByIdsAsync(patientIds, ct);

        var items = paged.Items.Select(b =>
        {
            visits.TryGetValue(b.Id, out var visit);
            return new VisitReportItemResponse(
                b.Id,
                b.BookingNumber,
                b.HospitalCenterId,
                hospitalNames.GetValueOrDefault(b.HospitalCenterId) ?? string.Empty,
                b.DepartmentId,
                departmentNames.GetValueOrDefault(b.DepartmentId) ?? string.Empty,
                b.PatientId,
                patientNames.GetValueOrDefault(b.PatientId),
                b.DoctorUserId,
                b.DoctorName,
                b.Specialty,
                b.BookingType.ToString(),
                b.Priority.ToString(),
                b.Status.ToString(),
                b.PaymentMethod.ToString(),
                b.PaymentStatus.ToString(),
                b.PaidAmount,
                b.ScheduledStartUtc,
                b.BookedAtUtc,
                visit?.Id,
                visit?.Diagnosis,
                visit?.CompletedAtUtc);
        }).ToList();

        return Results.Ok(PagedResult<VisitReportItemResponse>.Create(items, paged.TotalCount, paged.PageNumber, paged.PageSize));
    }

    private static async Task<IResult> GetResearchAnalytics(
        DateTimeOffset? from,
        DateTimeOffset? to,
        Guid? hospitalCenterId,
        string? specialty,
        BookingType? bookingType,
        HospitalBookingsDbContext db,
        CancellationToken ct)
    {
        var bookingsQuery = db.Bookings.AsNoTracking().Where(b => !b.IsDeleted);

        if (from.HasValue)
            bookingsQuery = bookingsQuery.Where(b => b.ScheduledStartUtc >= from.Value.ToUniversalTime());

        if (to.HasValue)
            bookingsQuery = bookingsQuery.Where(b => b.ScheduledStartUtc <= to.Value.ToUniversalTime());

        if (hospitalCenterId.HasValue)
            bookingsQuery = bookingsQuery.Where(b => b.HospitalCenterId == hospitalCenterId.Value);

        if (!string.IsNullOrWhiteSpace(specialty))
            bookingsQuery = bookingsQuery.Where(b => EF.Functions.ILike(b.Specialty, specialty.Trim()));

        if (bookingType.HasValue)
            bookingsQuery = bookingsQuery.Where(b => b.BookingType == bookingType.Value);

        var bookingRows = await bookingsQuery
            .Select(b => new
            {
                b.Id,
                b.Specialty,
                b.BookingType,
                b.Status,
                b.PaymentStatus,
                b.PaidAmount,
                b.ScheduledStartUtc
            })
            .ToListAsync(ct);

        var bookingIds = bookingRows.Select(b => b.Id).ToArray();
        var visitRows = bookingIds.Length == 0
            ? []
            : await db.ClinicalVisits
                .AsNoTracking()
                .Where(v => bookingIds.Contains(v.BookingId) && !v.IsDeleted && v.IsCompleted)
                .Select(v => new { v.BookingId, v.Diagnosis })
                .ToListAsync(ct);

        var completedSet = visitRows.Select(v => v.BookingId).ToHashSet();

        var bySpecialty = bookingRows
            .GroupBy(b => b.Specialty)
            .Select(g => new SpecialtyAnalyticsItem(
                g.Key,
                g.Count(),
                g.Count(x => completedSet.Contains(x.Id)),
                g.Count(x => x.BookingType == BookingType.Online),
                g.Count(x => x.BookingType == BookingType.WalkIn)))
            .OrderByDescending(x => x.BookingsCount)
            .ToList();

        var totalDiagnoses = visitRows.Count;
        var byDiagnosis = visitRows
            .GroupBy(v => v.Diagnosis)
            .Select(g => new DiagnosisAnalyticsItem(
                g.Key,
                g.Count(),
                totalDiagnoses > 0 ? Math.Round((decimal)g.Count() * 100m / totalDiagnoses, 2) : 0m))
            .OrderByDescending(x => x.Count)
            .Take(25)
            .ToList();

        var byStatus = bookingRows
            .GroupBy(b => b.Status.ToString())
            .Select(g => new StatusAnalyticsItem(g.Key, g.Count()))
            .OrderByDescending(x => x.Count)
            .ToList();

        var dailyTrends = bookingRows
            .GroupBy(b => DateOnly.FromDateTime(b.ScheduledStartUtc.UtcDateTime))
            .Select(g => new DailyTrendAnalyticsItem(
                g.Key,
                g.Count(),
                g.Count(x => completedSet.Contains(x.Id)),
                g.Count(x => x.BookingType == BookingType.Online),
                g.Count(x => x.BookingType == BookingType.WalkIn)))
            .OrderBy(x => x.Date)
            .ToList();

        var response = new ResearchAnalyticsResponse(
            from?.ToUniversalTime(),
            to?.ToUniversalTime(),
            bookingRows.Count,
            bookingRows.Count(b => b.BookingType == BookingType.Online),
            bookingRows.Count(b => b.BookingType == BookingType.WalkIn),
            visitRows.Count,
            bookingRows.Count(b => b.Status == BookingStatus.Cancelled),
            bookingRows.Count(b => b.Status == BookingStatus.NoShow),
            bookingRows.Where(b => b.PaymentStatus == BookingPaymentStatus.Paid).Sum(b => b.PaidAmount),
            bySpecialty,
            byDiagnosis,
            byStatus,
            dailyTrends);

        return Results.Ok(response);
    }

    private static async Task<(IResult? Error, VisitPrescription? Prescription)> LoadAuthorizedVisitPrescriptionAsync(
        Guid visitId,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return (Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized), null);

        var visit = await db.ClinicalVisits.AsNoTracking().FirstOrDefaultAsync(v => v.Id == visitId && !v.IsDeleted, ct);
        if (visit is null)
            return (Results.NotFound(ErrorResponse.NotFound("Clinical visit could not be found.", code: "VISIT_NOT_FOUND", traceId: httpContext.TraceIdentifier)), null);

        if (string.Equals(currentUser.Role, "Doctor", StringComparison.OrdinalIgnoreCase) &&
            visit.DoctorUserId != currentUser.UserId.Value)
        {
            return (Results.Json(ErrorResponse.Forbidden("You do not have permission to modify this visit prescription.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden), null);
        }

        var prescription = await db.VisitPrescriptions
            .FirstOrDefaultAsync(p => p.ClinicalVisitId == visit.Id && !p.IsDeleted, ct);

        if (prescription is null)
            return (Results.NotFound(ErrorResponse.NotFound("Prescription could not be found for this visit.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier)), null);

        return (null, prescription);
    }

    private static async Task<VisitPrescriptionDto?> LoadPrescriptionDtoAsync(
        Guid prescriptionId,
        HospitalBookingsDbContext db,
        CancellationToken ct)
    {
        var prescription = await db.VisitPrescriptions
            .AsNoTracking()
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == prescriptionId && !p.IsDeleted, ct);

        return prescription is null ? null : MapPrescription(prescription);
    }

    private static ClinicalVisitResponse MapVisit(ClinicalVisit v, VisitPrescriptionDto? prescription) => new(
        v.Id,
        v.BookingId,
        v.HospitalCenterId,
        v.DepartmentId,
        v.PatientId,
        v.DoctorUserId,
        v.DoctorName,
        v.Specialty,
        v.ChiefComplaint,
        v.Diagnosis,
        v.ClinicalNotes,
        v.VitalsJson,
        v.VisitedAtUtc,
        v.CompletedAtUtc,
        v.IsCompleted,
        prescription);

    private static VisitPrescriptionDto MapPrescription(VisitPrescription p) => new(
        p.Id,
        p.PrescriptionNumber,
        p.DiagnosisSummary,
        p.GeneralInstructions,
        p.FollowUpDateUtc,
        p.IssuedAtUtc,
        p.Items.Where(i => !i.IsDeleted).Select(MapPrescriptionItem).ToList());

    private static VisitPrescriptionItemDto MapPrescriptionItem(VisitPrescriptionItem i) => new(
        i.Id,
        i.MedicationName,
        i.Dosage,
        i.Frequency,
        i.Duration,
        i.Instructions);
}
