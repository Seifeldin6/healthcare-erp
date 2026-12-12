using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class Phase3NotificationsAndDashboardTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public Phase3NotificationsAndDashboardTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AtomicRefundingClaim_PreventsDoubleRefundOnConcurrency()
    {
        var rootClient = _factory.CreateClient();
        var adminLogin = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local");
        var adminClient = TestAuthHelper.CreateAuthenticatedClient(_factory, adminLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);

        var (bookingId, paymentId) = await CreateAndCancelHospitalBookingForRefundAsync(adminClient, patientClient);

        // Fire two concurrent approve-refund requests against the same payment
        var task1 = adminClient.PostAsJsonAsync(
            $"/api/tenant/payments/{paymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Concurrent attempt 1"),
            TestAuthHelper.JsonOptions);
        var task2 = adminClient.PostAsJsonAsync(
            $"/api/tenant/payments/{paymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Concurrent attempt 2"),
            TestAuthHelper.JsonOptions);

        var responses = await Task.WhenAll(task1, task2);
        var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.Equal(1, okCount);
        Assert.Equal(1, conflictCount);

        var conflictRes = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        var conflictErr = await conflictRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal("PAYMENT_ALREADY_REFUNDED", conflictErr?.Code);

        var bookingDetail = await patientClient.GetFromJsonAsync<BookingDetailResponse>(
            $"/api/hospital-bookings/bookings/{bookingId}",
            TestAuthHelper.JsonOptions);
        Assert.Equal("Refunded", bookingDetail?.Booking.PaymentStatus);
    }

    [Fact]
    public async Task GatewayFailureDuringApproveRefund_RevertsStatusToPriorState()
    {
        using var failingFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<IPaymentGateway, FailingRefundGateway>();
            });
        });

        var rootClient = failingFactory.CreateClient();
        var adminLogin = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local");
        var adminClient = failingFactory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = failingFactory.CreateClient();
        patientClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patientLogin.AccessToken);

        var (_, paymentId) = await CreateAndCancelHospitalBookingForRefundAsync(adminClient, patientClient);

        var approveRes = await adminClient.PostAsJsonAsync(
            $"/api/tenant/payments/{paymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Gateway failure revert test"),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Conflict, approveRes.StatusCode);
        var err = await approveRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal("REFUND_GATEWAY_FAILED", err?.Code);
        Assert.DoesNotContain("Simulated gateway timeout", err!.Message);

        using var scope = failingFactory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var payment = await coreDb.Payments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
        Assert.Equal(PaymentStatus.RefundPending, payment.Status);
    }

    [Fact]
    public async Task RefundOwnershipSplit_EnforcesTenantAndProviderIsolation_AndSuperAdminReadOnly()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);
        var admin1Login = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local");
        var admin1Client = TestAuthHelper.CreateAuthenticatedClient(_factory, admin1Login.AccessToken);
        var doctorLogin = await TestAuthHelper.LoginAsync(rootClient, "doctor@erp.local");
        var doctorClient = TestAuthHelper.CreateAuthenticatedClient(_factory, doctorLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);
        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, "consultant@erp.local");
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.AccessToken);

        // Provision a second isolated hospital tenant + TenantAdmin
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var createTenantRes = await saClient.PostAsJsonAsync(
            "/api/admin/tenants",
            new AdminEndpoints.CreateTenantRequest(
                $"Isolated Hospital {uniqueSuffix}",
                TenantType.Hospital,
                SubscriptionPlan.Pro,
                $"admin-{uniqueSuffix}@erp.local",
                $"+2015{Random.Shared.Next(1000000, 9999999)}",
                "Password123!",
                "Second Tenant Admin",
                SubscriptionStatus.Active,
                DateTimeOffset.UtcNow.AddDays(90),
                null,
                "Phase 3 isolation test"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createTenantRes.StatusCode);

        var admin2Login = await TestAuthHelper.LoginAsync(rootClient, $"admin-{uniqueSuffix}@erp.local");
        var admin2Client = TestAuthHelper.CreateAuthenticatedClient(_factory, admin2Login.AccessToken);

        // 1. Hospital RefundPending payment in Tenant 1
        var (_, hospitalPaymentId) = await CreateAndCancelHospitalBookingForRefundAsync(admin1Client, patientClient);

        // Tenant 2 admin cannot see Tenant 1 payment or approve it
        var admin2List = await admin2Client.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/tenant/payments?status=RefundPending&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(admin2List);
        Assert.DoesNotContain(admin2List.Items, p => p.Id == hospitalPaymentId);

        var crossTenantApprove = await admin2Client.PostAsJsonAsync(
            $"/api/tenant/payments/{hospitalPaymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Cross-tenant IDOR attempt"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, crossTenantApprove.StatusCode);

        // 2. Consultation RefundPending payment owned by consultant@erp.local
        var slotDay = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(2201, 2700));
        var slotStart = new DateTimeOffset(slotDay.Year, slotDay.Month, slotDay.Day, Random.Shared.Next(9, 20), 0, 0, TimeSpan.Zero);
        var slotRes = await consultantClient.PostAsJsonAsync(
            "/api/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(slotStart, slotStart.AddMinutes(30)),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotRes.StatusCode);
        var cSlot = (await slotRes.Content.ReadFromJsonAsync<List<ConsultantEndpoints.AvailabilitySlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        var cCreateRes = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(
                ConsultationsDbSeeder.DefaultConsultantProfileId,
                "Ownership split test",
                true,
                AvailabilitySlotId: cSlot.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, cCreateRes.StatusCode);
        var consultation = (await cCreateRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;

        var cAcceptRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{consultation.Id}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(175.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cAcceptRes.StatusCode);

        // The accepted fee differs from the listed fee, so the patient approves it before checkout.
        Assert.Equal(HttpStatusCode.OK, (await patientClient.PostAsync($"/api/consultations/{consultation.Id}/approve-fee", null)).StatusCode);

        var cPayRes = await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, 175.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cPayRes.StatusCode);
        var consultationPayment = (await cPayRes.Content.ReadFromJsonAsync<PaymentEndpoints.PaymentCheckoutResponse>(TestAuthHelper.JsonOptions))!;

        // Consultant cancels -> RefundPending
        var cCancelRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{consultation.Id}/cancel",
            new ConsultationEndpoints.CancelConsultationRequest("Consultant reschedule needed"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cCancelRes.StatusCode);

        // TenantAdmin cannot approve consultation payment
        var tenantOnConsultRes = await admin1Client.PostAsJsonAsync(
            $"/api/tenant/payments/{consultationPayment.PaymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Wrong owner"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, tenantOnConsultRes.StatusCode);

        // Another ClinicalStaff (doctor@erp.local) cannot list or approve pharmacist's consultation payment
        var docConsultList = await doctorClient.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/consultations/payments?status=RefundPending&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(docConsultList);
        Assert.DoesNotContain(docConsultList.Items, p => p.Id == consultationPayment.PaymentId);

        var docApproveRes = await doctorClient.PostAsJsonAsync(
            $"/api/consultations/payments/{consultationPayment.PaymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Cross-provider IDOR attempt"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, docApproveRes.StatusCode);

        // Consultant owner CAN list & approve their consultation refund
        var ownerConsultList = await consultantClient.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/consultations/payments?status=RefundPending&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(ownerConsultList);
        Assert.Contains(ownerConsultList.Items, p => p.Id == consultationPayment.PaymentId);

        var ownerApproveRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/payments/{consultationPayment.PaymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Approved by provider"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, ownerApproveRes.StatusCode);

        // SuperAdmin can inspect GET /api/admin/payments (read-only) but POST approve-refund is removed
        var adminPaymentsRes = await saClient.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/admin/payments?status=RefundPending,Refunded&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(adminPaymentsRes);
        Assert.Contains(adminPaymentsRes.Items, p => p.Id == consultationPayment.PaymentId);

        var removedEndpointRes = await saClient.PostAsJsonAsync(
            $"/api/admin/payments/{hospitalPaymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Removed endpoint"),
            TestAuthHelper.JsonOptions);
        Assert.True(removedEndpointRes.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task SuperAdminDashboard_ReturnsPlatformMetrics_AndBlocksNonSuperAdmin()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);
        var adminLogin = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local");
        var adminClient = TestAuthHelper.CreateAuthenticatedClient(_factory, adminLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);

        var adminDashRes = await adminClient.GetAsync("/api/admin/dashboard");
        Assert.Equal(HttpStatusCode.Forbidden, adminDashRes.StatusCode);

        var patientDashRes = await patientClient.GetAsync("/api/admin/dashboard");
        Assert.Equal(HttpStatusCode.Forbidden, patientDashRes.StatusCode);

        // Assert only on deltas caused by the data this test creates (the integration collection runs serially).
        var before = await GetDashboardAsync(saClient);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var tenantRes = await saClient.PostAsJsonAsync(
            "/api/admin/tenants",
            new AdminEndpoints.CreateTenantRequest(
                Name: $"Dashboard Tenant {suffix}",
                TenantType: TenantType.Clinic,
                SubscriptionPlan: SubscriptionPlan.Basic,
                AdminEmail: $"dash.admin.{suffix}@erp.local",
                AdminPhoneNumber: $"+2013{Random.Shared.Next(10000000, 99999999)}",
                AdminPassword: "Password123!",
                AdminFullName: $"Dashboard Admin {suffix}",
                SubscriptionStatus: SubscriptionStatus.Active,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(90)),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, tenantRes.StatusCode);

        var consultantRes = await saClient.PostAsJsonAsync(
            "/api/admin/consultants",
            new AdminConsultantEndpoints.ProvisionConsultantRequest(
                $"dash.consultant.{suffix}@erp.local",
                $"+2014{Random.Shared.Next(10000000, 99999999)}",
                "Password123!",
                $"Dashboard Consultant {suffix}",
                $"LIC-DASH-{suffix}",
                Erp.Modules.Consultations.Enums.ConsultationSpecialization.HerbalAndComplementaryMedicine,
                100m,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(90),
                CommissionPercent: 10m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, consultantRes.StatusCode);

        var after = await GetDashboardAsync(saClient);

        Assert.Equal(before.Tenants.Total + 1, after.Tenants.Total);
        Assert.Equal(before.Tenants.Active + 1, after.Tenants.Active);
        Assert.Equal(before.Consultants.Total + 1, after.Consultants.Total);
        Assert.Equal(before.Consultants.Active + 1, after.Consultants.Active);
        Assert.Equal(before.ActiveUsers.TenantAdmins + 1, after.ActiveUsers.TenantAdmins);
        Assert.Equal(before.ActiveUsers.Consultants + 1, after.ActiveUsers.Consultants);
        Assert.Equal(before.ActiveUsers.TotalActive + 2, after.ActiveUsers.TotalActive);
        Assert.Equal(before.ActiveUsers.SuperAdmins, after.ActiveUsers.SuperAdmins);
        Assert.True(after.GeneratedAtUtc >= before.GeneratedAtUtc);
    }

    private static async Task<AdminEndpoints.DashboardResponse> GetDashboardAsync(HttpClient saClient)
    {
        var dashRes = await saClient.GetAsync("/api/admin/dashboard");
        Assert.Equal(HttpStatusCode.OK, dashRes.StatusCode);
        var dashboard = await dashRes.Content.ReadFromJsonAsync<AdminEndpoints.DashboardResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(dashboard);
        return dashboard;
    }

    [Fact]
    public async Task UnifiedNotifications_EndToEndDispatch_InboxPagination_ReadState_SoftDelete_AndLegacyRemoved()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);
        var adminLogin = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local");
        var adminClient = TestAuthHelper.CreateAuthenticatedClient(_factory, adminLogin.AccessToken);
        var doctorLogin = await TestAuthHelper.LoginAsync(rootClient, "doctor@erp.local");
        var doctorClient = TestAuthHelper.CreateAuthenticatedClient(_factory, doctorLogin.AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);

        // Legacy HospitalBookings notification endpoint is removed
        var legacyRes = await patientClient.GetAsync("/api/hospital-bookings/notifications/me");
        Assert.Equal(HttpStatusCode.NotFound, legacyRes.StatusCode);

        // Create two slots >= 48h in future, book one, reschedule it, cancel it, and approve refund
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(910, 1200));
        var start1 = new DateTimeOffset(day.Year, day.Month, day.Day, 10, 0, 0, TimeSpan.Zero);
        var start2 = start1.AddHours(1);

        var slot1Res = await adminClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                HospitalBookingsDbSeeder.DefaultHospitalCenterId,
                HospitalBookingsDbSeeder.DefaultCardiologyDepartmentId,
                CoreDbSeeder.DefaultHospitalDoctorUserId,
                "Dr. Tarek Mansour, MD",
                "Cardiology",
                start1,
                start1.AddMinutes(30),
                220.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slot1Res.StatusCode);
        var slot1 = (await slot1Res.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        var slot2Res = await adminClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                HospitalBookingsDbSeeder.DefaultHospitalCenterId,
                HospitalBookingsDbSeeder.DefaultCardiologyDepartmentId,
                CoreDbSeeder.DefaultHospitalDoctorUserId,
                "Dr. Tarek Mansour, MD",
                "Cardiology",
                start2,
                start2.AddMinutes(30),
                220.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slot2Res.StatusCode);
        var slot2 = (await slot2Res.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        var bookRes = await patientClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slot1.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, bookRes.StatusCode);
        var booking = (await bookRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;

        var reschedRes = await adminClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/reschedule",
            new RescheduleBookingRequest(slot2.Id, "Doctor shifted clinic room"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, reschedRes.StatusCode);

        var cancelRes = await patientClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/cancel",
            new CancelBookingRequest(CancellationReason: "Patient cancelled ahead of cutoff"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);

        var paymentsList = await adminClient.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/tenant/payments?status=RefundPending&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        var payment = Assert.Single(paymentsList!.Items, p => p.ReferenceEntityId == booking.Id);

        var approveRefundRes = await adminClient.PostAsJsonAsync(
            $"/api/tenant/payments/{payment.Id}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Notification flow verification"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveRefundRes.StatusCode);

        // SuperAdmin updates tenant subscription -> notifies TenantAdmin
        var subUpdateRes = await saClient.PatchAsJsonAsync(
            $"/api/admin/tenants/{CoreDbSeeder.DefaultTenantId}/subscription",
            new AdminEndpoints.UpdateTenantSubscriptionRequest(
                SubscriptionStatus.Active,
                SubscriptionPlan.Enterprise,
                DateTimeOffset.UtcNow.AddDays(365),
                "Annual enterprise renewal"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, subUpdateRes.StatusCode);

        // Verify patient unified inbox contains all expected event notifications
        var patientInbox = await patientClient.GetFromJsonAsync<PagedResult<NotificationEndpoints.NotificationResponse>>(
            "/api/core/notifications?unreadOnly=true&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(patientInbox);
        Assert.Contains(patientInbox.Items, n => n.Type == "BOOKING_CONFIRMED" && n.MetadataJson!.Contains(booking.Id.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(patientInbox.Items, n => n.Type == "BOOKING_RESCHEDULED" && n.MetadataJson!.Contains(booking.Id.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(patientInbox.Items, n => n.Type == "BOOKING_CANCELLED" && n.MetadataJson!.Contains(booking.Id.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(patientInbox.Items, n => n.Type == "REFUND_APPROVED" && n.MetadataJson!.Contains(payment.Id.ToString(), StringComparison.OrdinalIgnoreCase));

        // Verify doctor received BOOKING_CONFIRMED and BOOKING_CANCELLED
        var doctorInbox = await doctorClient.GetFromJsonAsync<PagedResult<NotificationEndpoints.NotificationResponse>>(
            "/api/core/notifications?pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(doctorInbox);
        Assert.Contains(doctorInbox.Items, n => n.Type == "BOOKING_CONFIRMED" && n.MetadataJson!.Contains(booking.Id.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(doctorInbox.Items, n => n.Type == "BOOKING_CANCELLED" && n.MetadataJson!.Contains(booking.Id.ToString(), StringComparison.OrdinalIgnoreCase));

        // Verify TenantAdmin received SUBSCRIPTION_UPDATED
        var adminInbox = await adminClient.GetFromJsonAsync<PagedResult<NotificationEndpoints.NotificationResponse>>(
            "/api/core/notifications?pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(adminInbox);
        Assert.Contains(adminInbox.Items, n => n.Type == "SUBSCRIPTION_UPDATED");

        // Unread count & mark-read lifecycle
        var initialUnread = await patientClient.GetFromJsonAsync<NotificationEndpoints.UnreadCountResponse>(
            "/api/core/notifications/unread-count",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(initialUnread);
        Assert.True(initialUnread.UnreadCount >= 4);

        var targetNotif = patientInbox.Items.First(n => n.Type == "REFUND_APPROVED");

        // Cross-user IDOR guard: doctor cannot mark or delete patient's notification
        var crossReadRes = await doctorClient.PatchAsync($"/api/core/notifications/{targetNotif.Id}/read", null);
        Assert.Equal(HttpStatusCode.NotFound, crossReadRes.StatusCode);

        var crossDeleteRes = await doctorClient.DeleteAsync($"/api/core/notifications/{targetNotif.Id}");
        Assert.Equal(HttpStatusCode.NotFound, crossDeleteRes.StatusCode);

        // Patient marks one notification read -> unread count decrements
        var markReadRes = await patientClient.PatchAsync($"/api/core/notifications/{targetNotif.Id}/read", null);
        Assert.Equal(HttpStatusCode.OK, markReadRes.StatusCode);
        var marked = await markReadRes.Content.ReadFromJsonAsync<NotificationEndpoints.NotificationResponse>(TestAuthHelper.JsonOptions);
        Assert.True(marked?.IsRead);
        Assert.NotNull(marked?.ReadAtUtc);

        var afterSingleUnread = await patientClient.GetFromJsonAsync<NotificationEndpoints.UnreadCountResponse>(
            "/api/core/notifications/unread-count",
            TestAuthHelper.JsonOptions);
        Assert.Equal(initialUnread.UnreadCount - 1, afterSingleUnread?.UnreadCount);

        // Patient marks all remaining read -> unread count becomes 0
        var readAllRes = await patientClient.PatchAsync("/api/core/notifications/read-all", null);
        Assert.Equal(HttpStatusCode.OK, readAllRes.StatusCode);

        var afterAllUnread = await patientClient.GetFromJsonAsync<NotificationEndpoints.UnreadCountResponse>(
            "/api/core/notifications/unread-count",
            TestAuthHelper.JsonOptions);
        Assert.Equal(0, afterAllUnread?.UnreadCount);

        // Soft-delete hides notification from inbox
        var deleteRes = await patientClient.DeleteAsync($"/api/core/notifications/{targetNotif.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteRes.StatusCode);

        var inboxAfterDelete = await patientClient.GetFromJsonAsync<PagedResult<NotificationEndpoints.NotificationResponse>>(
            "/api/core/notifications?pageNumber=1&pageSize=100",
            TestAuthHelper.JsonOptions);
        Assert.DoesNotContain(inboxAfterDelete!.Items, n => n.Id == targetNotif.Id);
    }

    private static async Task<(Guid BookingId, Guid PaymentId)> CreateAndCancelHospitalBookingForRefundAsync(
        HttpClient adminClient,
        HttpClient patientClient)
    {
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(1210, 1600));
        var start = new DateTimeOffset(day.Year, day.Month, day.Day, Random.Shared.Next(8, 17), 0, 0, TimeSpan.Zero);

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
                210.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotsRes.StatusCode);
        var slot = (await slotsRes.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        var bookRes = await patientClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slot.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, bookRes.StatusCode);
        var booking = (await bookRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;

        var cancelRes = await patientClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/cancel",
            new CancelBookingRequest(CancellationReason: "Phase 3 refund workflow test"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);

        var paymentsList = await adminClient.GetFromJsonAsync<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(
            "/api/tenant/payments?status=RefundPending&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(paymentsList);
        var payment = Assert.Single(paymentsList.Items, p => p.ReferenceEntityId == booking.Id);

        return (booking.Id, payment.Id);
    }

    private sealed class FailingRefundGateway : IPaymentGateway
    {
        public string ProviderName => "FailingGateway";

        public Task<string> CreatePaymentIntentAsync(decimal amount, string currency, string description, string idempotencyKey, CancellationToken ct = default)
            => Task.FromResult($"pi_mock_{Guid.NewGuid():N}");

        public Task<bool> ConfirmPaymentAsync(string paymentIntentId, CancellationToken ct = default)
            => Task.FromResult(true);

        public Task<RefundResult> RefundAsync(string providerTransactionId, decimal amount, string reason, string idempotencyKey, CancellationToken ct = default)
            => Task.FromResult(new RefundResult(false, null, "Simulated gateway timeout"));
    }
}
