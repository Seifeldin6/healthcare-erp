using System.Net;
using System.Net.Http.Json;
using System.Text;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class PaymentIntegrityTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public PaymentIntegrityTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ConsultationCheckout_RejectsBadRequestsWithoutCharging_AndChargesOnce()
    {
        var (spy, factory) = CreateSpyFactory();
        await using var _ = factory;
        var rootClient = factory.CreateClient();
        var consultantClient = await LoginAsync(factory, rootClient, "consultant@erp.local");
        var (_, patientClient) = await RegisterPatientAsync(factory, rootClient);
        var (_, otherPatientClient) = await RegisterPatientAsync(factory, rootClient);

        var pending = await CreateConsultationAsync(patientClient);
        await AssertErrorAsync(await CheckoutAsync(patientClient, pending.Id, 150m), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        var consultation = await CreateAcceptedConsultationAsync(patientClient, consultantClient, fee: 150m);

        await AssertErrorAsync(await CheckoutAsync(patientClient, consultation.Id, 149.99m), HttpStatusCode.BadRequest, "AMOUNT_MISMATCH");
        await AssertErrorAsync(await CheckoutAsync(patientClient, consultation.Id, 150.01m), HttpStatusCode.BadRequest, "AMOUNT_MISMATCH");
        await AssertErrorAsync(await CheckoutAsync(patientClient, consultation.Id, 150m, "USD"), HttpStatusCode.BadRequest, "CURRENCY_MISMATCH");
        await AssertErrorAsync(await CheckoutAsync(otherPatientClient, consultation.Id, 150m), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertErrorAsync(await CheckoutAsync(patientClient, Guid.NewGuid(), 150m), HttpStatusCode.NotFound, "CONSULTATION_NOT_FOUND");
        Assert.Equal(0, spy.CreateIntentCalls);

        var paid = await CheckoutAsync(patientClient, consultation.Id, 150m, "egp");
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        var paidResult = (await paid.Content.ReadFromJsonAsync<PaymentEndpoints.PaymentCheckoutResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(1, spy.CreateIntentCalls);
        Assert.Equal($"consultation-payment-{paidResult.PaymentId}", Assert.Single(spy.ChargeIdempotencyKeys));

        await AssertErrorAsync(await CheckoutAsync(patientClient, consultation.Id, 150m), HttpStatusCode.Conflict, "PAYMENT_ALREADY_EXISTS");
        Assert.Equal(1, spy.CreateIntentCalls);

        using var scope = factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var payment = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == consultation.Id);
        Assert.Equal(paidResult.PaymentId, payment.Id);
        Assert.Equal(PaymentStatus.Paid, payment.Status);
        Assert.Equal(150m, payment.Amount);
        Assert.Equal("EGP", payment.Currency);
        Assert.Equal("SpyGateway", payment.GatewayProvider);
    }

    // Task 26 (M-07, H-02): a retry after a decline is a new gateway attempt with its own idempotency key (the spy caches
    // a decline per key like a real provider), and a later confirmation failure flags the Paid row, never the old Failed one.
    [Fact]
    public async Task ConsultationCheckout_RetryAfterDecline_UsesNewKey_AndConfirmationFailureFlagsThePaidRow()
    {
        var (spy, factory) = CreateSpyFactory();
        await using var _ = factory;
        var rootClient = factory.CreateClient();
        var consultantClient = await LoginAsync(factory, rootClient, "consultant@erp.local");
        var (_, patientClient) = await RegisterPatientAsync(factory, rootClient);
        var consultation = await CreateAcceptedConsultationAsync(patientClient, consultantClient, fee: 150m);

        spy.DeclineConfirmations = true;
        await AssertErrorAsync(await CheckoutAsync(patientClient, consultation.Id, 150m), HttpStatusCode.Conflict, "PAYMENT_GATEWAY_FAILED");
        spy.DeclineConfirmations = false;

        var paid = await CheckoutAsync(patientClient, consultation.Id, 150m);
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        var paidResult = (await paid.Content.ReadFromJsonAsync<PaymentEndpoints.PaymentCheckoutResponse>(TestAuthHelper.JsonOptions))!;
        var keys = spy.ChargeIdempotencyKeys.ToList();
        Assert.Equal(2, keys.Count);
        Assert.NotEqual(keys[0], keys[1]);
        Assert.Equal($"consultation-payment-{paidResult.PaymentId}", keys[1]);

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<MediatR.IPublisher>().Publish(new Erp.SharedKernel.Events.PaymentConfirmationFailedIntegrationEvent(
                paidResult.PaymentId, "Consultations", consultation.Id, "Payment captured but the consultation expired (test).", DateTimeOffset.UtcNow));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var rows = await coreDb.Payments.AsNoTracking().Where(p => p.ReferenceEntityId == consultation.Id).ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.Equal(PaymentStatus.Failed, rows.Single(p => p.Id != paidResult.PaymentId).Status);
            Assert.Equal(PaymentStatus.RequiresManualReview, rows.Single(p => p.Id == paidResult.PaymentId).Status);
        }
    }

    [Fact]
    public async Task ConsultationCheckout_ConcurrentDoubleSubmit_ChargesOnce()
    {
        var (spy, factory) = CreateSpyFactory();
        await using var _ = factory;
        var rootClient = factory.CreateClient();
        var consultantClient = await LoginAsync(factory, rootClient, "consultant@erp.local");
        var (_, patientClient) = await RegisterPatientAsync(factory, rootClient);
        var consultation = await CreateAcceptedConsultationAsync(patientClient, consultantClient, fee: 150m);

        var responses = await Task.WhenAll(
            CheckoutAsync(patientClient, consultation.Id, 150m),
            CheckoutAsync(patientClient, consultation.Id, 150m));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, spy.CreateIntentCalls);

        using var scope = factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(1, await coreDb.Payments.AsNoTracking().CountAsync(p => p.ReferenceEntityId == consultation.Id));
    }

    [Fact]
    public async Task OnlineBooking_ClaimsSlotBeforeCharging_IgnoresClientPriorityAndCurrency()
    {
        var (spy, factory) = CreateSpyFactory();
        await using var _ = factory;
        var rootClient = factory.CreateClient();
        var adminClient = await LoginAsync(factory, rootClient, "admin@erp.local");
        var (_, patientClient) = await RegisterPatientAsync(factory, rootClient);

        // Retry after the hold expired: rejected before any charge
        var expiredSlot = await CreateDefaultDoctorSlotAsync(factory, adminClient);
        Assert.Equal(HttpStatusCode.OK, (await patientClient.PostAsync($"/api/hospital-bookings/schedules/slots/{expiredSlot.Id}/hold", null)).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            await hospitalDb.ScheduleSlots
                .Where(s => s.Id == expiredSlot.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.HeldUntilUtc, (DateTimeOffset?)DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        await AssertErrorAsync(await BookOnlineRawAsync(patientClient, expiredSlot.Id), HttpStatusCode.Conflict, "SLOT_UNAVAILABLE");
        Assert.Equal(0, spy.CreateIntentCalls);
        await AssertNoPaymentsForSlotAsync(factory, expiredSlot.Id);

        // Declined charge: slot released, booking cancelled, nothing recorded
        var slot = await CreateDefaultDoctorSlotAsync(factory, adminClient);
        spy.DeclineConfirmations = true;
        await AssertErrorAsync(await BookOnlineRawAsync(patientClient, slot.Id), HttpStatusCode.Conflict, "PAYMENT_GATEWAY_FAILED");
        await AssertNoPaymentsForSlotAsync(factory, slot.Id);
        using (var scope = factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            Assert.Equal(HospitalSlotStatus.Available, (await hospitalDb.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).Status);
            Assert.All(await hospitalDb.Bookings.AsNoTracking().Where(b => b.ScheduleSlotId == slot.Id).ToListAsync(),
                b => Assert.Equal(BookingStatus.Cancelled, b.Status));
        }

        // Successful booking: client priority and currency ignored, patient notes kept, one charge recorded once
        spy.DeclineConfirmations = false;
        var callsBefore = spy.CreateIntentCalls;
        var created = await BookOnlineRawAsync(patientClient, slot.Id, priority: "Emergency", currency: "USD", patientNotes: "Chest tightness when climbing stairs");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var booking = (await created.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Normal", booking.Priority);
        Assert.Equal("EGP", booking.Currency);
        Assert.Equal("Paid", booking.PaymentStatus);
        Assert.Equal("Chest tightness when climbing stairs", booking.PatientNotes);
        Assert.Equal(callsBefore + 1, spy.CreateIntentCalls);
        Assert.Equal($"hospital-booking-{booking.Id}", spy.ChargeIdempotencyKeys.Last());

        using (var scope = factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var payment = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == booking.Id);
            Assert.Equal("EGP", payment.Currency);
            Assert.Equal("SpyGateway", payment.GatewayProvider);
            Assert.StartsWith("spy_txn_", payment.GatewayTransactionId);
        }

        // Reception and TenantAdmin never see the patient's condition text
        var adminView = await adminClient.GetFromJsonAsync<BookingDetailResponse>($"/api/hospital-bookings/bookings/{booking.Id}", TestAuthHelper.JsonOptions);
        Assert.Null(adminView!.Booking.PatientNotes);
        var patientView = await patientClient.GetFromJsonAsync<BookingDetailResponse>($"/api/hospital-bookings/bookings/{booking.Id}", TestAuthHelper.JsonOptions);
        Assert.Equal("Chest tightness when climbing stairs", patientView!.Booking.PatientNotes);
    }

    [Fact]
    public async Task HospitalRefund_PassesPaymentIdAsIdempotencyKey()
    {
        var (spy, factory) = CreateSpyFactory();
        await using var _ = factory;
        var rootClient = factory.CreateClient();
        var adminClient = await LoginAsync(factory, rootClient, "admin@erp.local");
        var (_, patientClient) = await RegisterPatientAsync(factory, rootClient);

        var slot = await CreateDefaultDoctorSlotAsync(factory, adminClient);
        var created = await BookOnlineRawAsync(patientClient, slot.Id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var booking = (await created.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;

        Assert.Equal(HttpStatusCode.OK, (await patientClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/cancel", new CancelBookingRequest("Plans changed"), TestAuthHelper.JsonOptions)).StatusCode);

        Guid paymentId;
        using (var scope = factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            paymentId = (await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == booking.Id)).Id;
        }

        var approve = await adminClient.PostAsJsonAsync(
            $"/api/tenant/payments/{paymentId}/approve-refund", new RefundEndpoints.ApproveRefundRequest("Cancelled 24h+ ahead"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        Assert.Equal(1, spy.RefundCalls);
        Assert.Equal(paymentId.ToString(), Assert.Single(spy.RefundIdempotencyKeys));
    }

    [Fact]
    public async Task StuckRefund_IsSweptToManualReview_AndTenantAdminNotified()
    {
        var paymentId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var payment = Payment.Create(
                paymentId,
                CoreDbSeeder.DefaultPatientId,
                CoreDbSeeder.DefaultTenantId,
                Guid.NewGuid(),
                "HospitalBookings",
                120m,
                "EGP",
                "MockGateway",
                $"stuck_txn_{Guid.NewGuid():N}");
            payment.MarkAsPaid(payment.GatewayTransactionId!);
            coreDb.Payments.Add(payment);
            await coreDb.SaveChangesAsync();

            await coreDb.Payments
                .Where(p => p.Id == paymentId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.Status, PaymentStatus.Refunding)
                    .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow.AddHours(-2)));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<StuckRefundSweeper>().SweepAsync(CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var swept = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
            Assert.Equal(PaymentStatus.RequiresManualReview, swept.Status);
            Assert.False(string.IsNullOrWhiteSpace(swept.ManualReviewReason));
            Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a =>
                a.EntityId == paymentId.ToString() && a.ActionType == AuditActionType.PaymentRequiresManualReview));
            var stuckNotifications = await coreDb.Notifications.AsNoTracking()
                .Where(n => n.RecipientUserId == CoreDbSeeder.DefaultAdminUserId && n.Type == "REFUND_STUCK")
                .Select(n => n.MetadataJson)
                .ToListAsync();
            Assert.Contains(stuckNotifications, json => json != null && json.Contains(paymentId.ToString()));
        }
    }

    [Fact]
    public async Task MockPay_IsNotMappedOutsideDevelopment()
    {
        await using var staging = _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Staging"));
        var client = staging.CreateClient();

        var mockPay = await client.PostAsJsonAsync("/api/core/payments/mock-pay", new PaymentEndpoints.PaymentCheckoutRequest(Guid.NewGuid(), 10m), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, mockPay.StatusCode);

        var checkout = await client.PostAsJsonAsync("/api/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(Guid.NewGuid(), 10m), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, checkout.StatusCode);

        var devMockPay = await _factory.CreateClient().PostAsJsonAsync("/api/core/payments/mock-pay", new PaymentEndpoints.PaymentCheckoutRequest(Guid.NewGuid(), 10m), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, devMockPay.StatusCode);

        // Task 26 (L-06): outside Development no gateway is registered, so a signed-in checkout answers 503, not 500.
        var (_, patientClient) = await RegisterPatientAsync(staging, client);
        await AssertErrorAsync(await CheckoutAsync(patientClient, Guid.NewGuid(), 10m), HttpStatusCode.ServiceUnavailable, "PAYMENTS_UNAVAILABLE");
        await AssertErrorAsync(await BookOnlineRawAsync(patientClient, Guid.NewGuid()), HttpStatusCode.ServiceUnavailable, "PAYMENTS_UNAVAILABLE");
    }

    private (SpyPaymentGateway Spy, WebApplicationFactory<Program> Factory) CreateSpyFactory()
    {
        var spy = new SpyPaymentGateway();
        var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IPaymentGateway>(spy)));
        return (spy, factory);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal(code, error?.Code);
    }

    private static Task<HttpResponseMessage> CheckoutAsync(HttpClient patientClient, Guid consultationId, decimal amount, string? currency = null)
        => patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultationId, amount, currency),
            TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> BookOnlineRawAsync(HttpClient patientClient, Guid slotId, string? priority = null, string? currency = null, string? patientNotes = null)
    {
        var body = new Dictionary<string, object?> { ["scheduleSlotId"] = slotId };
        if (priority is not null) body["priority"] = priority;
        if (currency is not null) body["currency"] = currency;
        if (patientNotes is not null) body["patientNotes"] = patientNotes;
        return patientClient.PostAsJsonAsync("/api/hospital-bookings/bookings/online", body);
    }

    private static async Task AssertNoPaymentsForSlotAsync(WebApplicationFactory<Program> factory, Guid slotId)
    {
        using var scope = factory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var bookingIds = await hospitalDb.Bookings.AsNoTracking().Where(b => b.ScheduleSlotId == slotId).Select(b => b.Id).ToListAsync();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.False(await coreDb.Payments.AsNoTracking().AnyAsync(p => bookingIds.Contains(p.ReferenceEntityId)));
    }

    private static async Task<ConsultationEndpoints.ConsultationResponse> CreateConsultationAsync(HttpClient patientClient)
    {
        var res = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Persistent cough", true),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static async Task<ConsultationEndpoints.ConsultationResponse> CreateAcceptedConsultationAsync(HttpClient patientClient, HttpClient consultantClient, decimal fee)
    {
        var consultation = await CreateConsultationAsync(patientClient);
        var accept = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{consultation.Id}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(Fee: fee),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        return consultation;
    }

    private static async Task<ScheduleSlotResponse> CreateDefaultDoctorSlotAsync(WebApplicationFactory<Program> factory, HttpClient adminClient)
    {
        DateTimeOffset start;
        using (var scope = factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            while (true)
            {
                var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(9100, 12000));
                start = new DateTimeOffset(day.Year, day.Month, day.Day, Random.Shared.Next(8, 18), 0, 0, TimeSpan.Zero);
                var end = start.AddMinutes(30);
                var overlaps = await hospitalDb.ScheduleSlots.AsNoTracking().AnyAsync(s =>
                    s.DoctorUserId == CoreDbSeeder.DefaultHospitalDoctorUserId && !s.IsDeleted && s.StartAtUtc < end && s.EndAtUtc > start);
                if (!overlaps)
                    break;
            }
        }

        var res = await adminClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                HospitalBookingsDbSeeder.DefaultHospitalCenterId,
                HospitalBookingsDbSeeder.DefaultCardiologyDepartmentId,
                CoreDbSeeder.DefaultHospitalDoctorUserId,
                "Dr. Tarek Mansour, MD",
                "Cardiology",
                start,
                start.AddMinutes(30),
                175m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!.Single();
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, HttpClient rootClient, string email)
        => TestAuthHelper.CreateAuthenticatedClient(factory, (await TestAuthHelper.LoginAsync(rootClient, email)).AccessToken);

    private static async Task<(Guid PatientId, HttpClient Client)> RegisterPatientAsync(WebApplicationFactory<Program> factory, HttpClient rootClient)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var payload = $$"""
        {
          "email": "pay.patient.{{suffix}}@erp.local",
          "phoneNumber": "+2016{{Random.Shared.Next(10000000, 99999999)}}",
          "password": "Password123!",
          "fullName": "Payment Patient {{suffix}}",
          "nationalId": "29{{Random.Shared.NextInt64(100000000000, 999999999999)}}",
          "dateOfBirth": "1985-03-12",
          "gender": "Female",
          "bloodType": "OPositive",
          "weightKg": 64.0,
          "heightCm": 168.0
        }
        """;

        var res = await rootClient.PostAsync("/api/core/auth/register-patient", new StringContent(payload, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        var reg = (await res.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(TestAuthHelper.JsonOptions))!;
        return (reg.PatientId, TestAuthHelper.CreateAuthenticatedClient(factory, reg.Token));
    }
}
