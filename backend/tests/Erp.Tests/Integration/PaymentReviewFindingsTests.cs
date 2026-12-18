using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Messaging;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

// Task 26: final review findings H-01 and M-06 (payments).
[Collection("IntegrationTests")]
public class PaymentReviewFindingsTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public PaymentReviewFindingsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CancelDuringInFlightCharge_IsRefused_AndTheChargeConfirms()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1))[0];

        HttpResponseMessage? patientCancel = null;
        HttpResponseMessage? deskCancel = null;
        spy.OnConfirmed = async _ =>
        {
            var bookingId = await PendingBookingIdAsync(factory, slot.Id);
            patientCancel = await patient.Client.PostAsJsonAsync(
                $"/api/hospital-bookings/bookings/{bookingId}/cancel", new CancelBookingRequest("Second tap"), TestAuthHelper.JsonOptions);
            deskCancel = await tenant.Reception.Client.PostAsJsonAsync(
                $"/api/hospital-bookings/bookings/{bookingId}/cancel", new CancelBookingRequest("Desk cancel"), TestAuthHelper.JsonOptions);
        };

        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slot.Id);

        await ScenarioHelper.AssertErrorAsync(patientCancel!, HttpStatusCode.Conflict, "PAYMENT_IN_PROGRESS");
        await ScenarioHelper.AssertErrorAsync(deskCancel!, HttpStatusCode.Conflict, "PAYMENT_IN_PROGRESS");
        Assert.Equal("Paid", booking.PaymentStatus);

        using var scope = factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var payment = await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == booking.Id);
        Assert.Equal(PaymentStatus.Paid, payment.Status);

        // A plain hold (slot still Held) stays cancellable.
        var holdSlot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1))[0];
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsync($"/api/hospital-bookings/schedules/slots/{holdSlot.Id}/hold", null)).StatusCode);
        var holdBookingId = await PendingBookingIdAsync(factory, holdSlot.Id);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{holdBookingId}/cancel", new CancelBookingRequest("Changed my mind"), TestAuthHelper.JsonOptions)).StatusCode);
    }

    [Fact]
    public async Task BookingEndedWhileChargeRuns_RecordsReviewPaymentWithTransactionId_ThatCanBeRefunded()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1))[0];

        // The stale-charge sweeper wins the race: it cancels the booking and records the review payment with no transaction id.
        Guid bookingId = Guid.Empty;
        spy.OnConfirmed = async _ =>
        {
            bookingId = await PendingBookingIdAsync(factory, slot.Id);
            using var scope = factory.Services.CreateScope();
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            await BookingEndpoints.CancelAfterUnconfirmedChargeAsync(
                hospitalDb, bookingId, slot.Id, tenant.TenantId, null, Guid.NewGuid(), spy.ProviderName,
                "Charge did not finish in time (test sweep).", SystemActor.UserId, SystemActor.Role);
        };

        var res = await patient.Client.PostAsJsonAsync("/api/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slot.Id), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(res, HttpStatusCode.Conflict, "PAYMENT_REQUIRES_MANUAL_REVIEW");

        var payment = await WaitForPaymentAsync(factory, bookingId, p => p.GatewayTransactionId != null);
        Assert.Equal(PaymentStatus.RequiresManualReview, payment.Status);
        Assert.StartsWith("spy_txn_", payment.GatewayTransactionId);

        using (var scope = factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            Assert.Equal(BookingStatus.Cancelled, (await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.Id == bookingId)).Status);
        }

        var refund = await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/tenant/payments/{payment.Id}/approve-refund", new RefundEndpoints.ApproveRefundRequest("Captured after the booking ended"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, refund.StatusCode);
        Assert.Equal(1, spy.RefundCalls);
    }

    [Fact]
    public async Task ReviewPaymentWithoutTransactionId_IsNotRefunded_UntilTheGatewayOwnerRecordsIt()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var hospitalPaymentId = await SeedReviewPaymentAsync(factory, tenant.TenantId, ModuleNames.HospitalBookings);

        var approveUrl = $"/api/tenant/payments/{hospitalPaymentId}/approve-refund";
        var recordUrl = $"/api/tenant/payments/{hospitalPaymentId}/gateway-transaction";
        var body = new RefundEndpoints.RecordGatewayTransactionRequest($"gw_{Guid.NewGuid():N}", "Matched in the gateway dashboard");

        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync(approveUrl, new RefundEndpoints.ApproveRefundRequest("Refund"), TestAuthHelper.JsonOptions),
            HttpStatusCode.Conflict, "PAYMENT_TRANSACTION_ID_MISSING");
        Assert.Equal(0, spy.RefundCalls);

        // Wrong role, another tenant's admin and the platform route (consultation payments only) cannot record it.
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync(recordUrl, body, TestAuthHelper.JsonOptions)).StatusCode);
        var otherTenantAdmin = await s.LoginAsync("admin@erp.local");
        await ScenarioHelper.AssertErrorAsync(await otherTenantAdmin.PostAsJsonAsync(recordUrl, body, TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "PAYMENT_NOT_FOUND");
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        await ScenarioHelper.AssertErrorAsync(await superAdmin.PostAsJsonAsync($"/api/admin/payments/{hospitalPaymentId}/gateway-transaction", body, TestAuthHelper.JsonOptions),
            HttpStatusCode.NotFound, "PAYMENT_NOT_FOUND");

        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync(recordUrl, body, TestAuthHelper.JsonOptions)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync(recordUrl, body, TestAuthHelper.JsonOptions),
            HttpStatusCode.Conflict, "PAYMENT_TRANSACTION_ID_ALREADY_SET");

        using (var scope = factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(body.GatewayTransactionId, (await coreDb.Payments.AsNoTracking().SingleAsync(p => p.Id == hospitalPaymentId)).GatewayTransactionId);
            Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a =>
                a.EntityId == hospitalPaymentId.ToString() && a.ActionType == AuditActionType.PaymentTransactionReconciled && a.UserId == tenant.TenantAdmin.UserId));
        }

        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync(approveUrl, new RefundEndpoints.ApproveRefundRequest("Refund"), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(1, spy.RefundCalls);

        // Consultation payments settle in the platform account: only the platform owner records their transaction id.
        var consultationPaymentId = await SeedReviewPaymentAsync(factory, tenant.TenantId, ModuleNames.Consultations);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/admin/payments/{consultationPaymentId}/gateway-transaction", body with { GatewayTransactionId = $"gw_{Guid.NewGuid():N}" }, TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await superAdmin.PostAsJsonAsync(
            $"/api/admin/payments/{consultationPaymentId}/gateway-transaction", body with { GatewayTransactionId = $"gw_{Guid.NewGuid():N}" }, TestAuthHelper.JsonOptions)).StatusCode);
    }

    private static async Task<Guid> SeedReviewPaymentAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid tenantId, string module)
    {
        using var scope = factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var payment = Payment.Create(Guid.NewGuid(), CoreDbSeeder.DefaultPatientId, tenantId, Guid.NewGuid(), module, 120m, "EGP", "SpyGateway", null);
        payment.MarkRequiresManualReview("The checkout never recorded a charge outcome (test).");
        coreDb.Payments.Add(payment);
        await coreDb.SaveChangesAsync();
        return payment.Id;
    }

    private static async Task<Guid> PendingBookingIdAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid slotId)
    {
        using var scope = factory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        return await hospitalDb.Bookings.AsNoTracking()
            .Where(b => b.ScheduleSlotId == slotId && b.Status == BookingStatus.PendingPayment)
            .Select(b => b.Id)
            .SingleAsync();
    }

    private static async Task<Payment> WaitForPaymentAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid bookingId, Func<Payment, bool> done)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            using var scope = factory.Services.CreateScope();
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var payment = await coreDb.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.ReferenceEntityId == bookingId);
            if (payment is not null && done(payment))
                return payment;
            await scope.ServiceProvider.GetRequiredService<IIntegrationEventDispatcher>().DispatchDueAsync(CancellationToken.None);
            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException($"No matching payment was recorded for booking {bookingId}.");
    }
}
