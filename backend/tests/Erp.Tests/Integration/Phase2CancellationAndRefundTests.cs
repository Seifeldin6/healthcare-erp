using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Erp.SharedKernel.Interfaces;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class Phase2CancellationAndRefundTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public Phase2CancellationAndRefundTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PatientCancellation_Over24Hours_ReleasesSlot_And_TenantAdminApprovesRefundIdempotently()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);
        var adminLogin = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local");
        var adminClient = TestAuthHelper.CreateAuthenticatedClient(_factory, adminLogin.AccessToken);

        // 1. Hospital booking >= 24h in future
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(10, 300));
        var start = new DateTimeOffset(day.Year, day.Month, day.Day, Random.Shared.Next(8, 18), 0, 0, TimeSpan.Zero);

        var slotsRes = await adminClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                HospitalBookingsDbSeeder.DefaultHospitalCenterId,
                HospitalBookingsDbSeeder.DefaultCardiologyDepartmentId,
                CoreDbSeeder.DefaultHospitalDoctorUserId,
                "Dr. Tarek Mansour, MD",
                "Cardiology",
                start,
                start.AddMinutes(30),
                200.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotsRes.StatusCode);
        var slot = (await slotsRes.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        var bookRes = await patientClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slot.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, bookRes.StatusCode);
        var booking = await bookRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(booking);

        // Patient cancels >= 24h before appointment
        var cancelRes = await patientClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/cancel",
            new CancelBookingRequest(CancellationReason: "Schedule conflict 48+ hours ahead"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);
        var cancelledBooking = await cancelRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(cancelledBooking);
        Assert.Equal("Cancelled", cancelledBooking.Status);
        Assert.Equal("RefundPending", cancelledBooking.PaymentStatus);

        // Slot is released back to Available
        var availableSlots = await patientClient.GetFromJsonAsync<PagedResult<ScheduleSlotResponse>>(
            $"/api/hospital-bookings/schedules/slots?hospitalCenterId={HospitalBookingsDbSeeder.DefaultHospitalCenterId}&doctorUserId={CoreDbSeeder.DefaultHospitalDoctorUserId}&pageNumber=1&pageSize=100",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(availableSlots);
        Assert.Contains(availableSlots.Items, s => s.Id == slot.Id && s.Status == "Available");

        // Duplicate cancellation must fail with ALREADY_CANCELLED
        var dupCancelRes = await patientClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/cancel",
            new CancelBookingRequest(CancellationReason: "Second cancel attempt"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, dupCancelRes.StatusCode);
        Assert.Equal("ALREADY_CANCELLED", (await dupCancelRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);

        // SuperAdmin can inspect RefundPending payments (read-only), and POST approve-refund is removed
        var pendingList = await saClient.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/admin/payments?status=RefundPending&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(pendingList);
        var payment = Assert.Single(pendingList.Items, p => p.ReferenceEntityId == booking.Id);

        var removedSuperAdminApproveRes = await saClient.PostAsJsonAsync(
            $"/api/admin/payments/{payment.Id}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Removed endpoint"),
            TestAuthHelper.JsonOptions);
        Assert.True(removedSuperAdminApproveRes.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);

        // TenantAdmin lists their tenant's RefundPending payments and approves refund
        var tenantPendingList = await adminClient.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/tenant/payments?status=RefundPending&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(tenantPendingList);
        Assert.Contains(tenantPendingList.Items, p => p.Id == payment.Id);

        var approveRes = await adminClient.PostAsJsonAsync(
            $"/api/tenant/payments/{payment.Id}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Approved per 24h policy"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        var refunded = await approveRes.Content.ReadFromJsonAsync<AdminPaymentEndpoints.AdminPaymentResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(refunded);
        Assert.Equal("Refunded", refunded.Status);
        Assert.False(string.IsNullOrWhiteSpace(refunded.RefundReferenceId));
        Assert.Equal(adminLogin.UserId, refunded.RefundApprovedByUserId);

        // Booking PaymentStatus synchronized to Refunded
        var refreshedBooking = await patientClient.GetFromJsonAsync<BookingDetailResponse>(
            $"/api/hospital-bookings/bookings/{booking.Id}",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(refreshedBooking);
        Assert.Equal("Refunded", refreshedBooking.Booking.PaymentStatus);

        // Second approve-refund call must be idempotently rejected
        var secondApproveRes = await adminClient.PostAsJsonAsync(
            $"/api/tenant/payments/{payment.Id}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Duplicate click"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, secondApproveRes.StatusCode);
        Assert.Equal("PAYMENT_ALREADY_REFUNDED", (await secondApproveRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);
    }

    [Fact]
    public async Task PatientCancellation_Under24Hours_NoRefund_While_ProviderCancellation_FullRefund()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);
        var pharmLogin = await TestAuthHelper.LoginAsync(rootClient, "consultant@erp.local");
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, pharmLogin.AccessToken);

        // Create two non-overlapping consultation slots < 24h in the future
        var (slot1Start, slot2Start) = await FindTwoFreeConsultationWindowsUnder24HoursAsync(_factory);

        var s1Res = await consultantClient.PostAsJsonAsync(
            "/api/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(slot1Start, slot1Start.AddMinutes(30)),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, s1Res.StatusCode);
        var slot1 = (await s1Res.Content.ReadFromJsonAsync<List<ConsultantEndpoints.AvailabilitySlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        var s2Res = await consultantClient.PostAsJsonAsync(
            "/api/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(slot2Start, slot2Start.AddMinutes(30)),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, s2Res.StatusCode);
        var slot2 = (await s2Res.Content.ReadFromJsonAsync<List<ConsultantEndpoints.AvailabilitySlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        // Book, accept, and pay consultation #1 (patient will cancel < 24h -> NO refund)
        var c1 = await CreateAcceptAndPayConsultationAsync(patientClient, consultantClient, ConsultationsDbSeeder.DefaultConsultantProfileId, slot1.Id);
        // Book, accept, and pay consultation #2 (consultant will cancel < 24h -> FULL refund)
        var c2 = await CreateAcceptAndPayConsultationAsync(patientClient, consultantClient, ConsultationsDbSeeder.DefaultConsultantProfileId, slot2.Id);

        var patientCancelRes = await patientClient.PostAsJsonAsync(
            $"/api/consultations/{c1.Id}/cancel",
            new ConsultationEndpoints.CancelConsultationRequest("Last minute change"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, patientCancelRes.StatusCode);

        var providerCancelRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{c2.Id}/cancel",
            new ConsultationEndpoints.CancelConsultationRequest("Provider emergency"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, providerCancelRes.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var p1 = await coreDb.Payments.AsNoTracking().FirstAsync(p => p.ReferenceEntityId == c1.Id);
        var p2 = await coreDb.Payments.AsNoTracking().FirstAsync(p => p.ReferenceEntityId == c2.Id);

        Assert.Equal(PaymentStatus.Paid, p1.Status);
        Assert.Equal(PaymentStatus.RefundPending, p2.Status);

        var noRefundAudit = await coreDb.AuditLogs.AsNoTracking()
            .FirstOrDefaultAsync(a => a.EntityId == p1.Id.ToString() && a.ActionType == AuditActionType.NoRefundCancellation);
        Assert.NotNull(noRefundAudit);

        // Consultant can approve refund for provider-cancelled p2
        var approveRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/payments/{p2.Id}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Provider cancelled"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
    }

    [Fact]
    public async Task WalkInCancellation_SetsRefundedAtDesk_And_CannotCancelCompleted()
    {
        var rootClient = _factory.CreateClient();
        var adminLogin = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local");
        var adminClient = TestAuthHelper.CreateAuthenticatedClient(_factory, adminLogin.AccessToken);
        var receptionLogin = await TestAuthHelper.LoginAsync(rootClient, "reception@erp.local");
        var receptionClient = TestAuthHelper.CreateAuthenticatedClient(_factory, receptionLogin.AccessToken);
        var doctorLogin = await TestAuthHelper.LoginAsync(rootClient, "doctor@erp.local");
        var doctorClient = TestAuthHelper.CreateAuthenticatedClient(_factory, doctorLogin.AccessToken);

        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(310, 600));
        var start = new DateTimeOffset(day.Year, day.Month, day.Day, Random.Shared.Next(8, 18), 0, 0, TimeSpan.Zero);

        var slotsRes = await adminClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                HospitalBookingsDbSeeder.DefaultHospitalCenterId,
                HospitalBookingsDbSeeder.DefaultCardiologyDepartmentId,
                CoreDbSeeder.DefaultHospitalDoctorUserId,
                "Dr. Tarek Mansour, MD",
                "Cardiology",
                start,
                start.AddMinutes(60),
                150.00m,
                30),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotsRes.StatusCode);
        var slots = await slotsRes.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(slots);

        // Walk-in 1: cancelled -> RefundedAtDesk, zero Core Payment row
        var walkIn1Res = await receptionClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(CoreDbSeeder.DefaultPatientId, BookingPaymentMethod.Cash, slots[0].Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, walkIn1Res.StatusCode);
        var walkIn1 = await walkIn1Res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(walkIn1);

        var cancelWalkInRes = await receptionClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{walkIn1.Id}/cancel",
            new CancelBookingRequest(CancellationReason: "Patient requested cash refund at desk"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancelWalkInRes.StatusCode);
        var cancelledWalkIn = await cancelWalkInRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(cancelledWalkIn);
        Assert.Equal("Cancelled", cancelledWalkIn.Status);

        // The default tenant uses "TenantAdmin only": Reception's cancellation leaves the desk refund pending approval
        Assert.Equal("RefundPending", cancelledWalkIn.PaymentStatus);
        var receptionRefund = await receptionClient.PostAsync($"/api/hospital-bookings/bookings/{walkIn1.Id}/desk-refund", null);
        Assert.Equal(HttpStatusCode.Forbidden, receptionRefund.StatusCode);
        Assert.Equal("REFUND_APPROVAL_NOT_PERMITTED", (await receptionRefund.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);

        var adminRefund = await adminClient.PostAsync($"/api/hospital-bookings/bookings/{walkIn1.Id}/desk-refund", null);
        Assert.Equal(HttpStatusCode.OK, adminRefund.StatusCode);
        Assert.Equal("RefundedAtDesk", (await adminRefund.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!.PaymentStatus);
        var secondRefund = await adminClient.PostAsync($"/api/hospital-bookings/bookings/{walkIn1.Id}/desk-refund", null);
        Assert.Equal(HttpStatusCode.Conflict, secondRefund.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.False(await coreDb.Payments.AsNoTracking().AnyAsync(p => p.ReferenceEntityId == walkIn1.Id));
        }

        // Walk-in 2: completed -> CANNOT_CANCEL_COMPLETED
        var walkIn2Res = await receptionClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(CoreDbSeeder.DefaultPatientId, BookingPaymentMethod.Card, slots[1].Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, walkIn2Res.StatusCode);
        var walkIn2 = await walkIn2Res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(walkIn2);

        var visitRes = await doctorClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{walkIn2.Id}/visit",
            new CompleteVisitRequest("Routine checkup"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, visitRes.StatusCode);

        var cancelCompletedRes = await receptionClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{walkIn2.Id}/cancel",
            new CancelBookingRequest(CancellationReason: "Too late"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, cancelCompletedRes.StatusCode);
        Assert.Equal("CANNOT_CANCEL_COMPLETED", (await cancelCompletedRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);
    }

    [Fact]
    public async Task PaymentConfirmationFailure_TransitionsToRequiresManualReview_And_AllowsAdminRefund()
    {
        var spy = new SpyPaymentGateway();
        await using var spyFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IPaymentGateway>(spy)));
        var rootClient = spyFactory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(spyFactory, saLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(spyFactory, patientLogin.AccessToken);
        var pharmLogin = await TestAuthHelper.LoginAsync(rootClient, "consultant@erp.local");
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(spyFactory, pharmLogin.AccessToken);

        var slotDay = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(2701, 3200));
        var slotStart = new DateTimeOffset(slotDay.Year, slotDay.Month, slotDay.Day, Random.Shared.Next(9, 20), 0, 0, TimeSpan.Zero);

        var slotRes = await consultantClient.PostAsJsonAsync(
            "/api/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(slotStart, slotStart.AddMinutes(30)),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotRes.StatusCode);
        var slot = (await slotRes.Content.ReadFromJsonAsync<List<ConsultantEndpoints.AvailabilitySlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        var createRes = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Slot race test", true, AvailabilitySlotId: slot.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var consultation = await createRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(consultation);

        var acceptRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{consultation.Id}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(150.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, acceptRes.StatusCode);

        // Another request claims the slot while the gateway is capturing the charge (after all pre-charge checks passed).
        spy.OnConfirmed = async _ =>
        {
            using var scope = spyFactory.Services.CreateScope();
            var consultDb = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            await consultDb.AvailabilitySlots
                .Where(s => s.Id == slot.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, SlotStatus.Booked)
                    .SetProperty(x => x.ConsultationId, Guid.NewGuid()));
        };

        var payRes = await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, 150.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, payRes.StatusCode);
        var payErr = await payRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal("PAYMENT_REQUIRES_MANUAL_REVIEW", payErr?.Code);

        // Payment appears in SuperAdmin RequiresManualReview queue and can be refunded
        var reviewList = await saClient.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/admin/payments?status=RequiresManualReview&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(reviewList);
        var flaggedPayment = Assert.Single(reviewList.Items, p => p.ReferenceEntityId == consultation.Id);
        Assert.False(string.IsNullOrWhiteSpace(flaggedPayment.ManualReviewReason));

        var refundRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/payments/{flaggedPayment.Id}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Slot lost before confirmation"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, refundRes.StatusCode);
        var refunded = await refundRes.Content.ReadFromJsonAsync<AdminPaymentEndpoints.AdminPaymentResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal("Refunded", refunded?.Status);

        // One captured charge, kept (never deleted) and refunded with the payment id as idempotency key
        Assert.Equal(1, spy.CreateIntentCalls);
        Assert.Contains(flaggedPayment.Id.ToString(), spy.RefundIdempotencyKeys);

        var detail = await patientClient.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>(
            $"/api/consultations/{consultation.Id}", TestAuthHelper.JsonOptions);
        Assert.NotNull(detail!.Consultation.RefundedAtUtc);
    }

    [Fact]
    public async Task ExpiredHospitalSlotCleanupService_ReleasesExpiredHoldAndCancelsPendingBooking()
    {
        var rootClient = _factory.CreateClient();
        var adminLogin = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local");
        var adminClient = TestAuthHelper.CreateAuthenticatedClient(_factory, adminLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);

        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(601, 900));
        var start = new DateTimeOffset(day.Year, day.Month, day.Day, Random.Shared.Next(8, 18), 0, 0, TimeSpan.Zero);

        var slotsRes = await adminClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                HospitalBookingsDbSeeder.DefaultHospitalCenterId,
                HospitalBookingsDbSeeder.DefaultCardiologyDepartmentId,
                CoreDbSeeder.DefaultHospitalDoctorUserId,
                "Dr. Tarek Mansour, MD",
                "Cardiology",
                start,
                start.AddMinutes(30),
                180.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotsRes.StatusCode);
        var slot = (await slotsRes.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        // Patient holds the slot
        var holdRes = await patientClient.PostAsync($"/api/hospital-bookings/schedules/slots/{slot.Id}/hold", null);
        Assert.Equal(HttpStatusCode.OK, holdRes.StatusCode);
        var heldSlot = await holdRes.Content.ReadFromJsonAsync<ScheduleSlotResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(heldSlot);
        Assert.Equal("Held", heldSlot.Status);
        Assert.NotNull(heldSlot.HeldUntilUtc);

        // Expire the hold timestamp in DB and run cleanup worker
        using var scope = _factory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();

        await hospitalDb.ScheduleSlots
            .Where(s => s.Id == slot.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.HeldUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-2)));

        var cleanupService = scope.ServiceProvider.GetServices<IHostedService>()
            .OfType<ExpiredHospitalSlotCleanupService>()
            .Single();

        var released = await cleanupService.ReleaseExpiredHoldsAsync(CancellationToken.None);
        Assert.True(released >= 1);

        var refreshedSlot = await hospitalDb.ScheduleSlots.AsNoTracking().FirstAsync(s => s.Id == slot.Id);
        Assert.Equal(HospitalSlotStatus.Available, refreshedSlot.Status);
        Assert.Null(refreshedSlot.HeldUntilUtc);
        Assert.Null(refreshedSlot.HeldByPatientId);

        var staleBooking = await hospitalDb.Bookings.AsNoTracking().FirstAsync(b => b.ScheduleSlotId == slot.Id);
        Assert.Equal(BookingStatus.Cancelled, staleBooking.Status);
        Assert.Equal(BookingPaymentStatus.Pending, staleBooking.PaymentStatus);
    }

    private static async Task<(DateTimeOffset First, DateTimeOffset Second)> FindTwoFreeConsultationWindowsUnder24HoursAsync(
        ErpTestWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var consultDb = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();

        var minStart = DateTimeOffset.UtcNow.AddHours(1);
        var maxEnd = DateTimeOffset.UtcNow.AddHours(23);

        var existing = await consultDb.AvailabilitySlots
            .AsNoTracking()
            .Where(s => s.ConsultantProfileId == ConsultationsDbSeeder.DefaultConsultantProfileId
                        && !s.IsDeleted
                        && s.EndAtUtc > minStart
                        && s.StartAtUtc < maxEnd)
            .Select(s => new { s.StartAtUtc, s.EndAtUtc })
            .ToListAsync();

        var free = new List<DateTimeOffset>(2);
        for (var candidate = minStart; candidate.AddMinutes(30) <= maxEnd && free.Count < 2; candidate = candidate.AddMinutes(35))
        {
            var candidateEnd = candidate.AddMinutes(30);
            var overlapsExisting = existing.Any(e => candidate < e.EndAtUtc && candidateEnd > e.StartAtUtc);
            if (!overlapsExisting)
                free.Add(candidate);
        }

        if (free.Count < 2)
            throw new InvalidOperationException("Could not find two free <24h consultation slot windows.");

        return (free[0], free[1]);
    }

    private static async Task<ConsultationEndpoints.ConsultationResponse> CreateAcceptAndPayConsultationAsync(
        HttpClient patientClient,
        HttpClient consultantClient,
        Guid consultantProfileId,
        Guid availabilitySlotId)
    {
        var createRes = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(
                consultantProfileId,
                "Scheduled consultation test",
                true,
                AvailabilitySlotId: availabilitySlotId),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = (await createRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;

        var acceptRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{created.Id}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(150.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, acceptRes.StatusCode);

        var payRes = await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(created.Id, 150.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, payRes.StatusCode);

        return created;
    }
}
