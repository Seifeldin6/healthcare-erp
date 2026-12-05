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

public static class BookingEndpoints
{
    public static IEndpointRouteBuilder MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings");

        group.MapPost("/bookings/online", CreateOnlineBooking)
            .RequireAuthorization("PatientOnly")
            .WithName("CreateOnlineHospitalBooking")
            .Produces<BookingResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/walk-in", CreateWalkInBooking)
            .RequireAuthorization("HospitalFrontDesk")
            .WithName("CreateWalkInHospitalBooking")
            .Produces<BookingResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/bookings", GetBookings)
            .RequireAuthorization()
            .WithName("GetHospitalBookings")
            .Produces<PagedResult<BookingResponse>>(StatusCodes.Status200OK);

        group.MapGet("/bookings/{id:guid}", GetBookingById)
            .RequireAuthorization()
            .WithName("GetHospitalBookingById")
            .Produces<BookingDetailResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/bookings/{id:guid}/check-in", CheckInBooking)
            .RequireAuthorization("HospitalFrontDesk")
            .WithName("CheckInHospitalBooking")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/{id:guid}/no-show", MarkNoShow)
            .RequireAuthorization("HospitalFrontDesk")
            .WithName("MarkHospitalBookingNoShow")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/{id:guid}/cancel", CancelBooking)
            .RequireAuthorization()
            .WithName("CancelHospitalBooking")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/{id:guid}/reschedule", RescheduleBooking)
            .RequireAuthorization("HospitalFrontDesk")
            .WithName("RescheduleHospitalBooking")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/swap", SwapBookings)
            .RequireAuthorization("HospitalFrontDesk")
            .WithName("SwapHospitalBookings")
            .Produces<IReadOnlyList<BookingResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/notifications/me", GetMyNotifications)
            .RequireAuthorization("PatientOnly")
            .WithName("GetMyHospitalBookingNotifications")
            .Produces<PagedResult<BookingNotificationResponse>>(StatusCodes.Status200OK);

        return app;
    }

    private static async Task<IResult> CreateOnlineBooking(
        CreateOnlineBookingRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        ISubscriptionStatusChecker subscriptionChecker,
        IPaymentGateway paymentGateway,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null || !currentUser.PatientId.HasValue)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var patientId = currentUser.PatientId.Value;
        var now = DateTimeOffset.UtcNow;

        var slot = await db.ScheduleSlots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.ScheduleSlotId && !s.IsDeleted, ct);

        if (slot is null)
            return Results.NotFound(ErrorResponse.NotFound("Schedule slot could not be found.", code: "SLOT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var canClaimSlot = slot.StartAtUtc > now &&
                           (slot.Status == HospitalSlotStatus.Available ||
                            (slot.Status == HospitalSlotStatus.Held &&
                             slot.HeldByPatientId == patientId &&
                             slot.HeldUntilUtc > now));

        if (!canClaimSlot)
            return Results.Conflict(ErrorResponse.Conflict("The selected schedule slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters
            .AsNoTracking()
            .FirstOrDefaultAsync(h => h.Id == slot.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (hospital.TenantId.HasValue &&
            !await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId.Value, ct))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        }

        var pendingBooking = await db.Bookings
            .FirstOrDefaultAsync(b => b.ScheduleSlotId == slot.Id &&
                                      b.PatientId == patientId &&
                                      b.Status == BookingStatus.PendingPayment &&
                                      !b.IsDeleted, ct);

        HospitalBooking booking;
        if (pendingBooking is not null)
        {
            booking = pendingBooking;
        }
        else
        {
            var queueNumber = await GetNextQueueNumberAsync(db, slot.HospitalCenterId, slot.DepartmentId, slot.StartAtUtc, ct);
            booking = HospitalBooking.Create(
                GenerateBookingNumber(),
                slot.HospitalCenterId,
                slot.DepartmentId,
                slot.Id,
                patientId,
                slot.DoctorUserId,
                slot.DoctorName,
                slot.Specialty,
                BookingType.Online,
                request.Priority,
                BookingPaymentMethod.OnlineGateway,
                slot.ConsultationFee,
                request.Currency,
                slot.StartAtUtc,
                slot.EndAtUtc,
                queueNumber,
                request.ReferralSourceType,
                request.ReferralReferenceId,
                request.ReferralNotes);
        }

        var transactionId = await paymentGateway.CreatePaymentIntentAsync(
            slot.ConsultationFee, request.Currency, $"Hospital Booking {slot.Id}", ct);
        await paymentGateway.ConfirmPaymentAsync(transactionId, ct);

        var paymentId = Guid.NewGuid();
        var paidAtUtc = DateTimeOffset.UtcNow;

        await publisher.Publish(new HospitalBookingPaidIntegrationEvent(
            booking.Id,
            patientId,
            hospital.TenantId,
            slot.ConsultationFee,
            request.Currency,
            transactionId,
            paidAtUtc,
            paymentId), ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var claimed = await db.ScheduleSlots
            .Where(s => s.Id == slot.Id &&
                        s.StartAtUtc > now &&
                        !s.IsDeleted &&
                        (s.Status == HospitalSlotStatus.Available ||
                         (s.Status == HospitalSlotStatus.Held &&
                          s.HeldByPatientId == patientId &&
                          s.HeldUntilUtc > now)))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.Status, HospitalSlotStatus.Booked)
                .SetProperty(s => s.HeldUntilUtc, (DateTimeOffset?)null)
                .SetProperty(s => s.HeldByPatientId, (Guid?)null), ct);

        if (claimed == 0)
        {
            await tx.RollbackAsync(ct);
            const string failureReason = "Schedule slot was claimed or hold expired before booking confirmation.";
            await publisher.Publish(new PaymentConfirmationFailedIntegrationEvent(
                paymentId,
                "HospitalBookings",
                booking.Id,
                failureReason,
                DateTimeOffset.UtcNow), ct);
            return Results.Conflict(ErrorResponse.Conflict(failureReason, code: "PAYMENT_REQUIRES_MANUAL_REVIEW", traceId: httpContext.TraceIdentifier));
        }

        if (pendingBooking is not null)
            pendingBooking.ConfirmOnlinePayment(slot.ConsultationFee, request.Currency);
        else
            db.Bookings.Add(booking);

        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Created,
            currentUser.UserId.Value,
            currentUser.Role ?? "Patient",
            newSlotId: slot.Id,
            newStartUtc: slot.StartAtUtc,
            notes: "Online booking paid and confirmed."));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Created($"/api/hospital-bookings/bookings/{booking.Id}", enriched[0]);
    }

    private static async Task<IResult> CreateWalkInBooking(
        CreateWalkInBookingRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        ISubscriptionStatusChecker subscriptionChecker,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        if (request.PaymentMethod is not (BookingPaymentMethod.Cash or BookingPaymentMethod.Card or BookingPaymentMethod.POS))
            return Results.BadRequest(ErrorResponse.BadRequest("Walk-in payment method must be Cash, Card, or POS.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var patientNames = await userLookup.GetPatientNamesByIdsAsync([request.PatientId], ct);
        if (!patientNames.ContainsKey(request.PatientId))
            return Results.NotFound(ErrorResponse.NotFound("Patient profile could not be found.", code: "PATIENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        HospitalBooking booking;

        if (request.ScheduleSlotId.HasValue)
        {
            var slot = await db.ScheduleSlots
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.ScheduleSlotId.Value && !s.IsDeleted, ct);

            if (slot is null)
                return Results.NotFound(ErrorResponse.NotFound("Schedule slot could not be found.", code: "SLOT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            var slotHospital = await db.HospitalCenters
                .AsNoTracking()
                .FirstOrDefaultAsync(h => h.Id == slot.HospitalCenterId && !h.IsDeleted, ct);
            if (slotHospital is null)
                return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            if (slotHospital.TenantId.HasValue &&
                !await subscriptionChecker.IsTenantSubscriptionActiveAsync(slotHospital.TenantId.Value, ct))
            {
                return Results.Json(
                    ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var hasOnlinePaidBooking = await db.Bookings
                .AsNoTracking()
                .AnyAsync(b => b.ScheduleSlotId == slot.Id &&
                               !b.IsDeleted &&
                               b.BookingType == BookingType.Online &&
                               b.PaymentStatus == BookingPaymentStatus.Paid &&
                               b.Status != BookingStatus.Cancelled &&
                               b.Status != BookingStatus.NoShow, ct);

            if (hasOnlinePaidBooking)
                return Results.Conflict(ErrorResponse.Conflict("This slot is reserved by a confirmed and paid online booking and cannot be displaced.", code: "ONLINE_PAID_SLOT_PROTECTED", traceId: httpContext.TraceIdentifier));

            if (slot.Status != HospitalSlotStatus.Available)
                return Results.Conflict(ErrorResponse.Conflict("The selected schedule slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

            await using var tx = await db.Database.BeginTransactionAsync(ct);

            var claimed = await db.ScheduleSlots
                .Where(s => s.Id == slot.Id &&
                            s.Status == HospitalSlotStatus.Available &&
                            !s.IsDeleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Status, HospitalSlotStatus.Booked), ct);

            if (claimed == 0)
            {
                await tx.RollbackAsync(ct);
                return Results.Conflict(ErrorResponse.Conflict("The selected schedule slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));
            }

            var queueNumber = await GetNextQueueNumberAsync(db, slot.HospitalCenterId, slot.DepartmentId, slot.StartAtUtc, ct);
            booking = HospitalBooking.Create(
                GenerateBookingNumber(),
                slot.HospitalCenterId,
                slot.DepartmentId,
                slot.Id,
                request.PatientId,
                slot.DoctorUserId,
                slot.DoctorName,
                slot.Specialty,
                BookingType.WalkIn,
                request.Priority,
                request.PaymentMethod,
                request.Fee ?? slot.ConsultationFee,
                request.Currency,
                slot.StartAtUtc,
                slot.EndAtUtc,
                queueNumber,
                request.ReferralSourceType,
                request.ReferralReferenceId,
                request.ReferralNotes);

            db.Bookings.Add(booking);
            db.BookingHistories.Add(BookingHistory.Create(
                booking.Id,
                BookingHistoryAction.Created,
                currentUser.UserId.Value,
                currentUser.Role ?? "Reception",
                newSlotId: slot.Id,
                newStartUtc: slot.StartAtUtc,
                notes: $"Walk-in booking recorded with {request.PaymentMethod} payment."));

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        else
        {
            if (!request.HospitalCenterId.HasValue ||
                !request.DepartmentId.HasValue ||
                !request.DoctorUserId.HasValue ||
                !request.ScheduledStartUtc.HasValue ||
                !request.ScheduledEndUtc.HasValue ||
                request.ScheduledStartUtc.Value >= request.ScheduledEndUtc.Value)
            {
                return Results.BadRequest(ErrorResponse.BadRequest("HospitalCenterId, DepartmentId, DoctorUserId, and valid ScheduledStartUtc/ScheduledEndUtc are required when ScheduleSlotId is omitted.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));
            }

            var hospital = await db.HospitalCenters
                .AsNoTracking()
                .FirstOrDefaultAsync(h => h.Id == request.HospitalCenterId.Value && !h.IsDeleted, ct);
            if (hospital is null)
                return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            if (hospital.TenantId.HasValue &&
                !await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId.Value, ct))
            {
                return Results.Json(
                    ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var department = await db.Departments
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == request.DepartmentId.Value &&
                                          d.HospitalCenterId == request.HospitalCenterId.Value &&
                                          !d.IsDeleted, ct);

            if (department is null)
                return Results.NotFound(ErrorResponse.NotFound("Department could not be found in the specified hospital.", code: "DEPARTMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            var reqStart = request.ScheduledStartUtc.Value.ToUniversalTime();
            var reqEnd = request.ScheduledEndUtc.Value.ToUniversalTime();

            var overlappingBookings = await db.Bookings
                .AsNoTracking()
                .Where(b => b.DoctorUserId == request.DoctorUserId.Value &&
                            !b.IsDeleted &&
                            b.Status != BookingStatus.Cancelled &&
                            b.Status != BookingStatus.NoShow &&
                            b.ScheduledStartUtc < reqEnd &&
                            b.ScheduledEndUtc > reqStart)
                .Select(b => new { b.BookingType, b.PaymentStatus })
                .ToListAsync(ct);

            if (overlappingBookings.Any(b => b.BookingType == BookingType.Online && b.PaymentStatus == BookingPaymentStatus.Paid))
                return Results.Conflict(ErrorResponse.Conflict("This time overlaps a confirmed and paid online booking and cannot be displaced.", code: "ONLINE_PAID_SLOT_PROTECTED", traceId: httpContext.TraceIdentifier));

            if (overlappingBookings.Count > 0)
                return Results.Conflict(ErrorResponse.Conflict("The selected time window overlaps an existing booking.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

            var queueNumber = await GetNextQueueNumberAsync(db, request.HospitalCenterId.Value, department.Id, reqStart, ct);
            booking = HospitalBooking.Create(
                GenerateBookingNumber(),
                request.HospitalCenterId.Value,
                department.Id,
                null,
                request.PatientId,
                request.DoctorUserId.Value,
                string.IsNullOrWhiteSpace(request.DoctorName) ? "Attending Doctor" : request.DoctorName.Trim(),
                string.IsNullOrWhiteSpace(request.Specialty) ? department.Specialty : request.Specialty.Trim(),
                BookingType.WalkIn,
                request.Priority,
                request.PaymentMethod,
                request.Fee ?? 0m,
                request.Currency,
                reqStart,
                reqEnd,
                queueNumber,
                request.ReferralSourceType,
                request.ReferralReferenceId,
                request.ReferralNotes);

            db.Bookings.Add(booking);
            db.BookingHistories.Add(BookingHistory.Create(
                booking.Id,
                BookingHistoryAction.Created,
                currentUser.UserId.Value,
                currentUser.Role ?? "Reception",
                newStartUtc: reqStart,
                notes: $"Walk-in booking recorded at {now:O} with {request.PaymentMethod} payment."));

            await db.SaveChangesAsync(ct);
        }

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Created($"/api/hospital-bookings/bookings/{booking.Id}", enriched[0]);
    }

    private static async Task<IResult> GetBookings(
        [AsParameters] PagedRequest pagedRequest,
        Guid? hospitalCenterId,
        Guid? doctorUserId,
        BookingType? bookingType,
        BookingStatus? status,
        DateTimeOffset? from,
        DateTimeOffset? to,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var query = db.Bookings.AsNoTracking().Where(b => !b.IsDeleted);

        if (string.Equals(currentUser.Role, "Patient", StringComparison.OrdinalIgnoreCase))
        {
            if (!currentUser.PatientId.HasValue)
                return Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));
            query = query.Where(b => b.PatientId == currentUser.PatientId.Value);
        }
        else if (string.Equals(currentUser.Role, "Doctor", StringComparison.OrdinalIgnoreCase) && !doctorUserId.HasValue)
        {
            query = query.Where(b => b.DoctorUserId == currentUser.UserId.Value);
        }

        if (hospitalCenterId.HasValue)
            query = query.Where(b => b.HospitalCenterId == hospitalCenterId.Value);

        if (doctorUserId.HasValue)
            query = query.Where(b => b.DoctorUserId == doctorUserId.Value);

        if (bookingType.HasValue)
            query = query.Where(b => b.BookingType == bookingType.Value);

        if (status.HasValue)
            query = query.Where(b => b.Status == status.Value);

        if (from.HasValue)
            query = query.Where(b => b.ScheduledStartUtc >= from.Value.ToUniversalTime());

        if (to.HasValue)
            query = query.Where(b => b.ScheduledStartUtc <= to.Value.ToUniversalTime());

        query = query
            .OrderBy(b => b.ScheduledStartUtc)
            .ThenByDescending(b => b.Priority)
            .ThenBy(b => b.BookedAtUtc);

        var paged = await query.ToPagedResultAsync(pagedRequest, ct);
        var items = await EnrichBookingsAsync(paged.Items, db, userLookup, ct);

        return Results.Ok(PagedResult<BookingResponse>.Create(items, paged.TotalCount, paged.PageNumber, paged.PageSize));
    }

    private static async Task<IResult> GetBookingById(
        Guid id,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (string.Equals(currentUser.Role, "Patient", StringComparison.OrdinalIgnoreCase) &&
            (!currentUser.PatientId.HasValue || booking.PatientId != currentUser.PatientId.Value))
        {
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        var history = await db.BookingHistories
            .AsNoTracking()
            .Where(h => h.BookingId == booking.Id && !h.IsDeleted)
            .OrderBy(h => h.OccurredAtUtc)
            .Select(h => new BookingHistoryDto(
                h.Id,
                h.ActionType.ToString(),
                h.PerformedByUserId,
                h.PerformedByRole,
                h.PreviousSlotId,
                h.NewSlotId,
                h.PreviousStartUtc,
                h.NewStartUtc,
                h.SwappedWithBookingId,
                h.Notes,
                h.OccurredAtUtc))
            .ToListAsync(ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(new BookingDetailResponse(enriched[0], history));
    }

    private static Task<IResult> CheckInBooking(
        Guid id,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
        => TransitionBookingStatusAsync(id, BookingStatus.CheckedIn, BookingHistoryAction.CheckedIn, null, currentUser, db, userLookup, httpContext, ct);

    private static Task<IResult> MarkNoShow(
        Guid id,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
        => TransitionBookingStatusAsync(id, BookingStatus.NoShow, BookingHistoryAction.NoShow, "Marked as no-show.", currentUser, db, userLookup, httpContext, ct);

    private static async Task<IResult> CancelBooking(
        Guid id,
        CancelBookingRequest? request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var reason = !string.IsNullOrWhiteSpace(request?.CancellationReason)
            ? request.CancellationReason.Trim()
            : request?.Reason?.Trim();

        if (string.IsNullOrWhiteSpace(reason))
            return Results.BadRequest(ErrorResponse.BadRequest("Please provide a cancellation reason.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters
            .AsNoTracking()
            .FirstOrDefaultAsync(h => h.Id == booking.HospitalCenterId && !h.IsDeleted, ct);

        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var isSuperAdmin = string.Equals(currentUser.Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
        var isTenantStaff = (string.Equals(currentUser.Role, "Reception", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(currentUser.Role, "TenantAdmin", StringComparison.OrdinalIgnoreCase)) &&
                            currentUser.TenantId.HasValue &&
                            hospital.TenantId == currentUser.TenantId.Value;
        var isOwningOnlinePatient = string.Equals(currentUser.Role, "Patient", StringComparison.OrdinalIgnoreCase) &&
                                    booking.BookingType == BookingType.Online &&
                                    currentUser.PatientId.HasValue &&
                                    booking.PatientId == currentUser.PatientId.Value;

        if (!isSuperAdmin && !isTenantStaff && !isOwningOnlinePatient)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (booking.Status == BookingStatus.Cancelled)
            return Results.Conflict(ErrorResponse.Conflict("This booking has already been cancelled.", code: "ALREADY_CANCELLED", traceId: httpContext.TraceIdentifier));

        if (booking.Status == BookingStatus.Completed)
            return Results.Conflict(ErrorResponse.Conflict("Completed bookings cannot be cancelled.", code: "CANNOT_CANCEL_COMPLETED", traceId: httpContext.TraceIdentifier));

        if (booking.Status == BookingStatus.NoShow)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot cancel booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var isPatient = string.Equals(currentUser.Role, "Patient", StringComparison.OrdinalIgnoreCase);
        var isRefundEligible = !isPatient || (booking.ScheduledStartUtc - now) >= TimeSpan.FromHours(24);
        var isOnlinePayment = booking.BookingType == BookingType.Online &&
                              booking.PaymentMethod == BookingPaymentMethod.OnlineGateway;
        var wasPaid = booking.PaymentStatus == BookingPaymentStatus.Paid;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        booking.MarkCancelled(reason, currentUser.UserId.Value);

        if (isRefundEligible && wasPaid)
        {
            if (isOnlinePayment)
                booking.MarkRefundPending();
            else
                booking.MarkRefundedAtDesk();
        }

        if (booking.ScheduleSlotId.HasValue)
        {
            await db.ScheduleSlots
                .Where(s => s.Id == booking.ScheduleSlotId.Value &&
                            !s.IsDeleted &&
                            s.StartAtUtc > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Status, HospitalSlotStatus.Available)
                    .SetProperty(s => s.HeldUntilUtc, (DateTimeOffset?)null)
                    .SetProperty(s => s.HeldByPatientId, (Guid?)null), ct);
        }

        db.BookingNotifications.Add(BookingNotification.Create(
            booking.Id,
            booking.PatientId,
            BookingStatus.Cancelled.ToString(),
            $"Booking {booking.BookingNumber} status updated to Cancelled. Reason: {reason}"));

        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Cancelled,
            currentUser.UserId.Value,
            currentUser.Role ?? "Staff",
            notes: reason));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            hospital.TenantId,
            "HospitalBookings",
            "HospitalBooking",
            booking.Id.ToString(),
            "CancelHospitalBooking",
            null,
            JsonSerializer.Serialize(new
            {
                Status = booking.Status.ToString(),
                PaymentStatus = booking.PaymentStatus.ToString(),
                IsOnlinePayment = isOnlinePayment,
                IsRefundEligible = isRefundEligible,
                CancelledByRole = currentUser.Role
            }),
            reason,
            ct);

        await publisher.Publish(new HospitalBookingCancelledIntegrationEvent(
            booking.Id,
            booking.PatientId,
            null,
            isOnlinePayment && wasPaid,
            isRefundEligible,
            currentUser.Role ?? "Staff",
            currentUser.UserId.Value,
            reason,
            now), ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> TransitionBookingStatusAsync(
        Guid bookingId,
        BookingStatus targetStatus,
        BookingHistoryAction action,
        string? notes,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null)
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (booking.Status is BookingStatus.Completed or BookingStatus.Cancelled or BookingStatus.NoShow)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot transition booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        switch (targetStatus)
        {
            case BookingStatus.CheckedIn:
                booking.CheckIn();
                break;
            case BookingStatus.NoShow:
                booking.MarkNoShow();
                break;
            case BookingStatus.Cancelled:
                booking.MarkCancelled();
                break;
        }

        if (targetStatus is BookingStatus.NoShow or BookingStatus.Cancelled)
        {
            if (booking.ScheduleSlotId.HasValue)
            {
                var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == booking.ScheduleSlotId.Value && !s.IsDeleted, ct);
                slot?.Release();
            }

            db.BookingNotifications.Add(BookingNotification.Create(
                booking.Id,
                booking.PatientId,
                targetStatus.ToString(),
                $"Booking {booking.BookingNumber} status updated to {targetStatus}."));
        }

        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            action,
            currentUser.UserId!.Value,
            currentUser.Role ?? "Staff",
            notes: notes));

        await db.SaveChangesAsync(ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> RescheduleBooking(
        Guid id,
        RescheduleBookingRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Results.BadRequest(ErrorResponse.BadRequest("A reschedule reason is required.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == booking.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (string.Equals(currentUser.Role, "Reception", StringComparison.OrdinalIgnoreCase) &&
            !hospital.AllowReceptionRescheduleOrSwap)
        {
            return Results.Json(ErrorResponse.Forbidden("Reception staff are not permitted to reschedule or swap bookings for this hospital.", code: "RECEPTION_PERMISSION_DENIED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        if (booking.Status is not (BookingStatus.Confirmed or BookingStatus.CheckedIn))
            return Results.Conflict(ErrorResponse.Conflict($"Cannot reschedule booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var newSlot = await db.ScheduleSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.NewScheduleSlotId && !s.IsDeleted, ct);
        if (newSlot is null)
            return Results.NotFound(ErrorResponse.NotFound("Target schedule slot could not be found.", code: "SLOT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (newSlot.HospitalCenterId != booking.HospitalCenterId ||
            newSlot.Status != HospitalSlotStatus.Available ||
            newSlot.StartAtUtc <= now)
        {
            return Results.Conflict(ErrorResponse.Conflict("The selected target slot is not available for rescheduling.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));
        }

        var oldSlotId = booking.ScheduleSlotId;
        var oldStart = booking.ScheduledStartUtc;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var claimed = await db.ScheduleSlots
            .Where(s => s.Id == newSlot.Id && s.Status == HospitalSlotStatus.Available && s.StartAtUtc > now && !s.IsDeleted)
            .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Status, HospitalSlotStatus.Booked), ct);

        if (claimed == 0)
        {
            await tx.RollbackAsync(ct);
            return Results.Conflict(ErrorResponse.Conflict("The selected target slot is not available for rescheduling.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));
        }

        if (oldSlotId.HasValue)
        {
            await db.ScheduleSlots
                .Where(s => s.Id == oldSlotId.Value && !s.IsDeleted)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Status, HospitalSlotStatus.Available), ct);
        }

        booking.Reschedule(newSlot.Id, newSlot.StartAtUtc, newSlot.EndAtUtc);

        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Rescheduled,
            currentUser.UserId.Value,
            currentUser.Role ?? "Admin",
            previousSlotId: oldSlotId,
            newSlotId: newSlot.Id,
            previousStartUtc: oldStart,
            newStartUtc: newSlot.StartAtUtc,
            notes: request.Reason.Trim()));

        db.BookingNotifications.Add(BookingNotification.Create(
            booking.Id,
            booking.PatientId,
            "Rescheduled",
            $"Your booking {booking.BookingNumber} has been rescheduled from {oldStart:yyyy-MM-dd HH:mm} UTC to {newSlot.StartAtUtc:yyyy-MM-dd HH:mm} UTC. Reason: {request.Reason.Trim()}"));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await publisher.Publish(new BookingRescheduledIntegrationEvent(
            booking.Id,
            booking.PatientId,
            booking.HospitalCenterId,
            oldStart,
            newSlot.StartAtUtc,
            request.Reason.Trim(),
            DateTimeOffset.UtcNow), ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> SwapBookings(
        SwapBookingsRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        if (request.FirstBookingId == request.SecondBookingId)
            return Results.BadRequest(ErrorResponse.BadRequest("Cannot swap a booking with itself.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Results.BadRequest(ErrorResponse.BadRequest("A swap reason is required.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var first = await db.Bookings.FirstOrDefaultAsync(b => b.Id == request.FirstBookingId && !b.IsDeleted, ct);
        var second = await db.Bookings.FirstOrDefaultAsync(b => b.Id == request.SecondBookingId && !b.IsDeleted, ct);

        if (first is null || second is null)
            return Results.NotFound(ErrorResponse.NotFound("One or both bookings could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (first.HospitalCenterId != second.HospitalCenterId)
            return Results.Conflict(ErrorResponse.Conflict("Both bookings must belong to the same hospital center to be swapped.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == first.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (string.Equals(currentUser.Role, "Reception", StringComparison.OrdinalIgnoreCase) &&
            !hospital.AllowReceptionRescheduleOrSwap)
        {
            return Results.Json(ErrorResponse.Forbidden("Reception staff are not permitted to reschedule or swap bookings for this hospital.", code: "RECEPTION_PERMISSION_DENIED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        if (first.Status is not (BookingStatus.Confirmed or BookingStatus.CheckedIn) ||
            second.Status is not (BookingStatus.Confirmed or BookingStatus.CheckedIn))
        {
            return Results.Conflict(ErrorResponse.Conflict("Only Confirmed or CheckedIn bookings can be swapped.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var firstSlotId = first.ScheduleSlotId;
        var firstStart = first.ScheduledStartUtc;
        var firstEnd = first.ScheduledEndUtc;

        var secondSlotId = second.ScheduleSlotId;
        var secondStart = second.ScheduledStartUtc;
        var secondEnd = second.ScheduledEndUtc;

        first.Reschedule(secondSlotId, secondStart, secondEnd);
        second.Reschedule(firstSlotId, firstStart, firstEnd);

        var reason = request.Reason.Trim();

        db.BookingHistories.AddRange(
            BookingHistory.Create(first.Id, BookingHistoryAction.Swapped, currentUser.UserId.Value, currentUser.Role ?? "Admin", firstSlotId, secondSlotId, firstStart, secondStart, second.Id, reason),
            BookingHistory.Create(second.Id, BookingHistoryAction.Swapped, currentUser.UserId.Value, currentUser.Role ?? "Admin", secondSlotId, firstSlotId, secondStart, firstStart, first.Id, reason));

        db.BookingNotifications.AddRange(
            BookingNotification.Create(first.Id, first.PatientId, "Swapped", $"Your booking {first.BookingNumber} time has been updated to {secondStart:yyyy-MM-dd HH:mm} UTC. Reason: {reason}"),
            BookingNotification.Create(second.Id, second.PatientId, "Swapped", $"Your booking {second.BookingNumber} time has been updated to {firstStart:yyyy-MM-dd HH:mm} UTC. Reason: {reason}"));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await publisher.Publish(new BookingsSwappedIntegrationEvent(
            first.Id,
            first.PatientId,
            second.Id,
            second.PatientId,
            first.HospitalCenterId,
            reason,
            DateTimeOffset.UtcNow), ct);

        var enriched = await EnrichBookingsAsync([first, second], db, userLookup, ct);
        return Results.Ok(enriched);
    }

    private static async Task<IResult> GetMyNotifications(
        [AsParameters] PagedRequest pagedRequest,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || !currentUser.PatientId.HasValue)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var result = await db.BookingNotifications
            .AsNoTracking()
            .Where(n => n.PatientId == currentUser.PatientId.Value && !n.IsDeleted)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Select(n => new BookingNotificationResponse(
                n.Id,
                n.BookingId,
                n.PatientId,
                n.NotificationType,
                n.Message,
                n.IsRead,
                n.CreatedAtUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(result);
    }

    private static async Task<int> GetNextQueueNumberAsync(
        HospitalBookingsDbContext db,
        Guid hospitalId,
        Guid departmentId,
        DateTimeOffset scheduledStartUtc,
        CancellationToken ct)
    {
        var dayStart = new DateTimeOffset(scheduledStartUtc.UtcDateTime.Date, TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);

        var currentCount = await db.Bookings
            .AsNoTracking()
            .CountAsync(b => b.HospitalCenterId == hospitalId &&
                             b.DepartmentId == departmentId &&
                             b.ScheduledStartUtc >= dayStart &&
                             b.ScheduledStartUtc < dayEnd &&
                             !b.IsDeleted, ct);

        return currentCount + 1;
    }

    private static string GenerateBookingNumber()
        => $"HB-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    internal static async Task<IReadOnlyList<BookingResponse>> EnrichBookingsAsync(
        IReadOnlyList<HospitalBooking> bookings,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        CancellationToken ct)
    {
        if (bookings.Count == 0)
            return [];

        var hospitalIds = bookings.Select(b => b.HospitalCenterId).Distinct().ToArray();
        var departmentIds = bookings.Select(b => b.DepartmentId).Distinct().ToArray();
        var patientIds = bookings.Select(b => b.PatientId).Distinct().ToArray();

        var hospitalNames = await db.HospitalCenters
            .AsNoTracking()
            .Where(h => hospitalIds.Contains(h.Id))
            .ToDictionaryAsync(h => h.Id, h => h.Name, ct);

        var departmentNames = await db.Departments
            .AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Name, ct);

        var patientNames = await userLookup.GetPatientNamesByIdsAsync(patientIds, ct);

        return bookings.Select(b => new BookingResponse(
            b.Id,
            b.BookingNumber,
            b.HospitalCenterId,
            hospitalNames.GetValueOrDefault(b.HospitalCenterId) ?? string.Empty,
            b.DepartmentId,
            departmentNames.GetValueOrDefault(b.DepartmentId) ?? string.Empty,
            b.ScheduleSlotId,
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
            b.CancelledAtUtc)).ToList();
    }
}
