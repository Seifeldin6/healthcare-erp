using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Printing;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Modules.HospitalBookings.Endpoints;

// Printable documents of a booking (queue ticket, payment receipt). Each is available as structured JSON for client-side
// rendering (including a thermal layout) and as a server-rendered PDF, with identical access rules. Both carry the
// tenant's letterhead (Core TenantBranding); the JSON also carries a short-lived logo link.
public static class DocumentEndpoints
{
    public static IEndpointRouteBuilder MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings/bookings");

        group.MapGet("/{id:guid}/queue-ticket", GetQueueTicket)
            .RequireAuthorization(Policies.HospitalTicketRead)
            .WithName("GetHospitalQueueTicket")
            .WithSummary("Queue ticket as structured JSON with a thermal layout (columns query, 24 to 64).")
            .WithErrorCodes("BOOKING_NOT_FOUND")
            .Produces<PrintableDocument>(StatusCodes.Status200OK);

        group.MapGet("/{id:guid}/queue-ticket.pdf", GetQueueTicketPdf)
            .RequireAuthorization(Policies.HospitalTicketRead)
            .WithName("GetHospitalQueueTicketPdf")
            .WithSummary("Queue ticket as a server-rendered PDF.")
            .WithErrorCodes("BOOKING_NOT_FOUND")
            .Produces<byte[]>(StatusCodes.Status200OK, "application/pdf");

        group.MapGet("/{id:guid}/receipt", GetReceipt)
            .RequireAuthorization(Policies.HospitalReceiptRead)
            .WithName("GetHospitalBookingReceipt")
            .WithSummary("Payment receipt as structured JSON with a thermal layout (columns query, 24 to 64). The document number is the branch's sequential receipt number.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "RECEIPT_NOT_AVAILABLE")
            .Produces<PrintableDocument>(StatusCodes.Status200OK);

        group.MapGet("/{id:guid}/receipt.pdf", GetReceiptPdf)
            .RequireAuthorization(Policies.HospitalReceiptRead)
            .WithName("GetHospitalBookingReceiptPdf")
            .WithSummary("Payment receipt as a server-rendered PDF.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "RECEIPT_NOT_AVAILABLE")
            .Produces<byte[]>(StatusCodes.Status200OK, "application/pdf");

        return app;
    }

    private sealed record DocumentContext(
        ICurrentUserService CurrentUser,
        HospitalAccessGuard Guard,
        HospitalBookingsDbContext Db,
        IUserLookupService UserLookup,
        ITenantBrandingReader Branding,
        HttpContext HttpContext);

    private static async Task<IResult> GetQueueTicket(
        Guid id, int? columns, ICurrentUserService currentUser, HospitalAccessGuard guard, HospitalBookingsDbContext db,
        IUserLookupService userLookup, ITenantBrandingReader branding, HttpContext httpContext, CancellationToken ct)
    {
        var (error, document) = await BuildTicketAsync(id, columns, new DocumentContext(currentUser, guard, db, userLookup, branding, httpContext), includeLogoLink: true, ct);
        return error ?? Results.Ok(document);
    }

    private static async Task<IResult> GetQueueTicketPdf(
        Guid id, ICurrentUserService currentUser, HospitalAccessGuard guard, HospitalBookingsDbContext db,
        IUserLookupService userLookup, ITenantBrandingReader branding, HttpContext httpContext, CancellationToken ct)
    {
        var (error, document) = await BuildTicketAsync(id, null, new DocumentContext(currentUser, guard, db, userLookup, branding, httpContext), includeLogoLink: false, ct);
        return error ?? Results.File(SimplePdfWriter.Render(document!), SimplePdfWriter.ContentType, $"queue-ticket-{document!.DocumentNumber}.pdf");
    }

    private static async Task<IResult> GetReceipt(
        Guid id, int? columns, ICurrentUserService currentUser, HospitalAccessGuard guard, HospitalBookingsDbContext db,
        IUserLookupService userLookup, ITenantBrandingReader branding, HttpContext httpContext, CancellationToken ct)
    {
        var (error, document) = await BuildReceiptAsync(id, columns, new DocumentContext(currentUser, guard, db, userLookup, branding, httpContext), includeLogoLink: true, ct);
        return error ?? Results.Ok(document);
    }

    private static async Task<IResult> GetReceiptPdf(
        Guid id, ICurrentUserService currentUser, HospitalAccessGuard guard, HospitalBookingsDbContext db,
        IUserLookupService userLookup, ITenantBrandingReader branding, HttpContext httpContext, CancellationToken ct)
    {
        var (error, document) = await BuildReceiptAsync(id, null, new DocumentContext(currentUser, guard, db, userLookup, branding, httpContext), includeLogoLink: false, ct);
        return error ?? Results.File(SimplePdfWriter.Render(document!), SimplePdfWriter.ContentType, $"receipt-{document!.DocumentNumber}.pdf");
    }

    private static async Task<(IResult? Error, PrintableDocument? Document)> BuildTicketAsync(
        Guid id, int? columns, DocumentContext context, bool includeLogoLink, CancellationToken ct)
    {
        var (error, booking) = await LoadAccessibleBookingAsync(id, context, ct);
        if (error is not null)
            return (error, null);

        var (hospital, department) = await LoadPlaceAsync(booking!, context.Db, ct);
        var patientNames = await context.UserLookup.GetPatientNamesByIdsAsync([booking!.PatientId], ct);

        var sections = new List<PrintSection>
        {
            new(null,
            [
                new PrintField("Queue number", booking.QueueNumber.ToString()),
                new PrintField("Patient", patientNames.GetValueOrDefault(booking.PatientId) ?? string.Empty),
                new PrintField("Doctor", $"{booking.DoctorName} - {booking.Specialty}"),
                new PrintField("Department", department?.Name + (string.IsNullOrWhiteSpace(department?.RoomNumber) ? string.Empty : $" (room {department.RoomNumber})")),
                new PrintField("Scheduled", booking.ScheduledStartUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'"))
            ])
        };

        var letterhead = await LetterheadAsync(context.Branding, hospital, includeLogoLink, ct);
        var document = PrintableDocumentBuilder.Create(
            "QueueTicket", booking.BookingNumber, "Queue ticket", DateTimeOffset.UtcNow,
            letterhead.Name, letterhead.Address, letterhead.Phone, sections,
            letterhead.Footer ?? "Please keep this ticket until you are called.", PrintableDocumentBuilder.ClampColumns(columns), letterhead.Details);
        return (null, document);
    }

    private static async Task<(IResult? Error, PrintableDocument? Document)> BuildReceiptAsync(
        Guid id, int? columns, DocumentContext context, bool includeLogoLink, CancellationToken ct)
    {
        var (error, booking) = await LoadAccessibleBookingAsync(id, context, ct);
        if (error is not null)
            return (error, null);

        // A receipt exists only for money actually received.
        if (booking!.PaymentStatus == BookingPaymentStatus.Pending || booking.PaidAtUtc is null)
            return (Results.Conflict(ErrorResponse.Conflict("The booking has no completed payment, so no receipt exists.", code: "RECEIPT_NOT_AVAILABLE", traceId: context.HttpContext.TraceIdentifier)), null);

        var (hospital, _) = await LoadPlaceAsync(booking, context.Db, ct);
        var patientNames = await context.UserLookup.GetPatientNamesByIdsAsync([booking.PatientId], ct);

        var fields = new List<PrintField>();
        if (booking.ReceiptNumber is not null)
            fields.Add(new PrintField("Receipt no", booking.ReceiptNumber));
        if (booking.ProvisionalReceiptReference is not null)
            fields.Add(new PrintField("Provisional ref", booking.ProvisionalReceiptReference));
        fields.Add(new PrintField("Branch", hospital?.Name ?? string.Empty));
        fields.Add(new PrintField("Booking", booking.BookingNumber));
        fields.Add(new PrintField("Patient", patientNames.GetValueOrDefault(booking.PatientId) ?? string.Empty));
        fields.Add(new PrintField("Service", booking.IsFreeFollowUp ? $"Follow-up examination (free) - {booking.DoctorName}" : $"Examination - {booking.DoctorName}"));
        fields.Add(new PrintField("Payment method", booking.PaymentMethod.ToString()));
        fields.Add(new PrintField("Payment status", booking.PaymentStatus.ToString()));
        fields.Add(new PrintField("Paid at", booking.PaidAtUtc.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'")));

        var sections = new List<PrintSection>
        {
            new(null, fields),
            new("Total", [new PrintField("Amount paid", $"{booking.PaidAmount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} {booking.Currency}")])
        };

        // Receipts issued before sequential numbering keep the booking number as their document number.
        var letterhead = await LetterheadAsync(context.Branding, hospital, includeLogoLink, ct);
        var document = PrintableDocumentBuilder.Create(
            "Receipt", booking.ReceiptNumber ?? booking.BookingNumber, "Payment receipt", booking.PaidAtUtc.Value,
            letterhead.Name, letterhead.Address, letterhead.Phone, sections,
            letterhead.Footer ?? "Thank you.", PrintableDocumentBuilder.ClampColumns(columns), letterhead.Details);
        return (null, document);
    }

    private sealed record LetterheadParts(string Name, string? Address, string? Phone, string? Footer, PrintLetterhead? Details);

    // A tenant that set a letterhead is named by it, with the branch's own address and phone where the letterhead leaves
    // them empty; without one the branch prints as before.
    private static async Task<LetterheadParts> LetterheadAsync(ITenantBrandingReader branding, HospitalCenter? hospital, bool includeLogoLink, CancellationToken ct)
    {
        var letterhead = hospital is null ? null : await branding.GetLetterheadAsync(hospital.TenantId, includeLogoLink, ct);
        if (letterhead is not { IsConfigured: true })
            return new LetterheadParts(hospital?.Name ?? string.Empty, hospital?.Address, hospital?.Phone, null, null);

        return new LetterheadParts(
            letterhead.DisplayName,
            letterhead.Address ?? hospital!.Address,
            letterhead.Phone ?? hospital!.Phone,
            letterhead.FooterText,
            new PrintLetterhead(
                letterhead.LegalName,
                letterhead.Email,
                letterhead.TaxRegistrationNumber,
                letterhead.CommercialRegistrationNumber,
                letterhead.LogoFileId,
                letterhead.LogoUrl,
                letterhead.LogoUrlExpiresAtUtc));
    }

    // Patients see only their own bookings (403 otherwise); staff only bookings of their own tenant's centers, and a
    // booking of another tenant looks like a missing one. SuperAdmin is excluded by the endpoint policies.
    private static async Task<(IResult? Error, HospitalBooking? Booking)> LoadAccessibleBookingAsync(Guid id, DocumentContext context, CancellationToken ct)
    {
        var (currentUser, guard, db, _, _, httpContext) = context;
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return (Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized), null);

        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return (HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND"), null);

        if (guard.IsPatient)
        {
            // The patient, or the guardian of a dependent (audited), prints the ticket or receipt.
            var patientActor = httpContext.RequestServices.GetRequiredService<PatientActor>();
            if (!await patientActor.CanActForAsync(booking.PatientId, ct))
                return (HospitalAccessGuard.Forbidden(httpContext), null);
            await patientActor.AuditIfDependentAsync(booking.PatientId, null, DependentAuditActions.ReadDependentRecord, nameof(HospitalBooking), booking.Id.ToString(),
                new { Read = "Document" }, ct);
        }
        else if (!await guard.OwnsCenterAsync(booking.HospitalCenterId, ct))
        {
            return (HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND"), null);
        }

        return (null, booking);
    }

    private static async Task<(HospitalCenter? Hospital, Department? Department)> LoadPlaceAsync(HospitalBooking booking, HospitalBookingsDbContext db, CancellationToken ct)
    {
        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == booking.HospitalCenterId, ct);
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == booking.DepartmentId, ct);
        return (hospital, department);
    }
}
