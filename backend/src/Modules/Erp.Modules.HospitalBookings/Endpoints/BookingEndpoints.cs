using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Exceptions;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Erp.Modules.HospitalBookings.Endpoints;

public static class BookingEndpoints
{
    public static IEndpointRouteBuilder MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings");

        group.MapPost("/bookings/online", CreateOnlineBooking)
            .RequireAuthorization(Policies.PatientOnly)
            .RequireLegalAcceptance()
            .WithName("CreateOnlineHospitalBooking")
            .WithSummary("Books and pays a slot for the signed-in patient, or for a dependent linked to the patient's account (dependentPatientId).")
            .WithErrorCodes("SLOT_NOT_FOUND", "HOSPITAL_NOT_FOUND", "SUBSCRIPTION_INACTIVE", "MODULE_NOT_ENABLED", "SLOT_UNAVAILABLE", "PAYMENT_GATEWAY_FAILED", "PAYMENT_REQUIRES_MANUAL_REVIEW", "FOLLOW_UP_NOT_ELIGIBLE", PatientBookingLimits.LimitReachedCode, PatientActor.NotLinkedCode, PaymentGatewayGate.UnavailableCode, PatientMergedCode)
            .Produces<BookingResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/walk-in", CreateWalkInBooking)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .WithName("CreateWalkInHospitalBooking")
            .WithErrorCodes("PATIENT_NOT_FOUND", "SLOT_NOT_FOUND", "HOSPITAL_NOT_FOUND", "SUBSCRIPTION_INACTIVE", "DEPARTMENT_NOT_FOUND", "DOCTOR_NOT_FOUND", "ONLINE_PAID_SLOT_PROTECTED", "SLOT_UNAVAILABLE", "FOLLOW_UP_NOT_ELIGIBLE", "DUPLICATE_RESOURCE", PatientMergedCode)
            .Produces<BookingResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/bookings", GetBookings)
            .RequireAuthorization(Policies.HospitalBookingRead)
            .WithName("GetHospitalBookings")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY")
            .Produces<PagedResult<BookingResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/bookings/{id:guid}", GetBookingById)
            .RequireAuthorization(Policies.HospitalBookingRead)
            .WithName("GetHospitalBookingById")
            .WithErrorCodes("BOOKING_NOT_FOUND")
            .Produces<BookingDetailResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        // Writes below finish bookings that already exist, so they stay allowed while the module is read-only.
        group.MapPost("/bookings/{id:guid}/check-in", CheckInBooking)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .AllowWhenModuleReadOnly()
            .WithName("CheckInHospitalBooking")
            .WithErrorCodes("BOOKING_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/{id:guid}/no-show", MarkNoShow)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .AllowWhenModuleReadOnly()
            .WithName("MarkHospitalBookingNoShow")
            .WithErrorCodes("BOOKING_NOT_FOUND", "INVALID_STATUS_TRANSITION", "NO_SHOW_TOO_EARLY")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/{id:guid}/cancel", CancelBooking)
            .RequireAuthorization(Policies.HospitalBookingCancel)
            .AllowWhenModuleReadOnly()
            .WithName("CancelHospitalBooking")
            .WithErrorCodes("BOOKING_NOT_FOUND", "HOSPITAL_NOT_FOUND", "ALREADY_CANCELLED", "CANNOT_CANCEL_COMPLETED", "INVALID_STATUS_TRANSITION", "PAYMENT_IN_PROGRESS")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/{id:guid}/desk-refund", ApproveDeskRefund)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .AllowWhenModuleReadOnly()
            .WithName("ApproveHospitalDeskRefund")
            .WithSummary("Records the cash refund of a cancelled desk-paid booking that waits for approval. TenantAdmin; Reception in the ReceptionAllowed refund mode, or in the ReceptionWithApprovalCode mode with an approval code issued for this booking.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "REFUND_APPROVAL_NOT_PERMITTED", "INVALID_STATUS_TRANSITION", "APPROVAL_CODE_REQUIRED", "APPROVAL_CODE_LOCKED", "INVALID_APPROVAL_CODE", "CONCURRENCY_CONFLICT")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/{id:guid}/desk-refund/approval-codes", IssueDeskRefundApprovalCode)
            .RequireAuthorization(Policies.RefundCodeIssuer)
            .AllowWhenModuleReadOnly()
            .WithName("IssueHospitalDeskRefundApprovalCode")
            .WithSummary("Issues a 6-digit approval code (5 minutes, single use) that lets Reception record this booking's pending desk refund. TenantAdmin, or a doctor or nurse the TenantAdmin authorized.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "INVALID_STATUS_TRANSITION", "APPROVAL_CODE_NOT_ENABLED")
            // The response holds the plain approval code, which is stored only as a hash.
            .WithoutIdempotency()
            .Produces<DeskRefundApprovalCodeResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/{id:guid}/reschedule", RescheduleBooking)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .AllowWhenModuleReadOnly()
            .WithName("RescheduleHospitalBooking")
            .WithErrorCodes("BOOKING_NOT_FOUND", "HOSPITAL_NOT_FOUND", "RECEPTION_PERMISSION_DENIED", "INVALID_STATUS_TRANSITION", "SLOT_NOT_FOUND", "SLOT_UNAVAILABLE", "DOCTOR_MISMATCH")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/bookings/swap", SwapBookings)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .AllowWhenModuleReadOnly()
            .WithName("SwapHospitalBookings")
            .WithErrorCodes("BOOKING_NOT_FOUND", "HOSPITAL_NOT_FOUND", "RECEPTION_PERMISSION_DENIED", "INVALID_STATUS_TRANSITION", "DOCTOR_MISMATCH")
            .Produces<IReadOnlyList<BookingResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> CreateOnlineBooking(
        CreateOnlineBookingRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        ISubscriptionStatusChecker subscriptionChecker,
        ITenantModuleAccess moduleAccess,
        PaymentOptions paymentOptions,
        IOptions<HospitalBookingsOptions> bookingOptions,
        IIntegrationEventDispatcher events,
        IAuditLogService auditLogService,
        PatientActor patientActor,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;

        // A free follow-up charges nothing, so it works without a payment gateway; a paid booking needs one.
        var paymentGateway = httpContext.RequestServices.GetService<IPaymentGateway>();
        if (paymentGateway is null && !request.UseFreeFollowUp)
        {
            return Results.Json(
                new ErrorResponse(false, StatusCodes.Status503ServiceUnavailable, PaymentGatewayGate.UnavailableCode, "Online payments are not available yet.", null, traceId),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        if (!currentUser.IsAuthenticated || currentUser.UserId is null || !currentUser.PatientId.HasValue)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: traceId), statusCode: StatusCodes.Status401Unauthorized);

        // A guardian books for a dependent (a child) from the guardian's own account; the booking belongs to the child.
        if (await patientActor.ResolveAsync(request.DependentPatientId, ct) is not { } patientId)
            return PatientActor.NotLinked(httpContext);
        if (await userLookup.IsPatientMergedAsync(patientId, ct))
            return PatientMerged(httpContext);

        var patientNotes = string.IsNullOrWhiteSpace(request.PatientNotes) ? null : request.PatientNotes.Trim();
        var now = DateTimeOffset.UtcNow;
        var currency = paymentOptions.Currency;

        var slot = await db.ScheduleSlots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.ScheduleSlotId && !s.IsDeleted, ct);

        if (slot is null)
            return Results.NotFound(ErrorResponse.NotFound("Schedule slot could not be found.", code: "SLOT_NOT_FOUND", traceId: traceId));

        var hospital = await db.HospitalCenters
            .AsNoTracking()
            .FirstOrDefaultAsync(h => h.Id == slot.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: traceId));

        // A patient is gated by the target's tenant: booking needs that tenant's HospitalBookings access to be Enabled.
        var access = await moduleAccess.GetAccessAsync(hospital.TenantId, ModuleNames.HospitalBookings, ct);
        if (access != ModuleAccess.Enabled)
            return ModuleGate.Denied(access, httpContext);

        if (!await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId, ct))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: traceId),
                statusCode: StatusCodes.Status403Forbidden);
        }

        FollowUpEligibility? followUp = null;
        if (request.UseFreeFollowUp)
        {
            followUp = await FollowUpRules.CheckAsync(db, hospital.TenantId, patientId, slot.DoctorUserId, slot.StartAtUtc, ct);
            if (!followUp.Eligible)
                return FollowUpNotEligible(httpContext);
        }

        // Step 1: verify the hold (or availability) and claim the slot before any charge, so a lost race never costs the patient money.
        HospitalBooking booking;
        await using (var claimTx = await db.Database.BeginTransactionAsync(ct))
        {
            // Same per-patient lock and limit as the hold route and the waitlist offer; a hold on this very slot is the
            // slot being paid, so it does not count against itself.
            await PatientBookingLimits.LockAsync(db, patientId, ct);
            if (!await PatientBookingLimits.AllowsAsync(db, patientId, slot.DoctorUserId, slot.StartAtUtc, bookingOptions.Value.ResolveTimeZone(), slot.Id, ct))
            {
                await claimTx.RollbackAsync(ct);
                return HospitalDirectoryEndpoints.BookingLimitReached(httpContext);
            }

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
                    .SetProperty(s => s.HeldByPatientId, (Guid?)null)
                    .SetProperty(s => s.UpdatedAt, now), ct);

            if (claimed == 0)
            {
                await claimTx.RollbackAsync(ct);
                return Results.Conflict(ErrorResponse.Conflict("The selected schedule slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: traceId));
            }

            var pendingBooking = await db.Bookings
                .FirstOrDefaultAsync(b => b.ScheduleSlotId == slot.Id &&
                                          b.PatientId == patientId &&
                                          b.Status == BookingStatus.PendingPayment &&
                                          !b.IsDeleted, ct);

            if (pendingBooking is not null)
            {
                booking = pendingBooking;
                if (patientNotes is not null)
                    booking.SetPatientNotes(patientNotes);
            }
            else
            {
                var queueNumber = await ScheduleConcurrency.NextQueueNumberAsync(db, slot.HospitalCenterId, slot.DepartmentId, slot.StartAtUtc, ct);
                booking = HospitalBooking.CreatePendingOnline(
                    GenerateBookingNumber(),
                    slot.HospitalCenterId,
                    slot.DepartmentId,
                    slot.Id,
                    patientId,
                    slot.DoctorUserId,
                    slot.DoctorName,
                    slot.Specialty,
                    BookingPriority.Normal,
                    slot.ConsultationFee,
                    currency,
                    slot.StartAtUtc,
                    slot.EndAtUtc,
                    queueNumber,
                    request.ReferralSourceType,
                    request.ReferralReferenceId,
                    request.ReferralNotes,
                    patientNotes);
                db.Bookings.Add(booking);
                db.BookingHistories.Add(BookingHistory.Create(
                    booking.Id,
                    BookingHistoryAction.Created,
                    currentUser.UserId.Value,
                    currentUser.Role ?? Roles.Patient,
                    newSlotId: slot.Id,
                    newStartUtc: slot.StartAtUtc,
                    notes: "Online booking created; awaiting payment."));
            }

            // A free follow-up is confirmed in the claim itself: nothing is charged, so no gateway is called.
            if (followUp is { OriginalBookingId: { } originalBookingId })
            {
                booking.ConfirmFreeFollowUp(originalBookingId, now);
                await FrontDeskSequences.AssignReceiptAsync(db, booking, null, ct);
                db.BookingHistories.Add(BookingHistory.Create(
                    booking.Id,
                    BookingHistoryAction.PaymentConfirmed,
                    currentUser.UserId.Value,
                    currentUser.Role ?? Roles.Patient,
                    newSlotId: slot.Id,
                    newStartUtc: slot.StartAtUtc,
                    notes: "Free follow-up confirmed without charge."));
                db.AddIntegrationEvent(ChargeableServiceFor(booking, hospital.TenantId, now, OutpatientPricing.ForSlot(slot).AsFree(slot.ConsultationFee)));
                db.AddIntegrationEvent(new OnlineBookingConfirmedIntegrationEvent(booking.Id, patientId, hospital.TenantId, currentUser.UserId.Value, now));
                await MarkWaitlistOfferBookedAsync(db, booking.Id, now, ct);
            }

            await db.SaveChangesAsync(ct);
            await claimTx.CommitAsync(ct);
        }

        if (followUp is { Eligible: true })
        {
            await events.FlushPendingAsync(ct);
            await auditLogService.LogAsync(
                currentUser.UserId,
                hospital.TenantId,
                ModuleNames.HospitalBookings,
                nameof(HospitalBooking),
                booking.Id.ToString(),
                "FreeFollowUpFee",
                JsonSerializer.Serialize(new { ListedFee = slot.ConsultationFee }),
                JsonSerializer.Serialize(new { Fee = 0m, booking.Currency, followUp.OriginalBookingId, followUp.WindowDays }),
                "Free follow-up visit inside the doctor's follow-up window.",
                ct);
            await patientActor.AuditIfDependentAsync(patientId, hospital.TenantId, DependentAuditActions.ActForDependent, nameof(HospitalBooking), booking.Id.ToString(),
                new { Action = "BookFreeFollowUp" }, ct);
            var confirmedFree = await EnrichBookingsAsync([booking], db, userLookup, ct, includePatientNotes: true);
            return Results.Created($"/api/hospital-bookings/bookings/{booking.Id}", confirmedFree[0]);
        }

        // Step 2: exactly one charge per booking; the booking id is the gateway idempotency key. From here on every call
        // uses CancellationToken.None: a client disconnect must never leave a captured charge unrecorded.
        var actorUserId = currentUser.UserId.Value;
        var actorRole = currentUser.Role ?? Roles.Patient;
        if (paymentGateway is null)
            throw new InvalidOperationException("A paid online booking reached the charge without a payment gateway.");
        var outcome = await paymentGateway.ChargeAsync(
            slot.ConsultationFee, currency, $"Hospital Booking {booking.Id}", GatewayIdempotencyKey(booking.Id));

        if (outcome.Result == ChargeResult.NotCharged)
        {
            await ReleaseClaimAfterFailedChargeAsync(db, booking.Id, slot.Id, actorUserId, actorRole, CancellationToken.None);
            return Results.Conflict(ErrorResponse.Conflict("The payment could not be completed. No charge was recorded and the slot was released.", code: "PAYMENT_GATEWAY_FAILED", traceId: traceId));
        }

        var paymentId = Guid.NewGuid();
        if (outcome.Result == ChargeResult.Unknown)
        {
            const string unknownReason = "The gateway did not confirm the charge outcome; the booking was not confirmed.";
            await CancelAfterUnconfirmedChargeAsync(db, booking.Id, slot.Id, hospital.TenantId, outcome.TransactionId, paymentId, paymentGateway.ProviderName, unknownReason, actorUserId, actorRole);
            await events.FlushPendingAsync(CancellationToken.None);
            return Results.Conflict(ErrorResponse.Conflict("The payment outcome could not be confirmed. The booking was not confirmed and the payment was flagged for review.", code: "PAYMENT_REQUIRES_MANUAL_REVIEW", traceId: traceId));
        }

        // Step 3: confirm the booking; the event that records the charge in Core commits with it.
        var transactionId = outcome.TransactionId!;
        var paidAtUtc = DateTimeOffset.UtcNow;
        try
        {
            await using var confirmTx = await db.Database.BeginTransactionAsync(CancellationToken.None);
            booking.ConfirmOnlinePayment(slot.ConsultationFee, currency);
            await FrontDeskSequences.AssignReceiptAsync(db, booking, null, CancellationToken.None);
            await MarkWaitlistOfferBookedAsync(db, booking.Id, paidAtUtc, CancellationToken.None);
            db.BookingHistories.Add(BookingHistory.Create(
                booking.Id,
                BookingHistoryAction.PaymentConfirmed,
                actorUserId,
                actorRole,
                newSlotId: slot.Id,
                newStartUtc: slot.StartAtUtc,
                notes: "Online booking paid and confirmed."));
            db.AddIntegrationEvent(new HospitalBookingPaidIntegrationEvent(
                booking.Id, patientId, hospital.TenantId, slot.ConsultationFee, currency, transactionId, paidAtUtc,
                paymentId, booking.DoctorUserId, IsConfirmed: true, GatewayProvider: paymentGateway.ProviderName));
            db.AddIntegrationEvent(ChargeableServiceFor(booking, hospital.TenantId, paidAtUtc, OutpatientPricing.ForSlot(slot)));
            db.AddIntegrationEvent(new OnlineBookingConfirmedIntegrationEvent(booking.Id, patientId, hospital.TenantId, actorUserId, paidAtUtc));
            await db.SaveChangesAsync(CancellationToken.None);
            await confirmTx.CommitAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            const string failureReason = "Charge captured but the booking could not be confirmed.";
            db.ChangeTracker.Clear();
            await CancelAfterUnconfirmedChargeAsync(db, booking.Id, slot.Id, hospital.TenantId, transactionId, paymentId, paymentGateway.ProviderName, failureReason, actorUserId, actorRole);
            await events.FlushPendingAsync(CancellationToken.None);
            return Results.Conflict(ErrorResponse.Conflict(failureReason, code: "PAYMENT_REQUIRES_MANUAL_REVIEW", traceId: traceId));
        }

        await events.FlushPendingAsync(CancellationToken.None);
        await patientActor.AuditIfDependentAsync(patientId, hospital.TenantId, DependentAuditActions.ActForDependent, nameof(HospitalBooking), booking.Id.ToString(),
            new { Action = "BookOnline", booking.PaidAmount, booking.Currency }, CancellationToken.None);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, CancellationToken.None, includePatientNotes: true);
        return Results.Created($"/api/hospital-bookings/bookings/{booking.Id}", enriched[0]);
    }

    internal static string GatewayIdempotencyKey(Guid bookingId) => $"hospital-booking-{bookingId}";

    public const string PatientMergedCode = "PATIENT_MERGED";

    // A merged-away duplicate keeps its id but has no new activity: bookings go to the surviving record.
    internal static IResult PatientMerged(HttpContext httpContext)
        => Results.Conflict(ErrorResponse.Conflict(
            "This patient record was merged into another record. Book for the surviving patient record.",
            code: PatientMergedCode,
            traceId: httpContext.TraceIdentifier));

    internal static ChargeableServiceRenderedIntegrationEvent ChargeableServiceFor(HospitalBooking booking, Guid tenantId, DateTimeOffset renderedAtUtc, OutpatientPricing pricing)
        => OutpatientCharges.Rendered(booking, tenantId, renderedAtUtc, pricing);

    private static async Task ReleaseClaimAfterFailedChargeAsync(
        HospitalBookingsDbContext db,
        Guid bookingId,
        Guid slotId,
        Guid actorUserId,
        string actorRole,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.ScheduleSlots
            .Where(s => s.Id == slotId && s.Status == HospitalSlotStatus.Booked && !s.IsDeleted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.Status, HospitalSlotStatus.Available)
                .SetProperty(s => s.UpdatedAt, now), ct);

        var booking = await db.Bookings.FirstAsync(b => b.Id == bookingId, ct);
        booking.MarkCancelled("Online payment failed before confirmation.", actorUserId);
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Cancelled,
            actorUserId,
            actorRole,
            notes: "Online payment failed before confirmation; slot released."));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    // A charge that may have been captured without a confirmed booking: the booking is cancelled, its future slot released,
    // and Core records the payment as RequiresManualReview (IsConfirmed false) in the same transaction, so a refund is
    // reviewed instead of the money being lost. Used by the online booking endpoint and the stale-charge sweeper.
    internal static async Task CancelAfterUnconfirmedChargeAsync(
        HospitalBookingsDbContext db,
        Guid bookingId,
        Guid slotId,
        Guid tenantId,
        string? transactionId,
        Guid paymentId,
        string gatewayProvider,
        string reason,
        Guid actorUserId,
        string actorRole)
    {
        var ct = CancellationToken.None;
        var now = DateTimeOffset.UtcNow;
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null)
        {
            await tx.RollbackAsync(ct);
            return;
        }

        if (booking.Status != BookingStatus.PendingPayment)
        {
            // Someone else already ended the booking (the stale-charge sweeper, or a cancellation that raced the charge).
            // A known capture is still recorded for review: Core deduplicates per booking and attaches the transaction id
            // to a review row that has none, so the money is never left without a payment record.
            if (transactionId is not null)
            {
                // The slot this charge claimed is released when no other live booking holds it.
                await db.ScheduleSlots
                    .Where(s => s.Id == slotId && s.Status == HospitalSlotStatus.Booked && !s.IsDeleted && s.StartAtUtc > now &&
                                !db.Bookings.Any(b => b.ScheduleSlotId == slotId && b.Id != bookingId &&
                                                      b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow && !b.IsDeleted))
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(s => s.Status, HospitalSlotStatus.Available)
                        .SetProperty(s => s.UpdatedAt, now), ct);
                db.AddIntegrationEvent(new HospitalBookingPaidIntegrationEvent(
                    booking.Id, booking.PatientId, tenantId, booking.PaidAmount, booking.Currency, transactionId, now,
                    paymentId, booking.DoctorUserId, IsConfirmed: false, GatewayProvider: gatewayProvider,
                    FailureReason: $"{reason} The booking was already {booking.Status}. Reconcile with the gateway using idempotency key {GatewayIdempotencyKey(booking.Id)}."));
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return;
            }

            await tx.RollbackAsync(ct);
            return;
        }

        await db.ScheduleSlots
            .Where(s => s.Id == slotId && s.Status == HospitalSlotStatus.Booked && !s.IsDeleted && s.StartAtUtc > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.Status, HospitalSlotStatus.Available)
                .SetProperty(s => s.UpdatedAt, now), ct);

        booking.MarkCancelled(reason, actorUserId);
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Cancelled,
            actorUserId,
            actorRole,
            previousSlotId: slotId,
            previousStartUtc: booking.ScheduledStartUtc,
            notes: $"{reason} Payment flagged for manual review."));
        db.AddIntegrationEvent(new HospitalBookingPaidIntegrationEvent(
            booking.Id, booking.PatientId, tenantId, booking.PaidAmount, booking.Currency, transactionId, now,
            paymentId, booking.DoctorUserId, IsConfirmed: false, GatewayProvider: gatewayProvider,
            FailureReason: $"{reason} Reconcile with the gateway using idempotency key {GatewayIdempotencyKey(booking.Id)}."));
        db.AddIntegrationEvent(new HospitalBookingCancelledIntegrationEvent(
            booking.Id,
            booking.PatientId,
            null,
            IsOnlinePayment: false,
            IsRefundEligible: false,
            actorRole,
            actorUserId,
            reason,
            now,
            tenantId,
            booking.DoctorUserId));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static async Task<IResult> CreateWalkInBooking(
        CreateWalkInBookingRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        PaymentOptions paymentOptions,
        IUserLookupService userLookup,
        ISubscriptionStatusChecker subscriptionChecker,
        IAuditLogService auditLogService,
        IPriceListReader priceLists,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var patientNames = await userLookup.GetPatientNamesByIdsAsync([request.PatientId], ct);
        if (!patientNames.ContainsKey(request.PatientId))
            return Results.NotFound(ErrorResponse.NotFound("Patient profile could not be found.", code: "PATIENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        if (await userLookup.IsPatientMergedAsync(request.PatientId, ct))
            return PatientMerged(httpContext);

        if (request.Id is { } clientId && await db.Bookings.IgnoreQueryFilters().AnyAsync(b => b.Id == clientId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A booking with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        HospitalBooking booking;
        Guid tenantId;
        decimal? listedFee = null;
        FollowUpEligibility? followUp = null;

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

            if (!guard.OwnsCenter(slotHospital))
                return HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to create bookings for another tenant's hospital.");

            tenantId = slotHospital.TenantId;
            listedFee = slot.ConsultationFee;

            if (!await subscriptionChecker.IsTenantSubscriptionActiveAsync(slotHospital.TenantId, ct))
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

            if (request.UseFreeFollowUp)
            {
                followUp = await FollowUpRules.CheckAsync(db, tenantId, request.PatientId, slot.DoctorUserId, slot.StartAtUtc, ct);
                if (!followUp.Eligible)
                    return FollowUpNotEligible(httpContext);
            }

            var shiftId = await FrontDeskSequences.OpenShiftIdAsync(db, currentUser.UserId.Value, slot.HospitalCenterId, ct);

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

            var queueNumber = await ScheduleConcurrency.NextQueueNumberAsync(db, slot.HospitalCenterId, slot.DepartmentId, slot.StartAtUtc, ct);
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
                paymentOptions.Currency,
                slot.StartAtUtc,
                slot.EndAtUtc,
                queueNumber,
                request.ReferralSourceType,
                request.ReferralReferenceId,
                request.ReferralNotes,
                request.Id);

            await PrepareDeskPaymentAsync(db, booking, followUp, shiftId, request.ProvisionalReceiptReference, ct);
            db.Bookings.Add(booking);
            db.BookingHistories.Add(BookingHistory.Create(
                booking.Id,
                BookingHistoryAction.Created,
                currentUser.UserId.Value,
                currentUser.Role ?? Roles.Reception,
                newSlotId: slot.Id,
                newStartUtc: slot.StartAtUtc,
                notes: $"Walk-in booking recorded with {booking.PaymentMethod} payment."));
            var slotPricing = OutpatientPricing.ForSlot(slot);
            var walkInPricing = followUp is { Eligible: true }
                ? slotPricing.AsFree(slot.ConsultationFee)
                : request.Fee is { } typedFee && typedFee != slot.ConsultationFee
                    ? slotPricing.AsOverride(slot.ConsultationFee)
                    : slotPricing;
            db.AddIntegrationEvent(ChargeableServiceFor(booking, tenantId, now, walkInPricing));
            db.AddIntegrationEvent(new WalkInBookingRecordedIntegrationEvent(booking.Id, booking.PatientId, tenantId, booking.HospitalCenterId, now));

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        else
        {
            // CreateWalkInBookingRequestValidator requires center, department, doctor and a valid time range here.
            var hospital = await db.HospitalCenters
                .AsNoTracking()
                .FirstOrDefaultAsync(h => h.Id == request.HospitalCenterId!.Value && !h.IsDeleted, ct);
            if (hospital is null)
                return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            if (!guard.OwnsCenter(hospital))
                return HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to create bookings for another tenant's hospital.");

            tenantId = hospital.TenantId;

            if (!await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId, ct))
            {
                return Results.Json(
                    ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var department = await db.Departments
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == request.DepartmentId!.Value &&
                                          d.HospitalCenterId == request.HospitalCenterId!.Value &&
                                          !d.IsDeleted, ct);

            if (department is null)
                return Results.NotFound(ErrorResponse.NotFound("Department could not be found in the specified hospital.", code: "DEPARTMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            var doctor = await userLookup.GetUserAccountAsync(request.DoctorUserId!.Value, ct);
            if (doctor is null ||
                !doctor.IsActive ||
                !string.Equals(doctor.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase) ||
                doctor.TenantId != hospital.TenantId)
            {
                return Results.NotFound(ErrorResponse.NotFound("Doctor could not be found in this hospital's tenant.", code: "DOCTOR_NOT_FOUND", traceId: httpContext.TraceIdentifier));
            }

            var reqStart = request.ScheduledStartUtc!.Value.ToUniversalTime();
            var reqEnd = request.ScheduledEndUtc!.Value.ToUniversalTime();

            if (request.UseFreeFollowUp)
            {
                followUp = await FollowUpRules.CheckAsync(db, tenantId, request.PatientId, request.DoctorUserId!.Value, reqStart, ct);
                if (!followUp.Eligible)
                    return FollowUpNotEligible(httpContext);
            }

            // Without a fee the walk-in takes the doctor's examination price from the price list; with no price at all the
            // visit still happens and the item is recorded as Unpriced at 0 for the desk to resolve (owner decision, task 16).
            var listPrice = await priceLists.GetPriceAsync(
                new PriceQuery(tenantId, hospital.Id, ChargeableServiceTypes.OutpatientExamination, DoctorUserId: request.DoctorUserId!.Value, DepartmentId: department.Id), ct);
            listedFee = listPrice?.UnitPrice;
            var listPricing = listPrice is null ? OutpatientPricing.Unpriced : OutpatientPricing.FromQuote(listPrice);
            var unscheduledPricing = followUp is { Eligible: true }
                ? listPricing.AsFree(listedFee)
                : request.Fee is { } typedFee && typedFee != listedFee
                    ? listPricing.AsOverride(listedFee)
                    : listPricing;

            var walkInShiftId = await FrontDeskSequences.OpenShiftIdAsync(db, currentUser.UserId.Value, hospital.Id, ct);

            await using var walkInTx = await db.Database.BeginTransactionAsync(ct);
            await ScheduleConcurrency.LockDoctorDaysAsync(db, request.DoctorUserId!.Value, [reqStart, reqEnd], ct);

            // Any slot of the doctor in this window (available, held or booked) must be booked through the slot itself;
            // slot creation checks unscheduled walk-ins the same way under the same lock.
            var overlapsSlot = await db.ScheduleSlots
                .AsNoTracking()
                .AnyAsync(s => s.DoctorUserId == request.DoctorUserId!.Value &&
                               !s.IsDeleted &&
                               s.StartAtUtc < reqEnd &&
                               s.EndAtUtc > reqStart, ct);

            var overlappingBookings = await db.Bookings
                .AsNoTracking()
                .Where(b => b.DoctorUserId == request.DoctorUserId!.Value &&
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

            if (overlapsSlot)
                return Results.Conflict(ErrorResponse.Conflict("The doctor has a schedule slot in this window; book the slot instead.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

            var queueNumber = await ScheduleConcurrency.NextQueueNumberAsync(db, request.HospitalCenterId!.Value, department.Id, reqStart, ct);
            booking = HospitalBooking.Create(
                GenerateBookingNumber(),
                request.HospitalCenterId!.Value,
                department.Id,
                null,
                request.PatientId,
                request.DoctorUserId!.Value,
                string.IsNullOrWhiteSpace(request.DoctorName) ? doctor.FullName : request.DoctorName.Trim(),
                string.IsNullOrWhiteSpace(request.Specialty) ? department.Specialty : request.Specialty.Trim(),
                BookingType.WalkIn,
                request.Priority,
                request.PaymentMethod,
                request.Fee ?? listedFee ?? 0m,
                paymentOptions.Currency,
                reqStart,
                reqEnd,
                queueNumber,
                request.ReferralSourceType,
                request.ReferralReferenceId,
                request.ReferralNotes,
                request.Id);

            await PrepareDeskPaymentAsync(db, booking, followUp, walkInShiftId, request.ProvisionalReceiptReference, ct);
            db.Bookings.Add(booking);
            db.BookingHistories.Add(BookingHistory.Create(
                booking.Id,
                BookingHistoryAction.Created,
                currentUser.UserId.Value,
                currentUser.Role ?? Roles.Reception,
                newStartUtc: reqStart,
                notes: $"Walk-in booking recorded at {now:O} with {booking.PaymentMethod} payment."));
            db.AddIntegrationEvent(ChargeableServiceFor(booking, tenantId, now, unscheduledPricing));
            db.AddIntegrationEvent(new WalkInBookingRecordedIntegrationEvent(booking.Id, booking.PatientId, tenantId, booking.HospitalCenterId, now));

            await db.SaveChangesAsync(ct);
            await walkInTx.CommitAsync(ct);
        }

        // The chargeable item reaches the charge items store before the desk asks for the running bill.
        await events.FlushPendingAsync(ct);

        // A waived fee for a free follow-up is a fee override too, audited with the visit that gave the right to it.
        if (followUp is { Eligible: true })
        {
            await auditLogService.LogAsync(
                currentUser.UserId,
                tenantId,
                ModuleNames.HospitalBookings,
                nameof(HospitalBooking),
                booking.Id.ToString(),
                "FreeFollowUpFee",
                JsonSerializer.Serialize(new { ListedFee = listedFee ?? request.Fee }),
                JsonSerializer.Serialize(new { Fee = 0m, booking.Currency, followUp.OriginalBookingId, followUp.WindowDays }),
                "Free follow-up visit inside the doctor's follow-up window.",
                ct);
        }
        // Any fee typed at the desk instead of the slot's listed fee (or any fee for an unscheduled walk-in) is a price override.
        else if (request.Fee.HasValue && request.Fee.Value != listedFee)
        {
            await auditLogService.LogAsync(
                currentUser.UserId,
                tenantId,
                ModuleNames.HospitalBookings,
                nameof(HospitalBooking),
                booking.Id.ToString(),
                "WalkInFeeOverride",
                JsonSerializer.Serialize(new { ListedFee = listedFee }),
                JsonSerializer.Serialize(new { Fee = request.Fee.Value, booking.Currency, PaymentMethod = request.PaymentMethod.ToString() }),
                null,
                ct);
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
        BookingPaymentStatus? paymentStatus,
        DateTimeOffset? from,
        DateTimeOffset? to,
        Guid? dependentPatientId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        PatientActor patientActor,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var query = db.Bookings.AsNoTracking().Where(b => !b.IsDeleted);

        Guid? listedPatientId = null;
        if (guard.IsPatient)
        {
            if (!currentUser.PatientId.HasValue)
                return Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));

            // A guardian lists a dependent's bookings with dependentPatientId; without it, the patient's own.
            if (await patientActor.ResolveAsync(dependentPatientId, ct) is not { } patientId)
                return PatientActor.NotLinked(httpContext);
            listedPatientId = patientId;
            query = query.Where(b => b.PatientId == patientId);
        }
        else
        {
            if (!guard.HasStaffReadScope)
                return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");

            query = guard.ScopeBookingsForRead(query);

            // A doctor only lists their own bookings; a client-supplied doctorUserId cannot widen that.
            if (guard.IsDoctor)
                doctorUserId = currentUser.UserId.Value;
        }

        if (hospitalCenterId.HasValue)
            query = query.Where(b => b.HospitalCenterId == hospitalCenterId.Value);

        if (doctorUserId.HasValue)
            query = query.Where(b => b.DoctorUserId == doctorUserId.Value);

        if (bookingType.HasValue)
            query = query.Where(b => b.BookingType == bookingType.Value);

        if (status.HasValue)
            query = query.Where(b => b.Status == status.Value);

        if (paymentStatus.HasValue)
            query = query.Where(b => b.PaymentStatus == paymentStatus.Value);

        if (from.HasValue)
            query = query.Where(b => b.ScheduledStartUtc >= from.Value.ToUniversalTime());

        if (to.HasValue)
            query = query.Where(b => b.ScheduledStartUtc <= to.Value.ToUniversalTime());

        query = query
            .OrderBy(b => b.ScheduledStartUtc)
            .ThenByDescending(b => b.Priority)
            .ThenBy(b => b.BookedAtUtc);

        var paged = await query.ToPagedResultAsync(pagedRequest, ct);
        var items = await EnrichBookingsAsync(paged.Items, db, userLookup, ct, includePatientNotes: guard.IsPatient || guard.IsDoctor, includePersonalData: !guard.IsSuperAdmin);
        if (listedPatientId is { } listed)
        {
            await patientActor.AuditIfDependentAsync(listed, null, DependentAuditActions.ReadDependentRecord, nameof(HospitalBooking), listed.ToString(),
                new { Read = "Bookings", Count = items.Count }, ct);
        }

        return Results.Ok(PagedResult<BookingResponse>.Create(items, paged.TotalCount, paged.PageNumber, paged.PageSize));
    }

    private static async Task<IResult> GetBookingById(
        Guid id,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        PatientActor patientActor,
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

        if (guard.IsPatient)
        {
            if (!await patientActor.CanActForAsync(booking.PatientId, ct))
                return HospitalAccessGuard.Forbidden(httpContext);
            await patientActor.AuditIfDependentAsync(booking.PatientId, null, DependentAuditActions.ReadDependentRecord, nameof(HospitalBooking), booking.Id.ToString(),
                new { Read = "Booking" }, ct);
        }
        else if (!await guard.CanReadCenterAsync(booking.HospitalCenterId, ct))
        {
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");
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

        // Free-text history notes can carry patient details; the platform owner sees the lifecycle without them.
        if (guard.IsSuperAdmin)
            history = history.Select(h => h with { Notes = null }).ToList();

        // The patient's condition description is shown only to the patient and the booking's doctor.
        var showPatientNotes = guard.IsPatient || (guard.IsDoctor && booking.DoctorUserId == currentUser.UserId);
        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct, includePatientNotes: showPatientNotes, includePersonalData: !guard.IsSuperAdmin);
        return Results.Ok(new BookingDetailResponse(enriched[0], history));
    }

    private static async Task<IResult> CheckInBooking(
        Guid id,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null || !await guard.OwnsCenterAsync(booking.HospitalCenterId, ct))
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // An unpaid online hold (PendingPayment) is not an appointment yet and cannot be checked in.
        if (booking.Status != BookingStatus.Confirmed)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot check in booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        booking.CheckIn();
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.CheckedIn,
            currentUser.UserId.Value,
            currentUser.Role ?? Roles.Reception));
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            currentUser.TenantId,
            ModuleNames.HospitalBookings,
            nameof(HospitalBooking),
            booking.Id.ToString(),
            "CheckInHospitalBooking",
            JsonSerializer.Serialize(new { Status = BookingStatus.Confirmed.ToString() }),
            JsonSerializer.Serialize(new { Status = booking.Status.ToString(), booking.ArrivedAtUtc }),
            null,
            ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> MarkNoShow(
        Guid id,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == booking.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null || !guard.OwnsCenter(hospital))
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (booking.Status != BookingStatus.Confirmed)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot mark booking in status '{booking.Status}' as no-show.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        if (now < booking.ScheduledStartUtc.Add(NoShowGracePeriod))
        {
            return Results.Conflict(ErrorResponse.Conflict(
                $"A no-show can be marked only {NoShowGracePeriod.TotalMinutes:0} minutes or more after the scheduled start.",
                code: "NO_SHOW_TOO_EARLY",
                traceId: httpContext.TraceIdentifier));
        }

        // No refund and no slot release: the slot is already in the past and the payment stays as it is.
        booking.MarkNoShow();
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.NoShow,
            currentUser.UserId.Value,
            currentUser.Role ?? Roles.Reception,
            notes: "Marked as no-show; no refund."));
        db.AddIntegrationEvent(new HospitalBookingNoShowIntegrationEvent(
            booking.Id,
            booking.PatientId,
            hospital.TenantId,
            booking.ScheduledStartUtc,
            currentUser.UserId.Value,
            now));
        await db.SaveChangesAsync(ct);
        await events.FlushPendingAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            hospital.TenantId,
            ModuleNames.HospitalBookings,
            nameof(HospitalBooking),
            booking.Id.ToString(),
            "MarkNoShow",
            JsonSerializer.Serialize(new { Status = BookingStatus.Confirmed.ToString() }),
            JsonSerializer.Serialize(new { Status = booking.Status.ToString(), PaymentStatus = booking.PaymentStatus.ToString(), booking.ScheduledStartUtc }),
            null,
            ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> CancelBooking(
        Guid id,
        CancelBookingRequest? request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IRefundApprovalPolicyReader refundPolicy,
        IIntegrationEventDispatcher events,
        WaitlistOffers waitlist,
        PatientActor patientActor,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var reason = !string.IsNullOrWhiteSpace(request?.CancellationReason)
            ? request.CancellationReason.Trim()
            : request?.Reason?.Trim();

        // The validator covers a submitted body; a request without a body has no reason either.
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

        if (guard.IsPatient)
        {
            // The owning patient, or the guardian of a dependent, cancels an online booking.
            var isOwningOnlinePatient = booking.BookingType == BookingType.Online &&
                                        await patientActor.CanActForAsync(booking.PatientId, ct);
            if (!isOwningOnlinePatient)
                return HospitalAccessGuard.Forbidden(httpContext);
        }
        else if (!guard.OwnsCenter(hospital))
        {
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");
        }

        if (booking.Status == BookingStatus.Cancelled)
            return Results.Conflict(ErrorResponse.Conflict("This booking has already been cancelled.", code: "ALREADY_CANCELLED", traceId: httpContext.TraceIdentifier));

        if (booking.Status == BookingStatus.Completed)
            return Results.Conflict(ErrorResponse.Conflict("Completed bookings cannot be cancelled.", code: "CANNOT_CANCEL_COMPLETED", traceId: httpContext.TraceIdentifier));

        if (booking.Status == BookingStatus.NoShow)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot cancel booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        // A desk refund follows the tenant's refund approval mode: Reception hands money back directly only in the
        // "Reception allowed" mode; otherwise the refund waits for the TenantAdmin (POST /bookings/{id}/desk-refund).
        var receptionNeedsApproval = string.Equals(currentUser.Role, Roles.Reception, StringComparison.OrdinalIgnoreCase) &&
                                     !await refundPolicy.CanReceptionRefundWithoutApprovalAsync(hospital.TenantId, ct);

        var outcome = await CancelCoreAsync(db, booking, hospital, reason, currentUser.UserId.Value, currentUser.Role ?? SystemActor.UnknownRole,
            cancelledByPatient: guard.IsPatient, receptionNeedsApproval, ct);
        await events.FlushPendingAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            hospital.TenantId,
            ModuleNames.HospitalBookings,
            "HospitalBooking",
            booking.Id.ToString(),
            "CancelHospitalBooking",
            null,
            JsonSerializer.Serialize(new
            {
                Status = booking.Status.ToString(),
                PaymentStatus = booking.PaymentStatus.ToString(),
                outcome.IsOnlinePayment,
                outcome.IsRefundEligible,
                CancelledByRole = currentUser.Role
            }),
            reason,
            ct);
        if (guard.IsPatient)
        {
            await patientActor.AuditIfDependentAsync(booking.PatientId, hospital.TenantId, DependentAuditActions.ActForDependent, nameof(HospitalBooking), booking.Id.ToString(),
                new { Action = "Cancel" }, ct);
        }

        if (outcome.ReleasedSlotId is { } releasedSlotId)
            await waitlist.TryOfferAsync(releasedSlotId, ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    internal sealed record CancellationOutcome(bool IsRefundEligible, bool IsOnlinePayment, bool DeskRefundPendingApproval, Guid? ReleasedSlotId);

    // One cancellation path for staff, the patient in the app and the patient's signed reminder link: the 24-hour refund
    // rule for patients, the tenant's refund approval mode for desk refunds, slot release (never a past slot), history and
    // the cancellation event commit together.
    internal static async Task<CancellationOutcome> CancelCoreAsync(
        HospitalBookingsDbContext db,
        HospitalBooking booking,
        HospitalCenter hospital,
        string reason,
        Guid actorUserId,
        string actorRole,
        bool cancelledByPatient,
        bool receptionNeedsApproval,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var isRefundEligible = !cancelledByPatient || (booking.ScheduledStartUtc - now) >= TimeSpan.FromHours(24);
        var isOnlinePayment = booking.BookingType == BookingType.Online &&
                              booking.PaymentMethod == BookingPaymentMethod.OnlineGateway;
        var wasPaid = booking.PaymentStatus == BookingPaymentStatus.Paid;
        var deskRefundPendingApproval = isRefundEligible && wasPaid && !isOnlinePayment && receptionNeedsApproval;

        // Money handed back at the desk leaves the cashier's open drawer at that branch.
        var refundShiftId = isRefundEligible && wasPaid && !isOnlinePayment && !deskRefundPendingApproval && !cancelledByPatient
            ? await FrontDeskSequences.OpenShiftIdAsync(db, actorUserId, booking.HospitalCenterId, ct)
            : null;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // A pending online booking whose slot is already Booked has its card charge in flight: the online booking route
        // claimed the slot and is waiting for the gateway. Cancelling now would lose a captured charge, so it is refused;
        // the route itself (or the stale-charge sweeper) ends the booking. Only a hold (slot still Held) is cancellable.
        // The lock waits for a claim that is committing, so the check cannot interleave with it.
        var pendingHoldSlotId = booking.Status == BookingStatus.PendingPayment ? booking.ScheduleSlotId : null;
        if (pendingHoldSlotId is { } pendingSlotId)
        {
            var chargeInFlight = await db.ScheduleSlots
                .Where(s => s.Id == pendingSlotId && s.Status == HospitalSlotStatus.Booked)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.UpdatedAt, s => s.UpdatedAt), ct);
            if (chargeInFlight > 0)
                throw new DomainException("PAYMENT_IN_PROGRESS", "The payment for this booking is still being processed. Try again in a few minutes.");
        }

        booking.MarkCancelled(reason, actorUserId);

        if (isRefundEligible && wasPaid)
        {
            if (isOnlinePayment || deskRefundPendingApproval)
            {
                booking.MarkRefundPending();
            }
            else
            {
                booking.MarkRefundedAtDesk(refundShiftId);
                db.AddIntegrationEvent(OutpatientCharges.Refunded(booking.Id, hospital.TenantId, actorUserId, now));
            }
        }

        Guid? releasedSlotId = null;
        if (booking.ScheduleSlotId.HasValue)
        {
            var isPendingHold = pendingHoldSlotId.HasValue;
            var released = await db.ScheduleSlots
                .Where(s => s.Id == booking.ScheduleSlotId.Value &&
                            !s.IsDeleted &&
                            s.StartAtUtc > now &&
                            (!isPendingHold || s.Status != HospitalSlotStatus.Booked))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Status, HospitalSlotStatus.Available)
                    .SetProperty(s => s.HeldUntilUtc, (DateTimeOffset?)null)
                    .SetProperty(s => s.HeldByPatientId, (Guid?)null), ct);
            if (released > 0)
                releasedSlotId = booking.ScheduleSlotId;
        }

        // A cancelled waitlist offer ends that offer; the slot goes to the next waiting patient.
        await db.WaitlistEntries
            .Where(w => w.OfferedBookingId == booking.Id && w.Status == WaitlistStatus.Offered)
            .ExecuteUpdateAsync(setters => setters.SetProperty(w => w.Status, WaitlistStatus.Cancelled).SetProperty(w => w.UpdatedAt, now), ct);

        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Cancelled,
            actorUserId,
            actorRole,
            notes: reason));

        db.AddIntegrationEvent(new HospitalBookingCancelledIntegrationEvent(
            booking.Id,
            booking.PatientId,
            null,
            isOnlinePayment && wasPaid,
            isRefundEligible,
            actorRole,
            actorUserId,
            reason,
            now,
            hospital.TenantId,
            booking.DoctorUserId,
            deskRefundPendingApproval));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new CancellationOutcome(isRefundEligible, isOnlinePayment, deskRefundPendingApproval, releasedSlotId);
    }

    // Records the cash refund of a cancelled desk-paid booking that waits for approval. TenantAdmin always; Reception when
    // the tenant's refund approval mode is "Reception allowed", or "Reception with approval code" with a code issued for
    // this booking.
    private static async Task<IResult> ApproveDeskRefund(
        Guid id,
        DeskRefundRequest? request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IRefundApprovalPolicyReader refundPolicy,
        IRefundApprovalCodes approvalCodes,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: traceId), statusCode: StatusCodes.Status401Unauthorized);

        var userId = currentUser.UserId.Value;
        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        var hospital = booking is null
            ? null
            : await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == booking.HospitalCenterId && !h.IsDeleted, ct);
        if (booking is null || hospital is null || !guard.OwnsCenter(hospital))
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");

        var needsCode = false;
        if (string.Equals(currentUser.Role, Roles.Reception, StringComparison.OrdinalIgnoreCase))
        {
            var rule = await refundPolicy.GetReceptionRefundRuleAsync(hospital.TenantId, ct);
            if (rule == ReceptionRefundRule.TenantAdminOnly)
                return Results.Json(ErrorResponse.Forbidden("Refunds for this tenant can only be approved by the tenant admin.", code: "REFUND_APPROVAL_NOT_PERMITTED", traceId: traceId), statusCode: StatusCodes.Status403Forbidden);
            needsCode = rule == ReceptionRefundRule.ApprovalCodeRequired;
        }

        if (!IsDeskRefundPending(booking))
            return DeskRefundNotPending(traceId);

        if (needsCode && string.IsNullOrWhiteSpace(request?.ApprovalCode))
            return Results.BadRequest(ErrorResponse.BadRequest("An approval code is required to approve this refund.", code: "APPROVAL_CODE_REQUIRED", traceId: traceId));

        booking.MarkRefundedAtDesk(await FrontDeskSequences.OpenShiftIdAsync(db, userId, booking.HospitalCenterId, ct));
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.DeskRefunded,
            userId,
            currentUser.Role ?? Roles.TenantAdmin,
            notes: "Desk refund approved and handed out."));
        db.AddIntegrationEvent(OutpatientCharges.Refunded(booking.Id, hospital.TenantId, userId, DateTimeOffset.UtcNow));

        // Every check above runs before the code is used, so a refused refund never spends it. The code is used last and
        // given back when the refund it approved cannot be saved (another request changed the booking first).
        Guid? usedCodeId = null;
        if (needsCode)
        {
            var use = await approvalCodes.UseAsync(hospital.TenantId, new RefundApprovalTarget(RefundApprovalTargets.DeskBookingRefund, booking.Id), request!.ApprovalCode, userId, CancellationToken.None);
            if (use.Result != RefundApprovalCodeCheck.Accepted)
                return ApprovalCodeRejection(use.Result, traceId);
            usedCodeId = use.CodeId;
        }

        try
        {
            await db.SaveChangesAsync(usedCodeId is null ? ct : CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (usedCodeId is { } codeId)
                await approvalCodes.RestoreAsync(codeId, userId, CancellationToken.None);
            return Results.Conflict(ErrorResponse.Conflict("The booking was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: traceId));
        }
        catch (Exception) when (usedCodeId is not null)
        {
            await approvalCodes.RestoreAsync(usedCodeId.Value, userId, CancellationToken.None);
            throw;
        }

        await events.FlushPendingAsync(CancellationToken.None);

        await auditLogService.LogAsync(
            currentUser.UserId,
            hospital.TenantId,
            ModuleNames.HospitalBookings,
            nameof(HospitalBooking),
            booking.Id.ToString(),
            "ApproveDeskRefund",
            JsonSerializer.Serialize(new { PaymentStatus = BookingPaymentStatus.RefundPending.ToString() }),
            JsonSerializer.Serialize(new { PaymentStatus = booking.PaymentStatus.ToString(), booking.PaidAmount, booking.Currency, ApprovedByRole = currentUser.Role, ApprovalCodeId = usedCodeId }),
            null,
            CancellationToken.None);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, CancellationToken.None);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> IssueDeskRefundApprovalCode(
        Guid id,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IRefundApprovalCodes approvalCodes,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        if (currentUser.UserId is not { } userId || guard.StaffTenantId is not { } tenantId)
            return HospitalAccessGuard.Forbidden(httpContext);

        // The issuer and the mode are checked before the booking is read, so a caller who may not issue codes learns
        // nothing about the booking's cancellation or payment state.
        var issuerRejection = DeskCodeIssueRejection(await approvalCodes.CheckIssuerAsync(tenantId, userId, ct), traceId);
        if (issuerRejection is not null)
            return issuerRejection;

        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        var hospital = booking is null
            ? null
            : await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == booking.HospitalCenterId && !h.IsDeleted, ct);
        if (booking is null || hospital is null || !guard.OwnsCenter(hospital))
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");

        if (!IsDeskRefundPending(booking))
            return DeskRefundNotPending(traceId);

        var issued = await approvalCodes.IssueAsync(tenantId, new RefundApprovalTarget(RefundApprovalTargets.DeskBookingRefund, booking.Id), userId, ct);
        issuerRejection = DeskCodeIssueRejection(issued.Status, traceId);
        if (issuerRejection is not null)
            return issuerRejection;

        return Results.Created(
            $"/api/v1/hospital-bookings/bookings/{booking.Id}/desk-refund",
            new DeskRefundApprovalCodeResponse(issued.CodeId!.Value, booking.Id, issued.Code!, issued.ExpiresAtUtc!.Value));
    }

    private static IResult? DeskCodeIssueRejection(RefundApprovalCodeIssueStatus status, string traceId)
        => status switch
        {
            RefundApprovalCodeIssueStatus.IssuerNotAuthorized => Results.Json(ErrorResponse.Forbidden("You are not authorized to issue refund approval codes.", code: "FORBIDDEN", traceId: traceId), statusCode: StatusCodes.Status403Forbidden),
            RefundApprovalCodeIssueStatus.NotEnabled => Results.Conflict(ErrorResponse.Conflict("Approval codes are used only when the tenant's refund mode is ReceptionWithApprovalCode.", code: "APPROVAL_CODE_NOT_ENABLED", traceId: traceId)),
            _ => null
        };

    private static bool IsDeskRefundPending(HospitalBooking booking)
        => booking.Status == BookingStatus.Cancelled &&
           booking.PaymentMethod != BookingPaymentMethod.OnlineGateway &&
           booking.PaymentStatus == BookingPaymentStatus.RefundPending;

    private static IResult DeskRefundNotPending(string traceId)
        => Results.Conflict(ErrorResponse.Conflict("Only a cancelled desk-paid booking with a pending refund can be refunded at the desk.", code: "INVALID_STATUS_TRANSITION", traceId: traceId));

    private static IResult ApprovalCodeRejection(RefundApprovalCodeCheck result, string traceId)
        => result switch
        {
            RefundApprovalCodeCheck.Missing => Results.BadRequest(ErrorResponse.BadRequest("An approval code is required to approve this refund.", code: "APPROVAL_CODE_REQUIRED", traceId: traceId)),
            RefundApprovalCodeCheck.Locked => Results.Json(ErrorResponse.Forbidden("This approval code is locked after too many failed attempts. Ask for a new code.", code: "APPROVAL_CODE_LOCKED", traceId: traceId), statusCode: StatusCodes.Status403Forbidden),
            _ => Results.Json(ErrorResponse.Forbidden("The approval code is invalid, expired, already used, or not issued for this refund.", code: "INVALID_APPROVAL_CODE", traceId: traceId), statusCode: StatusCodes.Status403Forbidden)
        };

    private static async Task<IResult> RescheduleBooking(
        Guid id,
        RescheduleBookingRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return Results.NotFound(ErrorResponse.NotFound("Booking could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == booking.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!guard.OwnsCenter(hospital))
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");

        if (string.Equals(currentUser.Role, Roles.Reception, StringComparison.OrdinalIgnoreCase) &&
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

        if (newSlot.DoctorUserId != booking.DoctorUserId)
            return Results.Conflict(ErrorResponse.Conflict("A booking can only be rescheduled to another slot of the same doctor.", code: "DOCTOR_MISMATCH", traceId: httpContext.TraceIdentifier));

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

        // A slot in the past is never reopened for booking.
        if (oldSlotId.HasValue)
        {
            await db.ScheduleSlots
                .Where(s => s.Id == oldSlotId.Value && !s.IsDeleted && s.StartAtUtc > now)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Status, HospitalSlotStatus.Available), ct);
        }

        // The queue number belongs to a center, department and day; moving to another day or department draws a new one.
        int? newQueueNumber = null;
        if (newSlot.DepartmentId != booking.DepartmentId || newSlot.StartAtUtc.UtcDateTime.Date != booking.ScheduledStartUtc.UtcDateTime.Date)
            newQueueNumber = await ScheduleConcurrency.NextQueueNumberAsync(db, newSlot.HospitalCenterId, newSlot.DepartmentId, newSlot.StartAtUtc, ct);

        booking.Reschedule(newSlot.Id, newSlot.StartAtUtc, newSlot.EndAtUtc, newSlot.DepartmentId, newQueueNumber);

        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.Rescheduled,
            currentUser.UserId.Value,
            currentUser.Role ?? SystemActor.UnknownRole,
            previousSlotId: oldSlotId,
            newSlotId: newSlot.Id,
            previousStartUtc: oldStart,
            newStartUtc: newSlot.StartAtUtc,
            notes: request.Reason.Trim()));

        db.AddIntegrationEvent(new BookingRescheduledIntegrationEvent(
            booking.Id,
            booking.PatientId,
            booking.HospitalCenterId,
            oldStart,
            newSlot.StartAtUtc,
            request.Reason.Trim(),
            DateTimeOffset.UtcNow));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await events.FlushPendingAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            hospital.TenantId,
            ModuleNames.HospitalBookings,
            nameof(HospitalBooking),
            booking.Id.ToString(),
            "RescheduleHospitalBooking",
            JsonSerializer.Serialize(new { ScheduleSlotId = oldSlotId, ScheduledStartUtc = oldStart }),
            JsonSerializer.Serialize(new { ScheduleSlotId = newSlot.Id, ScheduledStartUtc = newSlot.StartAtUtc }),
            request.Reason.Trim(),
            ct);

        var enriched = await EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> SwapBookings(
        SwapBookingsRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var first = await db.Bookings.FirstOrDefaultAsync(b => b.Id == request.FirstBookingId && !b.IsDeleted, ct);
        var second = await db.Bookings.FirstOrDefaultAsync(b => b.Id == request.SecondBookingId && !b.IsDeleted, ct);

        if (first is null || second is null ||
            !await guard.OwnsCenterAsync(first.HospitalCenterId, ct) ||
            !await guard.OwnsCenterAsync(second.HospitalCenterId, ct))
        {
            return Results.NotFound(ErrorResponse.NotFound("One or both bookings could not be found.", code: "BOOKING_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        }

        if (first.HospitalCenterId != second.HospitalCenterId)
            return Results.Conflict(ErrorResponse.Conflict("Both bookings must belong to the same hospital center to be swapped.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        if (first.DoctorUserId != second.DoctorUserId)
            return Results.Conflict(ErrorResponse.Conflict("Only bookings of the same doctor can be swapped.", code: "DOCTOR_MISMATCH", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == first.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (string.Equals(currentUser.Role, Roles.Reception, StringComparison.OrdinalIgnoreCase) &&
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

        // Swapping exchanges positions too, so each queue number stays unique for its center, department and day.
        var firstQueue = first.QueueNumber;
        var firstDepartment = first.DepartmentId;
        first.Reschedule(secondSlotId, secondStart, secondEnd, second.DepartmentId, second.QueueNumber);
        second.Reschedule(firstSlotId, firstStart, firstEnd, firstDepartment, firstQueue);

        var reason = request.Reason.Trim();

        db.BookingHistories.AddRange(
            BookingHistory.Create(first.Id, BookingHistoryAction.Swapped, currentUser.UserId.Value, currentUser.Role ?? SystemActor.UnknownRole, firstSlotId, secondSlotId, firstStart, secondStart, second.Id, reason),
            BookingHistory.Create(second.Id, BookingHistoryAction.Swapped, currentUser.UserId.Value, currentUser.Role ?? SystemActor.UnknownRole, secondSlotId, firstSlotId, secondStart, firstStart, first.Id, reason));

        db.AddIntegrationEvent(new BookingsSwappedIntegrationEvent(
            first.Id,
            first.PatientId,
            second.Id,
            second.PatientId,
            first.HospitalCenterId,
            reason,
            DateTimeOffset.UtcNow));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await events.FlushPendingAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            hospital.TenantId,
            ModuleNames.HospitalBookings,
            nameof(HospitalBooking),
            first.Id.ToString(),
            "SwapHospitalBookings",
            JsonSerializer.Serialize(new { FirstBookingId = first.Id, FirstStartUtc = firstStart, SecondBookingId = second.Id, SecondStartUtc = secondStart }),
            JsonSerializer.Serialize(new { FirstBookingId = first.Id, FirstStartUtc = secondStart, SecondBookingId = second.Id, SecondStartUtc = firstStart }),
            reason,
            ct);

        var enriched = await EnrichBookingsAsync([first, second], db, userLookup, ct);
        return Results.Ok(enriched);
    }


    private static readonly TimeSpan NoShowGracePeriod = TimeSpan.FromMinutes(10);

    // Inside the walk-in transaction: a free follow-up waives the fee, a payment taken at the desk joins the cashier's open
    // drawer, and the branch's next gapless receipt number is drawn (a provisional offline reference is kept beside it).
    private static async Task PrepareDeskPaymentAsync(
        HospitalBookingsDbContext db,
        HospitalBooking booking,
        FollowUpEligibility? followUp,
        Guid? shiftId,
        string? provisionalReceiptReference,
        CancellationToken ct)
    {
        if (followUp is { Eligible: true, OriginalBookingId: { } originalBookingId })
            booking.ApplyFreeFollowUp(originalBookingId);
        if (shiftId is { } openShiftId)
            booking.AttachToCashDrawerShift(openShiftId);
        await FrontDeskSequences.AssignReceiptAsync(db, booking, provisionalReceiptReference, ct);
    }

    // A paid waitlist offer is booked: the entry leaves the waitlist in the same transaction as the confirmation.
    private static Task<int> MarkWaitlistOfferBookedAsync(HospitalBookingsDbContext db, Guid bookingId, DateTimeOffset now, CancellationToken ct)
        => db.WaitlistEntries
            .Where(w => w.OfferedBookingId == bookingId && w.Status == WaitlistStatus.Offered)
            .ExecuteUpdateAsync(setters => setters.SetProperty(w => w.Status, WaitlistStatus.Booked).SetProperty(w => w.UpdatedAt, now), ct);

    private static IResult FollowUpNotEligible(HttpContext httpContext)
        => Results.Conflict(ErrorResponse.Conflict(
            "The patient has no completed visit with this doctor inside the doctor's free follow-up window, or its free follow-up was already used.",
            code: "FOLLOW_UP_NOT_ELIGIBLE",
            traceId: httpContext.TraceIdentifier));

    private static string GenerateBookingNumber()
        => $"HB-{DateTimeOffset.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    internal static async Task<IReadOnlyList<BookingResponse>> EnrichBookingsAsync(
        IReadOnlyList<HospitalBooking> bookings,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        CancellationToken ct,
        bool includePatientNotes = false,
        bool includePersonalData = true)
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

        var patientNames = includePersonalData
            ? await userLookup.GetPatientNamesByIdsAsync(patientIds, ct)
            : new Dictionary<Guid, string>();

        // Queue numbers are tickets and keep gaps when bookings are cancelled; the position counts only active bookings
        // of the same center, department and UTC day ahead of this one.
        var dayFrom = bookings.Min(b => b.ScheduledStartUtc.UtcDateTime.Date);
        var dayTo = bookings.Max(b => b.ScheduledStartUtc.UtcDateTime.Date).AddDays(1);
        var rangeStart = new DateTimeOffset(dayFrom, TimeSpan.Zero);
        var rangeEnd = new DateTimeOffset(dayTo, TimeSpan.Zero);
        var activeQueues = (await db.Bookings
                .AsNoTracking()
                .Where(b => hospitalIds.Contains(b.HospitalCenterId) &&
                            departmentIds.Contains(b.DepartmentId) &&
                            !b.IsDeleted &&
                            b.Status != BookingStatus.Cancelled &&
                            b.Status != BookingStatus.NoShow &&
                            b.ScheduledStartUtc >= rangeStart &&
                            b.ScheduledStartUtc < rangeEnd)
                .Select(b => new { b.HospitalCenterId, b.DepartmentId, b.ScheduledStartUtc, b.QueueNumber })
                .ToListAsync(ct))
            .GroupBy(b => (b.HospitalCenterId, b.DepartmentId, b.ScheduledStartUtc.UtcDateTime.Date))
            .ToDictionary(g => g.Key, g => g.Select(b => b.QueueNumber).OrderBy(n => n).ToList());

        int? QueuePosition(HospitalBooking b)
        {
            if (b.Status is BookingStatus.Cancelled or BookingStatus.NoShow ||
                !activeQueues.TryGetValue((b.HospitalCenterId, b.DepartmentId, b.ScheduledStartUtc.UtcDateTime.Date), out var numbers))
                return null;
            return numbers.Count(n => n < b.QueueNumber) + 1;
        }

        var careTeams = await CareTeamEndpoints.LoadOpenCareTeamsAsync(db, userLookup, bookings.Select(b => b.Id).ToList(), ct);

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
            includePersonalData ? b.ReferralNotes : null,
            includePersonalData ? b.CancellationReason : null,
            b.CancelledAtUtc,
            includePatientNotes ? b.PatientNotes : null,
            QueuePosition(b),
            careTeams.GetValueOrDefault(b.Id) ?? [],
            b.ReceiptNumber,
            b.ProvisionalReceiptReference,
            b.CalledInAtUtc,
            b.AttendanceConfirmedAtUtc,
            b.IsFreeFollowUp,
            b.FollowUpOfBookingId,
            b.CashDrawerShiftId,
            b.RefundedAtUtc)).ToList();
    }
}
