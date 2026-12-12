using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Printing;
using Erp.SharedKernel.Reporting;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Modules.HospitalBookings.Endpoints;

public static class VisitAndAnalyticsEndpoints
{
    public static IEndpointRouteBuilder MapVisitAndAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings");

        // Clinical writes finish visits of bookings that already exist, so they stay allowed while the module is read-only.
        group.MapPost("/bookings/{bookingId:guid}/visit", CompleteVisit)
            .RequireAuthorization(Policies.HospitalClinicalWrite)
            .AllowWhenModuleReadOnly()
            .WithName("CompleteHospitalVisit")
            .WithErrorCodes("BOOKING_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONFLICT")
            .Produces<ClinicalVisitResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/visits/{visitId:guid}/prescription/items", AddPrescriptionItem)
            .RequireAuthorization(Policies.HospitalClinicalWrite)
            .AllowWhenModuleReadOnly()
            .WithName("AddHospitalPrescriptionItem")
            .WithErrorCodes("VISIT_NOT_FOUND", "RESOURCE_NOT_FOUND")
            .Produces<VisitPrescriptionDto>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPut("/visits/{visitId:guid}/prescription/items/{itemId:guid}", UpdatePrescriptionItem)
            .RequireAuthorization(Policies.HospitalClinicalWrite)
            .AllowWhenModuleReadOnly()
            .WithName("UpdateHospitalPrescriptionItem")
            .WithErrorCodes("VISIT_NOT_FOUND", "RESOURCE_NOT_FOUND")
            .Produces<VisitPrescriptionDto>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapDelete("/visits/{visitId:guid}/prescription/items/{itemId:guid}", RemovePrescriptionItem)
            .RequireAuthorization(Policies.HospitalClinicalWrite)
            .AllowWhenModuleReadOnly()
            .WithName("RemoveHospitalPrescriptionItem")
            .WithErrorCodes("VISIT_NOT_FOUND", "RESOURCE_NOT_FOUND")
            .Produces<VisitPrescriptionDto>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/visits/{visitId:guid}/print", PrintVisit)
            .RequireAuthorization(Policies.HospitalVisitPrint)
            .WithName("PrintHospitalVisit")
            .WithErrorCodes("VISIT_NOT_FOUND")
            .Produces<VisitPrintResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/visits/{visitId:guid}/print.pdf", PrintVisitPdf)
            .RequireAuthorization(Policies.HospitalVisitPrint)
            .WithName("PrintHospitalVisitPdf")
            .WithSummary("Visit report as a server-rendered PDF (same access and audit as the JSON visit print).")
            .WithErrorCodes("VISIT_NOT_FOUND")
            .Produces<byte[]>(StatusCodes.Status200OK, "application/pdf");

        group.MapGet("/visits/{visitId:guid}/prescription/print", PrintVisitPrescription)
            .RequireAuthorization(Policies.HospitalVisitPrint)
            .WithName("PrintHospitalVisitPrescription")
            .WithSummary("Prescription as structured JSON for client-side rendering, with a ready thermal layout (columns query, 24 to 64).")
            .WithErrorCodes("VISIT_NOT_FOUND", "RESOURCE_NOT_FOUND")
            .Produces<PrintableDocument>(StatusCodes.Status200OK);

        group.MapGet("/visits/{visitId:guid}/prescription/print.pdf", PrintVisitPrescriptionPdf)
            .RequireAuthorization(Policies.HospitalVisitPrint)
            .WithName("PrintHospitalVisitPrescriptionPdf")
            .WithSummary("Prescription as a server-rendered PDF.")
            .WithErrorCodes("VISIT_NOT_FOUND", "RESOURCE_NOT_FOUND")
            .Produces<byte[]>(StatusCodes.Status200OK, "application/pdf");

        group.MapGet("/patients/me/visits", GetMyVisitSummaries)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("GetMyHospitalVisits")
            .WithSummary("The signed-in patient's completed visits, or a linked dependent's (dependentPatientId; audited).")
            .WithErrorCodes(PatientActor.NotLinkedCode)
            .Produces<PagedResult<HospitalVisitSummaryResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/patients/{patientId:guid}/visits", GetPatientVisitSummaries)
            .RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("GetPatientHospitalVisits")
            .Produces<PagedResult<HospitalVisitSummaryResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/reports/visits", GetVisitReports)
            .RequireAuthorization(Policies.HospitalStaffRead)
            .WithName("GetHospitalVisitReports")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<PagedResult<VisitReportItemResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/analytics/research", GetResearchAnalytics)
            .RequireAuthorization(Policies.HospitalAnalyticsRead)
            .WithName("GetHospitalResearchAnalytics")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<ResearchAnalyticsResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        return app;
    }

    private static async Task<IResult> CompleteVisit(
        Guid bookingId,
        CompleteVisitRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null || !await guard.OwnsCenterAsync(booking.HospitalCenterId, ct))
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // Only the treating doctor of the booking records the clinical visit.
        if (booking.DoctorUserId != currentUser.UserId.Value)
            return HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to record a visit for this booking.");

        // A visit needs a patient who arrived: checked in, or a walk-in already paid at the desk. Unpaid holds never qualify.
        var isPaidWalkIn = booking.Status == BookingStatus.Confirmed &&
                           booking.BookingType == BookingType.WalkIn &&
                           booking.PaymentStatus == BookingPaymentStatus.Paid;
        if (booking.Status != BookingStatus.CheckedIn && !isPaidWalkIn)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot record a visit for booking in status '{booking.Status}'. Check the patient in first.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var existingVisit = await db.ClinicalVisits.FirstOrDefaultAsync(v => v.BookingId == booking.Id && !v.IsDeleted, ct);
        if (existingVisit is not null)
            return Results.Conflict(ErrorResponse.Conflict("A clinical visit has already been recorded for this booking.", code: "CONFLICT", traceId: httpContext.TraceIdentifier));

        if (request.VisitId is { } clientVisitId && await db.ClinicalVisits.IgnoreQueryFilters().AnyAsync(v => v.Id == clientVisitId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A clinical visit with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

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
            request.DiagnosisCode,
            request.ClinicalNotes,
            request.VitalsJson,
            markCompleted: true,
            id: request.VisitId);

        var prescriptionNumber = $"RXH-{DateTimeOffset.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..21].ToUpperInvariant();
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
                prescription.AddItem(VisitPrescriptionItem.Create(
                    prescription.Id,
                    item.MedicationName.Trim(),
                    item.Dosage.Trim(),
                    item.Frequency,
                    item.Duration,
                    item.Instructions,
                    item.Id));
            }
        }

        booking.MarkCompleted();
        db.ClinicalVisits.Add(visit);
        db.VisitPrescriptions.Add(prescription);
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Completed,
            currentUser.UserId.Value,
            currentUser.Role ?? Roles.Doctor,
            notes: "Clinical visit completed."));

        var hospitalName = await db.HospitalCenters
            .AsNoTracking()
            .Where(h => h.Id == booking.HospitalCenterId)
            .Select(h => h.Name)
            .FirstOrDefaultAsync(ct) ?? string.Empty;

        var rxDto = MapPrescription(prescription);
        db.AddIntegrationEvent(new HospitalVisitCompletedIntegrationEvent(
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
            prescription.IssuedAtUtc,
            guard.StaffTenantId));

        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            currentUser.TenantId,
            ModuleNames.HospitalBookings,
            "ClinicalVisit",
            visit.Id.ToString(),
            "CompleteClinicalVisit",
            null,
            JsonSerializer.Serialize(new { BookingId = booking.Id, PrescriptionId = prescription.Id, ItemsCount = prescription.Items.Count }),
            null,
            ct);

        await events.FlushPendingAsync(ct);

        return Results.Ok(MapVisit(visit, rxDto));
    }

    private static async Task<IResult> AddPrescriptionItem(
        Guid visitId,
        PrescriptionItemInput request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, prescription) = await LoadAuthorizedVisitPrescriptionAsync(visitId, currentUser, guard, db, httpContext, ct);
        if (error is not null)
            return error;

        if (request.Id is { } clientItemId && await db.VisitPrescriptionItems.IgnoreQueryFilters().AnyAsync(i => i.Id == clientItemId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A prescription item with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        var item = VisitPrescriptionItem.Create(
            prescription!.Id,
            request.MedicationName.Trim(),
            request.Dosage.Trim(),
            request.Frequency,
            request.Duration,
            request.Instructions,
            request.Id);

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.VisitPrescriptionItems.Add(item);
            await db.SaveChangesAsync(ct);
            await PublishPrescriptionChangedAsync(db, prescription, ct);
            await tx.CommitAsync(ct);
        }

        await LogPrescriptionItemChangeAsync(auditLogService, currentUser, item, "AddPrescriptionItem", null, SnapshotItem(item), ct);

        var refreshed = await LoadPrescriptionDtoAsync(prescription.Id, db, ct);
        return Results.Ok(refreshed);
    }

    private static async Task<IResult> UpdatePrescriptionItem(
        Guid visitId,
        Guid itemId,
        PrescriptionItemInput request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, prescription) = await LoadAuthorizedVisitPrescriptionAsync(visitId, currentUser, guard, db, httpContext, ct);
        if (error is not null)
            return error;

        var item = await db.VisitPrescriptionItems
            .FirstOrDefaultAsync(i => i.Id == itemId && i.VisitPrescriptionId == prescription!.Id && !i.IsDeleted, ct);

        if (item is null)
            return Results.NotFound(ErrorResponse.NotFound("Prescription item could not be found.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var oldJson = SnapshotItem(item);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            item.Update(
                request.MedicationName.Trim(),
                request.Dosage.Trim(),
                request.Frequency,
                request.Duration,
                request.Instructions);
            await db.SaveChangesAsync(ct);
            await PublishPrescriptionChangedAsync(db, prescription!, ct);
            await tx.CommitAsync(ct);
        }

        await LogPrescriptionItemChangeAsync(auditLogService, currentUser, item, "UpdatePrescriptionItem", oldJson, SnapshotItem(item), ct);

        var refreshed = await LoadPrescriptionDtoAsync(prescription!.Id, db, ct);
        return Results.Ok(refreshed);
    }

    private static async Task<IResult> RemovePrescriptionItem(
        Guid visitId,
        Guid itemId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, prescription) = await LoadAuthorizedVisitPrescriptionAsync(visitId, currentUser, guard, db, httpContext, ct);
        if (error is not null)
            return error;

        var item = await db.VisitPrescriptionItems
            .FirstOrDefaultAsync(i => i.Id == itemId && i.VisitPrescriptionId == prescription!.Id && !i.IsDeleted, ct);

        if (item is null)
            return Results.NotFound(ErrorResponse.NotFound("Prescription item could not be found.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var removedJson = SnapshotItem(item);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            item.SoftDelete(currentUser.UserId?.ToString());
            await db.SaveChangesAsync(ct);
            await PublishPrescriptionChangedAsync(db, prescription!, ct);
            await tx.CommitAsync(ct);
        }

        await LogPrescriptionItemChangeAsync(auditLogService, currentUser, item, "RemovePrescriptionItem", removedJson, null, ct);

        var refreshed = await LoadPrescriptionDtoAsync(prescription!.Id, db, ct);
        return Results.Ok(refreshed);
    }

    private static async Task<IResult> PrintVisit(
        Guid visitId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, print) = await LoadVisitPrintAsync(visitId, "PrintClinicalVisit", currentUser, guard, db, userLookup, auditLogService, httpContext, ct);
        return error ?? Results.Ok(print);
    }

    private static async Task<IResult> PrintVisitPdf(
        Guid visitId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, print) = await LoadVisitPrintAsync(visitId, "PrintClinicalVisit", currentUser, guard, db, userLookup, auditLogService, httpContext, ct);
        if (error is not null)
            return error;

        var sections = new List<PrintSection>
        {
            new("Visit",
            [
                new PrintField("Booking", print!.BookingNumber),
                new PrintField("Department", print.DepartmentName + (print.RoomNumber is null ? string.Empty : $" (room {print.RoomNumber})")),
                new PrintField("Doctor", $"{print.DoctorName} - {print.Specialty}"),
                new PrintField("Patient", print.PatientName ?? print.PatientId.ToString()),
                new PrintField("Visit date", print.VisitDateUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'"))
            ]),
            new("Assessment", ClinicalFields(print))
        };
        if (print.PrescriptionItems.Count > 0)
            sections.Add(PrescriptionSection(print));

        var document = PrintableDocumentBuilder.Create(
            "VisitReport", print.PrescriptionNumber ?? print.BookingNumber, "Visit report", print.CompletedAtUtc ?? print.VisitDateUtc,
            print.HospitalName, print.HospitalAddress, print.HospitalPhone, sections, null, PrintableDocumentBuilder.DefaultThermalColumns);
        return Results.File(SimplePdfWriter.Render(document), SimplePdfWriter.ContentType, $"visit-report-{print.BookingNumber}.pdf");
    }

    private static async Task<IResult> PrintVisitPrescription(
        Guid visitId,
        int? columns,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, document) = await BuildPrescriptionDocumentAsync(visitId, columns, currentUser, guard, db, userLookup, auditLogService, httpContext, ct);
        return error ?? Results.Ok(document);
    }

    private static async Task<IResult> PrintVisitPrescriptionPdf(
        Guid visitId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, document) = await BuildPrescriptionDocumentAsync(visitId, null, currentUser, guard, db, userLookup, auditLogService, httpContext, ct);
        return error ?? Results.File(SimplePdfWriter.Render(document!), SimplePdfWriter.ContentType, $"prescription-{document!.DocumentNumber}.pdf");
    }

    private static async Task<(IResult? Error, PrintableDocument? Document)> BuildPrescriptionDocumentAsync(
        Guid visitId,
        int? columns,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, print) = await LoadVisitPrintAsync(visitId, "PrintVisitPrescription", currentUser, guard, db, userLookup, auditLogService, httpContext, ct);
        if (error is not null)
            return (error, null);

        if (print!.PrescriptionNumber is null)
            return (Results.NotFound(ErrorResponse.NotFound("Prescription could not be found for this visit.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier)), null);

        var sections = new List<PrintSection>
        {
            new(null,
            [
                new PrintField("Patient", print.PatientName ?? print.PatientId.ToString()),
                new PrintField("Doctor", $"{print.DoctorName} - {print.Specialty}"),
                new PrintField("Diagnosis", print.Diagnosis)
            ]),
            PrescriptionSection(print)
        };

        var document = PrintableDocumentBuilder.Create(
            "Prescription", print.PrescriptionNumber, "Prescription", print.CompletedAtUtc ?? print.VisitDateUtc,
            print.HospitalName, print.HospitalAddress, print.HospitalPhone, sections, print.GeneralInstructions,
            PrintableDocumentBuilder.ClampColumns(columns));
        return (null, document);
    }

    private static List<PrintField> ClinicalFields(VisitPrintResponse print)
    {
        var fields = new List<PrintField>();
        if (!string.IsNullOrWhiteSpace(print.ChiefComplaint))
            fields.Add(new PrintField("Chief complaint", print.ChiefComplaint));
        fields.Add(new PrintField("Diagnosis", print.DiagnosisCode is null ? print.Diagnosis : $"{print.Diagnosis} ({print.DiagnosisCode})"));
        if (!string.IsNullOrWhiteSpace(print.ClinicalNotes))
            fields.Add(new PrintField("Notes", print.ClinicalNotes));
        if (print.FollowUpDateUtc is { } followUp)
            fields.Add(new PrintField("Follow-up", followUp.UtcDateTime.ToString("yyyy-MM-dd")));
        return fields;
    }

    private static PrintSection PrescriptionSection(VisitPrintResponse print)
        => new("Prescription", print.PrescriptionItems.Select(i => new PrintField(
            i.MedicationName,
            string.Join(", ", new[] { i.Dosage, i.Frequency, i.Duration, i.Instructions }.Where(v => !string.IsNullOrWhiteSpace(v))))).ToList());

    private static async Task<(IResult? Error, VisitPrintResponse? Print)> LoadVisitPrintAsync(
        Guid visitId,
        string auditAction,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return (Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized), null);

        var visit = await db.ClinicalVisits.AsNoTracking().FirstOrDefaultAsync(v => v.Id == visitId && !v.IsDeleted, ct);
        if (visit is null)
            return (Results.NotFound(ErrorResponse.NotFound("Clinical visit could not be found.", code: "VISIT_NOT_FOUND", traceId: httpContext.TraceIdentifier)), null);

        if (guard.IsPatient)
        {
            // The patient, or the guardian of a dependent (audited), prints the visit.
            var patientActor = httpContext.RequestServices.GetRequiredService<PatientActor>();
            if (!await patientActor.CanActForAsync(visit.PatientId, ct))
                return (HospitalAccessGuard.Forbidden(httpContext), null);
            await patientActor.AuditIfDependentAsync(visit.PatientId, null, DependentAuditActions.ReadDependentRecord, "ClinicalVisit", visit.Id.ToString(),
                new { Read = auditAction }, ct);
        }
        else
        {
            // Visit print is for the treating doctor only (besides the patient); any other doctor does not learn the visit exists.
            if (visit.DoctorUserId != currentUser.UserId.Value || !await guard.OwnsCenterAsync(visit.HospitalCenterId, ct))
                return (HospitalAccessGuard.NotFound(httpContext, "Clinical visit could not be found.", "VISIT_NOT_FOUND"), null);

            await auditLogService.LogAsync(
                currentUser.UserId,
                currentUser.TenantId,
                ModuleNames.HospitalBookings,
                "ClinicalVisit",
                visit.Id.ToString(),
                auditAction,
                null,
                JsonSerializer.Serialize(new
                {
                    PatientId = visit.PatientId,
                    Endpoint = $"GET {httpContext.Request.Path}",
                    ActorRole = currentUser.Role,
                    CrossTenant = false
                }),
                null,
                ct);
        }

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

        return (null, new VisitPrintResponse(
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
            items,
            visit.DiagnosisCode));
    }

    // dependentPatientId: a guardian reads a dependent's visit history (audited).
    private static async Task<IResult> GetMyVisitSummaries(
        [AsParameters] PagedRequest pagedRequest,
        Guid? dependentPatientId,
        ICurrentUserService currentUser,
        PatientActor patientActor,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || !currentUser.PatientId.HasValue)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        if (await patientActor.ResolveAsync(dependentPatientId, ct) is not { } patientId)
            return PatientActor.NotLinked(httpContext);

        var visits = await FetchPatientVisitsAsync(patientId, pagedRequest, db, ct);
        await patientActor.AuditIfDependentAsync(patientId, null, DependentAuditActions.ReadDependentRecord, "PatientClinicalHistory", patientId.ToString(),
            new { Read = "Visits", Count = visits.Items.Count }, ct);
        return Results.Ok(visits);
    }

    private static async Task<IResult> GetPatientVisitSummaries(
        Guid patientId,
        [AsParameters] PagedRequest pagedRequest,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IHospitalCareRelationshipReader careRelationshipReader,
        ICrossTenantHistoryGate historyGate,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is null || currentUser.UserId is null)
            return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");

        // Doctor: the doctor of an active booking for this patient (Confirmed/CheckedIn/Completed, from confirmation until
        // 30 days after the visit). Nurse: assigned to the care team of such a booking.
        if (!await careRelationshipReader.HasActiveCareRelationshipAsync(patientId, currentUser.UserId.Value, currentUser.Role ?? string.Empty, guard.StaffTenantId, ct))
            return HospitalAccessGuard.Forbidden(httpContext, "Clinical history is available only to the doctor or nurse handling an active booking for this patient.");

        // The caller's own tenant's visits are always returned; other tenants' visits only while the patient's history-sharing
        // consent is active and the patient approved this tenant (M-02), so creating a booking alone never reveals another
        // tenant's records.
        var gate = await historyGate.EvaluateAsync(patientId, guard.StaffTenantId.Value, ct);
        var ownCenterIds = await guard.CallerCenterIds().ToListAsync(ct);
        var page = await FetchPatientVisitsAsync(patientId, pagedRequest, db, ct, gate.Allowed ? null : ownCenterIds);

        await auditLogService.LogAsync(
            currentUser.UserId,
            currentUser.TenantId,
            ModuleNames.HospitalBookings,
            "PatientClinicalHistory",
            patientId.ToString(),
            "ReadClinicalHistory",
            null,
            JsonSerializer.Serialize(new
            {
                PatientId = patientId,
                Endpoint = $"GET {httpContext.Request.Path}",
                ActorRole = currentUser.Role,
                gate.HistorySharing,
                gate.TenantApproved,
                CrossTenant = page.Items.Any(v => !ownCenterIds.Contains(v.HospitalCenterId))
            }),
            null,
            ct);

        return Results.Ok(page);
    }

    private static async Task<PagedResult<HospitalVisitSummaryResponse>> FetchPatientVisitsAsync(
        Guid patientId,
        PagedRequest pagedRequest,
        HospitalBookingsDbContext db,
        CancellationToken ct,
        IReadOnlyCollection<Guid>? restrictToCenterIds = null)
    {
        var visits = db.ClinicalVisits
            .AsNoTracking()
            .Where(v => v.PatientId == patientId && !v.IsDeleted && v.IsCompleted);
        if (restrictToCenterIds is not null)
            visits = visits.Where(v => restrictToCenterIds.Contains(v.HospitalCenterId));

        var paged = await visits
            .OrderByDescending(v => v.VisitedAtUtc)
            .Select(v => new
            {
                v.Id,
                v.BookingId,
                v.VisitedAtUtc,
                v.CompletedAtUtc,
                v.HospitalCenterId,
                v.DoctorUserId,
                v.DoctorName,
                v.Specialty,
                v.Diagnosis,
                v.DiagnosisCode,
                v.ClinicalNotes,
                BookingNumber = db.Bookings.Where(b => b.Id == v.BookingId).Select(b => b.BookingNumber).FirstOrDefault(),
                HospitalName = db.HospitalCenters.Where(h => h.Id == v.HospitalCenterId).Select(h => h.Name).FirstOrDefault(),
                DepartmentName = db.Departments.Where(d => d.Id == v.DepartmentId).Select(d => d.Name).FirstOrDefault()
            })
            .ToPagedResultAsync(pagedRequest, ct);

        if (paged.Items.Count == 0)
            return PagedResult<HospitalVisitSummaryResponse>.Create([], paged.TotalCount, paged.PageNumber, paged.PageSize);

        var visitIds = paged.Items.Select(v => v.Id).ToArray();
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
                v.BookingNumber ?? string.Empty,
                v.VisitedAtUtc,
                v.CompletedAtUtc,
                v.HospitalCenterId,
                v.HospitalName ?? string.Empty,
                v.DepartmentName ?? string.Empty,
                v.DoctorUserId,
                v.DoctorName,
                v.Specialty,
                v.Diagnosis,
                v.ClinicalNotes,
                rx is null ? null : MapPrescription(rx),
                v.DiagnosisCode);
        }).ToList();

        return PagedResult<HospitalVisitSummaryResponse>.Create(summaries, paged.TotalCount, paged.PageNumber, paged.PageSize);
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
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!guard.HasStaffReadScope || currentUser.UserId is null)
            return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");

        var query = guard.ScopeBookingsForRead(db.Bookings.AsNoTracking().Where(b => !b.IsDeleted));

        if (guard.IsDoctor)
            doctorUserId = currentUser.UserId.Value;

        var includeDiagnosis = guard.IsDoctor;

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

        var paged = await query
            .OrderByDescending(b => b.ScheduledStartUtc)
            .Select(b => new
            {
                b.Id,
                b.BookingNumber,
                b.HospitalCenterId,
                HospitalName = db.HospitalCenters.Where(h => h.Id == b.HospitalCenterId).Select(h => h.Name).FirstOrDefault(),
                b.DepartmentId,
                DepartmentName = db.Departments.Where(d => d.Id == b.DepartmentId).Select(d => d.Name).FirstOrDefault(),
                b.PatientId,
                b.DoctorUserId,
                b.DoctorName,
                b.Specialty,
                b.BookingType,
                b.Priority,
                b.Status,
                b.PaymentMethod,
                b.PaymentStatus,
                b.PaidAmount,
                b.ScheduledStartUtc,
                b.BookedAtUtc,
                Visit = db.ClinicalVisits
                    .Where(v => v.BookingId == b.Id && !v.IsDeleted)
                    .Select(v => new { v.Id, v.Diagnosis, v.CompletedAtUtc })
                    .FirstOrDefault()
            })
            .ToPagedResultAsync(pagedRequest, ct);

        if (paged.Items.Count == 0)
            return Results.Ok(PagedResult<VisitReportItemResponse>.Create([], paged.TotalCount, paged.PageNumber, paged.PageSize));

        // Patient names are personal data: the platform owner sees operational rows without them.
        var patientNames = guard.IsSuperAdmin
            ? new Dictionary<Guid, string>()
            : await userLookup.GetPatientNamesByIdsAsync(paged.Items.Select(b => b.PatientId).Distinct().ToArray(), ct);

        var diagnosedVisitIds = includeDiagnosis
            ? paged.Items.Where(b => b.Visit is not null).Select(b => b.Visit!.Id).ToList()
            : [];
        if (diagnosedVisitIds.Count > 0)
        {
            await auditLogService.LogAsync(
                currentUser.UserId,
                currentUser.TenantId,
                ModuleNames.HospitalBookings,
                "ClinicalVisit",
                diagnosedVisitIds[0].ToString(),
                "ReadVisitReportDiagnoses",
                null,
                JsonSerializer.Serialize(new { VisitIds = diagnosedVisitIds, Endpoint = $"GET {httpContext.Request.Path}", ActorRole = currentUser.Role }),
                null,
                ct);
        }

        var items = paged.Items.Select(b => new VisitReportItemResponse(
            b.Id,
            b.BookingNumber,
            b.HospitalCenterId,
            b.HospitalName ?? string.Empty,
            b.DepartmentId,
            b.DepartmentName ?? string.Empty,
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
            b.Visit?.Id,
            includeDiagnosis ? b.Visit?.Diagnosis : null,
            b.Visit?.CompletedAtUtc)).ToList();

        return Results.Ok(PagedResult<VisitReportItemResponse>.Create(items, paged.TotalCount, paged.PageNumber, paged.PageSize));
    }

    // De-identified, aggregated research view. Non-SuperAdmin callers see only their own tenant (the guard scope).
    // Aggregation runs in SQL; every count that covers fewer than MinimumGroupSize distinct patients is suppressed, so
    // no small group can point to a patient. Revenue and free-text diagnoses are never included; diagnoses are grouped
    // by ICD-10 code and only for doctors.
    private static async Task<IResult> GetResearchAnalytics(
        [AsParameters] ResearchAnalyticsQuery filter,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!guard.HasStaffReadScope)
            return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");

        // ResearchAnalyticsQueryValidator guarantees both bounds and a bounded span. The range is widened to whole UTC days
        // (the day buckets below), so two requests can never differ by a few seconds and isolate single bookings (V-15).
        var (fromUtc, toUtc) = ReportPeriods.Align(
            filter.From!.Value.ToUniversalTime(), filter.To!.Value.ToUniversalTime(), ReportPeriodAlignment.Day, TimeZoneInfo.Utc);

        var bookings = guard.ScopeBookingsForRead(db.Bookings.AsNoTracking().Where(b => !b.IsDeleted))
            .Where(b => b.ScheduledStartUtc >= fromUtc && b.ScheduledStartUtc < toUtc);

        // No center, specialty or booking type filter (task 15b): the only inputs are whole days, so two requests can
        // differ only by whole days, and every cell published for a day is protected against that day's totals.
        var rows = bookings.Select(b => new
        {
            b.PatientId,
            b.Specialty,
            b.BookingType,
            b.Status,
            Year = b.ScheduledStartUtc.Year,
            Month = b.ScheduledStartUtc.Month,
            Day = b.ScheduledStartUtc.Day,
            Completed = db.ClinicalVisits.Any(v => v.BookingId == b.Id && !v.IsDeleted && v.IsCompleted)
        });

        var totals = await rows
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Bookings = g.Count(),
                Patients = g.Select(x => x.PatientId).Distinct().Count(),
                Online = g.Count(x => x.BookingType == BookingType.Online),
                OnlinePatients = g.Where(x => x.BookingType == BookingType.Online).Select(x => x.PatientId).Distinct().Count(),
                WalkIn = g.Count(x => x.BookingType == BookingType.WalkIn),
                WalkInPatients = g.Where(x => x.BookingType == BookingType.WalkIn).Select(x => x.PatientId).Distinct().Count(),
                Completed = g.Count(x => x.Completed),
                CompletedPatients = g.Where(x => x.Completed).Select(x => x.PatientId).Distinct().Count(),
                Cancelled = g.Count(x => x.Status == BookingStatus.Cancelled),
                CancelledPatients = g.Where(x => x.Status == BookingStatus.Cancelled).Select(x => x.PatientId).Distinct().Count(),
                NoShow = g.Count(x => x.Status == BookingStatus.NoShow),
                NoShowPatients = g.Where(x => x.Status == BookingStatus.NoShow).Select(x => x.PatientId).Distinct().Count()
            })
            .FirstOrDefaultAsync(ct);

        var specialtyGroups = await rows
            .GroupBy(x => x.Specialty)
            .Select(g => new
            {
                Key = g.Key,
                Bookings = g.Count(),
                Patients = g.Select(x => x.PatientId).Distinct().Count(),
                Completed = g.Count(x => x.Completed),
                CompletedPatients = g.Where(x => x.Completed).Select(x => x.PatientId).Distinct().Count(),
                Online = g.Count(x => x.BookingType == BookingType.Online),
                OnlinePatients = g.Where(x => x.BookingType == BookingType.Online).Select(x => x.PatientId).Distinct().Count(),
                WalkIn = g.Count(x => x.BookingType == BookingType.WalkIn),
                WalkInPatients = g.Where(x => x.BookingType == BookingType.WalkIn).Select(x => x.PatientId).Distinct().Count()
            })
            .ToListAsync(ct);

        var statusGroups = await rows
            .GroupBy(x => x.Status)
            .Select(g => new { Key = g.Key, Bookings = g.Count(), Patients = g.Select(x => x.PatientId).Distinct().Count() })
            .ToListAsync(ct);

        var dayGroups = await rows
            .GroupBy(x => new { x.Year, x.Month, x.Day })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                Bookings = g.Count(),
                Patients = g.Select(x => x.PatientId).Distinct().Count(),
                Completed = g.Count(x => x.Completed),
                CompletedPatients = g.Where(x => x.Completed).Select(x => x.PatientId).Distinct().Count(),
                Online = g.Count(x => x.BookingType == BookingType.Online),
                OnlinePatients = g.Where(x => x.BookingType == BookingType.Online).Select(x => x.PatientId).Distinct().Count(),
                WalkIn = g.Count(x => x.BookingType == BookingType.WalkIn),
                WalkInPatients = g.Where(x => x.BookingType == BookingType.WalkIn).Select(x => x.PatientId).Distinct().Count()
            })
            .ToListAsync(ct);

        const int k = ResearchAnalytics.MinimumGroupSize;
        const string online = nameof(BookingType.Online);
        const string walkIn = nameof(BookingType.WalkIn);
        var totalPatients = totals?.Patients ?? 0;

        // Differencing (M-04, task 26): two ranges that differ by one day subtract to that day's count. A range-level
        // figure is therefore published only when every day of the range is empty or covers at least k patients for that
        // figure; otherwise it is hidden like a small group.
        static bool SmallDay(int count, int patients) => count > 0 && patients < k;
        var anySmallDay = dayGroups.Any(d => SmallDay(d.Bookings, d.Patients) || SmallDay(d.Online, d.OnlinePatients) ||
                                             SmallDay(d.WalkIn, d.WalkInPatients) || SmallDay(d.Completed, d.CompletedPatients));
        var specialtiesWithSmallDay = (await rows
                .GroupBy(x => new { x.Specialty, x.Year, x.Month, x.Day })
                .Select(g => new
                {
                    g.Key.Specialty,
                    Bookings = g.Count(),
                    Patients = g.Select(x => x.PatientId).Distinct().Count(),
                    Online = g.Count(x => x.BookingType == BookingType.Online),
                    OnlinePatients = g.Where(x => x.BookingType == BookingType.Online).Select(x => x.PatientId).Distinct().Count(),
                    WalkIn = g.Count(x => x.BookingType == BookingType.WalkIn),
                    WalkInPatients = g.Where(x => x.BookingType == BookingType.WalkIn).Select(x => x.PatientId).Distinct().Count(),
                    Completed = g.Count(x => x.Completed),
                    CompletedPatients = g.Where(x => x.Completed).Select(x => x.PatientId).Distinct().Count()
                })
                .ToListAsync(ct))
            .Where(g => SmallDay(g.Bookings, g.Patients) || SmallDay(g.Online, g.OnlinePatients) ||
                        SmallDay(g.WalkIn, g.WalkInPatients) || SmallDay(g.Completed, g.CompletedPatients))
            .Select(g => g.Specialty)
            .ToHashSet();
        var statusesWithSmallDay = (await rows
                .GroupBy(x => new { x.Status, x.Year, x.Month, x.Day })
                .Select(g => new { g.Key.Status, Bookings = g.Count(), Patients = g.Select(x => x.PatientId).Distinct().Count() })
                .ToListAsync(ct))
            .Where(g => SmallDay(g.Bookings, g.Patients))
            .Select(g => g.Status)
            .ToHashSet();
        var hiddenForSmallDays = specialtyGroups.Count(g => specialtiesWithSmallDay.Contains(g.Key)) + statusGroups.Count(g => statusesWithSmallDay.Contains(g.Key));
        // With a group hidden for a small day, the total minus the shown groups would give that group's range count.
        if (anySmallDay || hiddenForSmallDays > 0)
            totals = null;
        specialtyGroups = specialtyGroups.Where(g => !specialtiesWithSmallDay.Contains(g.Key)).ToList();
        statusGroups = statusGroups.Where(g => !statusesWithSmallDay.Contains(g.Key)).ToList();

        // Complementary suppression (V-15): every partition of a published total (booking types, statuses, specialties,
        // days, completed visits per specialty or day) hides at least two cells or none, so no hidden cell can be computed
        // by subtracting the visible ones from the total; the specialty and day splits by booking type are protected
        // against their row and column totals as well.
        var typePatients = new Dictionary<string, int>();
        if (totals is { Online: > 0 })
            typePatients[online] = totals.OnlinePatients;
        if (totals is { WalkIn: > 0 })
            typePatients[walkIn] = totals.WalkInPatients;
        var hiddenTypes = SmallCellSuppression.OneDimension(typePatients, totalPatients, k);

        var hiddenStatuses = SmallCellSuppression.OneDimension(statusGroups.ToDictionary(g => g.Key.ToString(), g => g.Patients), totalPatients, k);

        (HashSet<string> Rows, HashSet<(string Row, string Column)> Types, HashSet<string> Completed) Partition<TKey>(
            IEnumerable<(TKey Key, int Patients, int Online, int OnlinePatients, int WalkIn, int WalkInPatients, int Completed, int CompletedPatients)> groups)
            where TKey : notnull
        {
            var list = groups.ToList();
            var rowPatients = list.ToDictionary(g => g.Key.ToString()!, g => g.Patients);
            var cells = new Dictionary<(string, string), int>();
            foreach (var g in list)
            {
                if (g.Online > 0)
                    cells[(g.Key.ToString()!, online)] = g.OnlinePatients;
                if (g.WalkIn > 0)
                    cells[(g.Key.ToString()!, walkIn)] = g.WalkInPatients;
            }

            var completed = list.Where(g => g.Completed > 0).ToDictionary(g => g.Key.ToString()!, g => g.CompletedPatients);
            return (
                SmallCellSuppression.OneDimension(rowPatients, totalPatients, k),
                SmallCellSuppression.TwoDimensions(cells, rowPatients, typePatients, totalPatients, k),
                SmallCellSuppression.OneDimension(completed, totals?.CompletedPatients ?? 0, k));
        }

        var specialty = Partition(specialtyGroups.Select(g => (g.Key, g.Patients, g.Online, g.OnlinePatients, g.WalkIn, g.WalkInPatients, g.Completed, g.CompletedPatients)));
        var day = Partition(dayGroups.Select(g => (Key: new DateOnly(g.Year, g.Month, g.Day), g.Patients, g.Online, g.OnlinePatients, g.WalkIn, g.WalkInPatients, g.Completed, g.CompletedPatients)));

        static int? Shown(int count, bool hidden) => hidden || count == 0 ? null : count;

        var shownSpecialties = specialtyGroups.Where(g => !specialty.Rows.Contains(g.Key)).ToList();
        var shownStatuses = statusGroups.Where(g => !hiddenStatuses.Contains(g.Key.ToString())).ToList();
        var shownDays = dayGroups.Where(g => !day.Rows.Contains(new DateOnly(g.Year, g.Month, g.Day).ToString())).ToList();
        var suppressed = hiddenForSmallDays + specialtyGroups.Count - shownSpecialties.Count
                         + statusGroups.Count - shownStatuses.Count
                         + dayGroups.Count - shownDays.Count;

        var bySpecialty = shownSpecialties
            .Select(g => new SpecialtyAnalyticsItem(
                g.Key,
                g.Bookings,
                Shown(g.Completed, specialty.Completed.Contains(g.Key)),
                Shown(g.Online, specialty.Types.Contains((g.Key, online))),
                Shown(g.WalkIn, specialty.Types.Contains((g.Key, walkIn)))))
            .OrderByDescending(x => x.BookingsCount)
            .ToList();

        var byStatus = shownStatuses
            .Select(g => new StatusAnalyticsItem(g.Key.ToString(), g.Bookings))
            .OrderByDescending(x => x.Count)
            .ToList();

        var dailyTrends = shownDays
            .Select(g =>
            {
                var date = new DateOnly(g.Year, g.Month, g.Day);
                var key = date.ToString();
                return new DailyTrendAnalyticsItem(
                    date,
                    g.Bookings,
                    Shown(g.Completed, day.Completed.Contains(key)),
                    Shown(g.Online, day.Types.Contains((key, online))),
                    Shown(g.WalkIn, day.Types.Contains((key, walkIn))));
            })
            .OrderBy(x => x.Date)
            .ToList();

        List<DiagnosisAnalyticsItem> byDiagnosis = [];
        if (guard.IsDoctor)
        {
            var bookingIds = bookings.Select(b => b.Id);
            var diagnosisGroups = await db.ClinicalVisits
                .AsNoTracking()
                .Where(v => !v.IsDeleted && v.IsCompleted && v.DiagnosisCode != null && bookingIds.Contains(v.BookingId))
                .GroupBy(v => v.DiagnosisCode!)
                .Select(g => new { Code = g.Key, Visits = g.Count(), Patients = g.Select(v => v.PatientId).Distinct().Count() })
                .ToListAsync(ct);

            // Same differencing rule per diagnosis and booking day; any such hidden code hides the whole list, whose
            // percentages would otherwise reveal it.
            var anyDiagnosisSmallDay = (await db.ClinicalVisits
                .AsNoTracking()
                .Where(v => !v.IsDeleted && v.IsCompleted && v.DiagnosisCode != null)
                .Join(bookings, v => v.BookingId, b => b.Id, (v, b) => new { v.DiagnosisCode, v.PatientId, b.ScheduledStartUtc.Year, b.ScheduledStartUtc.Month, b.ScheduledStartUtc.Day })
                .GroupBy(x => new { x.DiagnosisCode, x.Year, x.Month, x.Day })
                .Select(g => g.Select(x => x.PatientId).Distinct().Count())
                .ToListAsync(ct))
                .Any(patients => patients < k);
            if (anyDiagnosisSmallDay)
            {
                suppressed += diagnosisGroups.Count;
                diagnosisGroups = [];
            }

            // Diagnoses partition the completed visits, so the same complementary suppression applies against that total.
            var hiddenDiagnoses = SmallCellSuppression.OneDimension(
                diagnosisGroups.ToDictionary(g => g.Code, g => g.Patients), totals?.CompletedPatients ?? 0, k);
            var shown = diagnosisGroups.Where(g => !hiddenDiagnoses.Contains(g.Code)).ToList();
            suppressed += diagnosisGroups.Count - shown.Count;
            // Percentages over the shown groups only: a denominator that includes hidden groups would reveal their sum (V-15).
            var shownVisits = shown.Sum(g => g.Visits);
            byDiagnosis = shown
                .Select(g => new DiagnosisAnalyticsItem(g.Code, g.Visits, Math.Round(g.Visits * 100m / shownVisits, 2)))
                .OrderByDescending(x => x.Count)
                .Take(25)
                .ToList();
        }

        int? Total(int count, int patients) => count > 0 && patients >= k ? count : null;
        int? Status(BookingStatus status)
            => statusGroups.FirstOrDefault(g => g.Key == status) is { } g && !hiddenStatuses.Contains(status.ToString()) ? g.Bookings : null;

        return Results.Ok(new ResearchAnalyticsResponse(
            fromUtc,
            toUtc,
            k,
            totals is null ? null : Total(totals.Bookings, totals.Patients),
            totals is null || hiddenTypes.Contains(online) ? null : Total(totals.Online, totals.OnlinePatients),
            totals is null || hiddenTypes.Contains(walkIn) ? null : Total(totals.WalkIn, totals.WalkInPatients),
            totals is null ? null : Total(totals.Completed, totals.CompletedPatients),
            Status(BookingStatus.Cancelled),
            Status(BookingStatus.NoShow),
            bySpecialty,
            byDiagnosis,
            byStatus,
            dailyTrends,
            suppressed));
    }

    private static async Task<(IResult? Error, VisitPrescription? Prescription)> LoadAuthorizedVisitPrescriptionAsync(
        Guid visitId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return (Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized), null);

        var visit = await db.ClinicalVisits.AsNoTracking().FirstOrDefaultAsync(v => v.Id == visitId && !v.IsDeleted, ct);
        if (visit is null || !await guard.OwnsCenterAsync(visit.HospitalCenterId, ct))
            return (Results.NotFound(ErrorResponse.NotFound("Clinical visit could not be found.", code: "VISIT_NOT_FOUND", traceId: httpContext.TraceIdentifier)), null);

        if (visit.DoctorUserId != currentUser.UserId.Value)
            return (HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to modify this visit prescription."), null);

        var prescription = await db.VisitPrescriptions
            .FirstOrDefaultAsync(p => p.ClinicalVisitId == visit.Id && !p.IsDeleted, ct);

        if (prescription is null)
            return (Results.NotFound(ErrorResponse.NotFound("Prescription could not be found for this visit.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier)), null);

        return (null, prescription);
    }

    // The changed item list goes to Core in the same transaction, so the clinical summary and consultant brief never keep
    // a medication the doctor removed or changed.
    private static async Task PublishPrescriptionChangedAsync(HospitalBookingsDbContext db, VisitPrescription prescription, CancellationToken ct)
    {
        var items = await db.VisitPrescriptionItems
            .AsNoTracking()
            .Where(i => i.VisitPrescriptionId == prescription.Id && !i.IsDeleted)
            .OrderBy(i => i.CreatedAt)
            .ToListAsync(ct);

        var tenantId = await db.ClinicalVisits.AsNoTracking()
            .Where(v => v.Id == prescription.ClinicalVisitId)
            .Join(db.HospitalCenters.IgnoreQueryFilters().AsNoTracking(), v => v.HospitalCenterId, h => h.Id, (v, h) => (Guid?)h.TenantId)
            .FirstOrDefaultAsync(ct);

        prescription.MarkItemsChanged();
        db.AddIntegrationEvent(new HospitalPrescriptionChangedIntegrationEvent(
            prescription.ClinicalVisitId,
            prescription.PatientId,
            prescription.PrescriptionNumber,
            JsonSerializer.Serialize(items.Select(MapPrescriptionItem).ToList()),
            DateTimeOffset.UtcNow,
            tenantId));
        await db.SaveChangesAsync(ct);
    }

    private static string SnapshotItem(VisitPrescriptionItem item)
        => JsonSerializer.Serialize(new
        {
            item.VisitPrescriptionId,
            item.MedicationName,
            item.Dosage,
            item.Frequency,
            item.Duration,
            item.Instructions
        });

    private static Task LogPrescriptionItemChangeAsync(
        IAuditLogService auditLogService,
        ICurrentUserService currentUser,
        VisitPrescriptionItem item,
        string actionType,
        string? oldValuesJson,
        string? newValuesJson,
        CancellationToken ct)
        => auditLogService.LogAsync(
            currentUser.UserId,
            currentUser.TenantId,
            ModuleNames.HospitalBookings,
            "VisitPrescriptionItem",
            item.Id.ToString(),
            actionType,
            oldValuesJson,
            newValuesJson,
            null,
            ct);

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
        prescription,
        v.DiagnosisCode);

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
