using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class Phase1AdminAndSubscriptionTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public Phase1AdminAndSubscriptionTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task MultiSuperAdmin_CreateListAndDeactivationGuards_EnforcedAndAudited()
    {
        var rootClient = _factory.CreateClient();
        var sa1Login = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local", "Password123!");
        var sa1Client = TestAuthHelper.CreateAuthenticatedClient(_factory, sa1Login.AccessToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var sa2Email = $"superadmin2.{suffix}@erp.local";
        var createRes = await sa1Client.PostAsJsonAsync(
            "/api/admin/superadmins",
            new AdminEndpoints.CreateSuperAdminRequest(
                sa2Email,
                $"+2019{Random.Shared.Next(1000000, 9999999)}",
                "Password123!",
                $"Second SuperAdmin {suffix}",
                "Add backup platform administrator"),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var sa2 = await createRes.Content.ReadFromJsonAsync<AdminEndpoints.AdminUserResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(sa2);
        Assert.Equal("SuperAdmin", sa2.Role);
        Assert.True(sa2.IsActive);

        var listRes = await sa1Client.GetFromJsonAsync<PagedResult<AdminEndpoints.AdminUserResponse>>(
            "/api/admin/superadmins?pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(listRes);
        Assert.Contains(listRes.Items, u => u.Id == sa1Login.UserId);
        Assert.Contains(listRes.Items, u => u.Id == sa2.Id);

        // Self-deactivation guard
        var selfDeactivateRes = await sa1Client.PatchAsJsonAsync(
            $"/api/admin/superadmins/{sa1Login.UserId}/status",
            new AdminEndpoints.UpdateAccountStatusRequest(false, "Attempt self deactivation"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, selfDeactivateRes.StatusCode);
        var selfErr = await selfDeactivateRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(selfErr);
        Assert.Equal("CANNOT_DEACTIVATE_SELF", selfErr.Code);

        // Log in as sa2 while active, then deactivate sa2 via sa1
        var sa2Login = await TestAuthHelper.LoginAsync(rootClient, sa2Email, "Password123!");
        var sa2Client = TestAuthHelper.CreateAuthenticatedClient(_factory, sa2Login.AccessToken);

        var deactivateSa2Res = await sa1Client.PatchAsJsonAsync(
            $"/api/admin/superadmins/{sa2.Id}/status",
            new AdminEndpoints.UpdateAccountStatusRequest(false, "Rotate backup admin"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, deactivateSa2Res.StatusCode);
        var deactivatedSa2 = await deactivateSa2Res.Content.ReadFromJsonAsync<AdminEndpoints.AdminUserResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(deactivatedSa2);
        Assert.False(deactivatedSa2.IsActive);

        // The deactivated SuperAdmin's still-unexpired token is refused at once, so it can no longer act at all
        // (the last-SuperAdmin guard stays as defence in depth for concurrent deactivations)
        var lastAdminRes = await sa2Client.PatchAsJsonAsync(
            $"/api/admin/superadmins/{sa1Login.UserId}/status",
            new AdminEndpoints.UpdateAccountStatusRequest(false, "Attempt to deactivate last superadmin"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, lastAdminRes.StatusCode);
        var lastErr = await lastAdminRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(lastErr);
        Assert.Equal("SESSION_REVOKED", lastErr.Code);

        // Verify immutable AuditLog entries in Core
        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var auditCount = await coreDb.AuditLogs
            .AsNoTracking()
            .CountAsync(a => a.UserId == sa1Login.UserId &&
                             a.EntityId == sa2.Id.ToString() &&
                             (a.ActionType == AuditActionType.CreateSuperAdmin ||
                              a.ActionType == AuditActionType.UpdateSuperAdminStatus));
        Assert.Equal(2, auditCount);
    }

    [Fact]
    public async Task TenantAdmin_StaffIsolation_IDORGuard_And_SettingsAudit_WorkCorrectly()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local", "Password123!");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenantAdminEmail = $"tenant.admin.{suffix}@erp.local";

        // SuperAdmin provisions a new Hospital tenant + initial TenantAdmin atomically
        var createTenantRes = await saClient.PostAsJsonAsync(
            "/api/admin/tenants",
            new AdminEndpoints.CreateTenantRequest(
                Name: $"Delta Care Hospital {suffix}",
                TenantType: TenantType.Hospital,
                SubscriptionPlan: SubscriptionPlan.Pro,
                AdminEmail: tenantAdminEmail,
                AdminPhoneNumber: $"+2012{Random.Shared.Next(10000000, 99999999)}",
                AdminPassword: "Password123!",
                AdminFullName: $"Tenant Admin {suffix}",
                SubscriptionStatus: SubscriptionStatus.Active,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddMonths(6),
                Reason: "New hospital onboarding"),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, createTenantRes.StatusCode);
        var provisioned = await createTenantRes.Content.ReadFromJsonAsync<AdminEndpoints.TenantProvisionedResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(provisioned);
        Assert.Equal("Active", provisioned.Tenant.SubscriptionStatus);
        Assert.Equal("TenantAdmin", provisioned.AdminUser.Role);
        Assert.Equal(provisioned.Tenant.Id, provisioned.AdminUser.TenantId);

        // Verify filterable GET /api/admin/tenants
        var tenantsList = await saClient.GetFromJsonAsync<PagedResult<AdminEndpoints.TenantResponse>>(
            "/api/admin/tenants?subscriptionStatus=Active&tenantType=Hospital&pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(tenantsList);
        Assert.Contains(tenantsList.Items, t => t.Id == provisioned.Tenant.Id);

        // Log in as new TenantAdmin
        var taLogin = await TestAuthHelper.LoginAsync(rootClient, tenantAdminEmail, "Password123!");
        var taClient = TestAuthHelper.CreateAuthenticatedClient(_factory, taLogin.AccessToken);

        // TenantAdmin creates Doctor, Reception, Nurse
        var docEmail = $"tenant.doc.{suffix}@erp.local";
        var createDocRes = await taClient.PostAsJsonAsync(
            "/api/tenant/staff",
            new TenantEndpoints.CreateTenantStaffRequest(
                docEmail,
                $"+2013{Random.Shared.Next(10000000, 99999999)}",
                "Password123!",
                $"Dr. Tenant {suffix}",
                UserRole.Doctor,
                "Hire staff physician"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createDocRes.StatusCode);
        var createdDoc = await createDocRes.Content.ReadFromJsonAsync<TenantEndpoints.TenantStaffResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(createdDoc);
        Assert.Equal(provisioned.Tenant.Id, createdDoc.TenantId);

        // TenantAdmin cannot create SuperAdmin, TenantAdmin, or Consultant
        var forbiddenRoleRes = await taClient.PostAsJsonAsync(
            "/api/tenant/staff",
            new TenantEndpoints.CreateTenantStaffRequest(
                $"illegal.{suffix}@erp.local",
                $"+2014{Random.Shared.Next(10000000, 99999999)}",
                "Password123!",
                "Illegal Admin",
                UserRole.TenantAdmin),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRoleRes.StatusCode);

        // TenantAdmin GET /api/tenant/staff returns only their tenant's staff (never DefaultTenant staff)
        var myStaff = await taClient.GetFromJsonAsync<PagedResult<TenantEndpoints.TenantStaffResponse>>(
            "/api/tenant/staff?pageNumber=1&pageSize=50",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(myStaff);
        Assert.Single(myStaff.Items);
        Assert.Equal(createdDoc.Id, myStaff.Items[0].Id);

        // Cross-tenant IDOR guard: TenantAdmin cannot deactivate DefaultTenant's doctor
        var idorStatusRes = await taClient.PatchAsJsonAsync(
            $"/api/tenant/staff/{CoreDbSeeder.DefaultHospitalDoctorUserId}/status",
            new TenantEndpoints.UpdateTenantStaffStatusRequest(false, "IDOR attempt"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, idorStatusRes.StatusCode);

        // TenantAdmin updates their own hospital's AllowReceptionRescheduleOrSwap setting
        var settingsRes = await taClient.PatchAsJsonAsync(
            "/api/tenant/settings",
            new UpdateTenantSettingsRequest(AllowReceptionRescheduleOrSwap: true, Reason: "Allow reception rescheduling"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, settingsRes.StatusCode);
        var updatedCenter = await settingsRes.Content.ReadFromJsonAsync<HospitalCenterResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(updatedCenter);
        Assert.True(updatedCenter.AllowReceptionRescheduleOrSwap);
        Assert.Equal(provisioned.Tenant.Id, updatedCenter.TenantId);

        // Cross-tenant IDOR guard on hospital settings
        var idorSettingsRes = await taClient.PatchAsJsonAsync(
            "/api/tenant/settings",
            new UpdateTenantSettingsRequest(
                AllowReceptionRescheduleOrSwap: false,
                HospitalCenterId: HospitalBookingsDbSeeder.DefaultHospitalCenterId,
                Reason: "Cross-tenant tampering"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, idorSettingsRes.StatusCode);

        // Verify AuditLogs include TenantAdmin settings mutation
        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var settingsAudit = await coreDb.AuditLogs
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.UserId == taLogin.UserId &&
                                      a.EntityId == updatedCenter.Id.ToString() &&
                                      a.ActionType == AuditActionType.UpdateHospitalSettings);
        Assert.NotNull(settingsAudit);
        Assert.Equal("Allow reception rescheduling", settingsAudit.Reason);
    }

    [Fact]
    public async Task HospitalSubscriptionGuard_BlocksNewBookingsAndSlots_AllowsReadsAndExistingVisitCompletion()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local", "Password123!");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var taEmail = $"sub.admin.{suffix}@erp.local";
        var docEmail = $"sub.doc.{suffix}@erp.local";
        var recEmail = $"sub.rec.{suffix}@erp.local";

        // 1. Provision active Hospital tenant
        var tenantRes = await saClient.PostAsJsonAsync(
            "/api/admin/tenants",
            new AdminEndpoints.CreateTenantRequest(
                Name: $"Subscription Guard Hospital {suffix}",
                TenantType: TenantType.Hospital,
                SubscriptionPlan: SubscriptionPlan.Enterprise,
                AdminEmail: taEmail,
                AdminPhoneNumber: $"+2015{Random.Shared.Next(10000000, 99999999)}",
                AdminPassword: "Password123!",
                AdminFullName: $"Admin {suffix}",
                SubscriptionStatus: SubscriptionStatus.Active,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(30)),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, tenantRes.StatusCode);
        var provisioned = await tenantRes.Content.ReadFromJsonAsync<AdminEndpoints.TenantProvisionedResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(provisioned);

        // Provision Doctor and Reception via /api/admin/users
        var docRes = await saClient.PostAsJsonAsync(
            "/api/admin/users",
            new AdminEndpoints.CreateStaffUserRequest(
                provisioned.Tenant.Id,
                docEmail,
                $"+2016{Random.Shared.Next(10000000, 99999999)}",
                "Password123!",
                $"Dr. Guard {suffix}",
                UserRole.Doctor),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, docRes.StatusCode);
        var docUser = await docRes.Content.ReadFromJsonAsync<AdminEndpoints.AdminUserResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(docUser);

        var recRes = await saClient.PostAsJsonAsync(
            "/api/admin/users",
            new AdminEndpoints.CreateStaffUserRequest(
                provisioned.Tenant.Id,
                recEmail,
                $"+2017{Random.Shared.Next(10000000, 99999999)}",
                "Password123!",
                $"Reception {suffix}",
                UserRole.Reception),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, recRes.StatusCode);

        var taClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, taEmail)).AccessToken);
        var docClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, docEmail)).AccessToken);
        var recClient = TestAuthHelper.CreateAuthenticatedClient(_factory, (await TestAuthHelper.LoginAsync(rootClient, recEmail)).AccessToken);
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);

        // Locate the auto-created HospitalCenter of this tenant directly: the directory is paged across every tenant on the
        // shared test database, so a page can miss it once other tests have created enough tenants.
        Guid centerId;
        using (var scope = _factory.Services.CreateScope())
        {
            centerId = await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().HospitalCenters.AsNoTracking()
                .Where(h => h.TenantId == provisioned.Tenant.Id && !h.IsDeleted)
                .Select(h => h.Id)
                .SingleAsync();
        }

        var center = new { Id = centerId };

        var deptRes = await taClient.PostAsJsonAsync(
            $"/api/hospital-bookings/hospitals/{center.Id}/departments",
            new CreateDepartmentRequest("Internal Medicine", "InternalMedicine", "Room 1"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, deptRes.StatusCode);
        var dept = await deptRes.Content.ReadFromJsonAsync<DepartmentResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(dept);

        var slotStart = DateTimeOffset.UtcNow.AddDays(3);
        slotStart = new DateTimeOffset(slotStart.Year, slotStart.Month, slotStart.Day, 10, 0, 0, TimeSpan.Zero);

        var slotsRes = await taClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                center.Id,
                dept.Id,
                docUser.Id,
                docUser.FullName!,
                "InternalMedicine",
                slotStart,
                slotStart.AddMinutes(60),
                200.00m,
                30),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotsRes.StatusCode);
        var slots = await slotsRes.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(slots);
        Assert.Equal(2, slots.Count);

        // Patient books slot[0] while subscription is active
        var bookRes = await patientClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slots[0].Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, bookRes.StatusCode);
        var paidBooking = await bookRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(paidBooking);

        // 2. SuperAdmin suspends subscription (missing Reason must fail 400, valid Reason succeeds)
        var missingReasonRes = await saClient.PatchAsJsonAsync(
            $"/api/admin/tenants/{provisioned.Tenant.Id}/subscription",
            new AdminEndpoints.UpdateTenantSubscriptionRequest(SubscriptionStatus.Suspended, Reason: ""),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, missingReasonRes.StatusCode);

        var suspendRes = await saClient.PatchAsJsonAsync(
            $"/api/admin/tenants/{provisioned.Tenant.Id}/subscription",
            new AdminEndpoints.UpdateTenantSubscriptionRequest(
                SubscriptionStatus.Suspended,
                SubscriptionPlan.Pro,
                DateTimeOffset.UtcNow.AddDays(-1),
                "Unpaid invoice"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, suspendRes.StatusCode);

        // 3. New bookings & publishing slots must be blocked with 403 SUBSCRIPTION_INACTIVE
        var blockedOnlineRes = await patientClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slots[1].Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, blockedOnlineRes.StatusCode);
        var blockedOnlineErr = await blockedOnlineRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal("SUBSCRIPTION_INACTIVE", blockedOnlineErr?.Code);

        var blockedWalkInRes = await recClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(CoreDbSeeder.DefaultPatientId, BookingPaymentMethod.Cash, slots[1].Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, blockedWalkInRes.StatusCode);
        var blockedWalkInErr = await blockedWalkInRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal("SUBSCRIPTION_INACTIVE", blockedWalkInErr?.Code);

        var blockedSlotRes = await taClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                center.Id,
                dept.Id,
                docUser.Id,
                docUser.FullName!,
                "InternalMedicine",
                slotStart.AddHours(2),
                slotStart.AddHours(3),
                200.00m,
                30),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, blockedSlotRes.StatusCode);
        var blockedSlotErr = await blockedSlotRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal("SUBSCRIPTION_INACTIVE", blockedSlotErr?.Code);

        // 4. Login, read-only history/reports, and completing the already-paid booking remain allowed
        var reLogin = await TestAuthHelper.LoginAsync(rootClient, docEmail);
        Assert.False(string.IsNullOrWhiteSpace(reLogin.AccessToken));

        var readBookingsRes = await taClient.GetAsync($"/api/hospital-bookings/bookings?hospitalCenterId={center.Id}&pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, readBookingsRes.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await taClient.PostAsync($"/api/hospital-bookings/bookings/{paidBooking.Id}/check-in", null)).StatusCode);

        var completeVisitRes = await docClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{paidBooking.Id}/visit",
            new CompleteVisitRequest("Seasonal flu", ClinicalNotes: "Rest and hydration"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, completeVisitRes.StatusCode);
    }

    [Fact]
    public async Task ConsultantSubscriptionGuard_And_SpecializationRefactor_WorkEndToEnd()
    {
        var rootClient = _factory.CreateClient();
        var saLogin = await TestAuthHelper.LoginAsync(rootClient, "superadmin@erp.local", "Password123!");
        var saClient = TestAuthHelper.CreateAuthenticatedClient(_factory, saLogin.AccessToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var consultantEmail = $"consultant.cardio.{suffix}@erp.local";

        // 1. Provision active Cardiology consultant without ConsultantType
        var createRes = await saClient.PostAsJsonAsync(
            "/api/admin/consultants",
            new AdminConsultantEndpoints.ProvisionConsultantRequest(
                Email: consultantEmail,
                PhoneNumber: $"+2018{Random.Shared.Next(10000000, 99999999)}",
                Password: "Password123!",
                FullName: $"Dr. Cardio {suffix}",
                SyndicateLicenseNumber: $"CARDIO-{suffix}",
                Specialization: ConsultationSpecialization.Cardiology,
                ConsultationFee: 350.00m,
                SubscriptionStatus: SubscriptionStatus.Active,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(30),
                Bio: "Senior Cardiology Consultant",
                AutoApprove: true,
                Reason: "Initial consultant subscription",
                CommissionPercent: 10m),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var consultant = await createRes.Content.ReadFromJsonAsync<ConsultantEndpoints.ConsultantResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(consultant);
        Assert.Equal("Cardiology", consultant.Specialization);
        Assert.Equal("Active", consultant.SubscriptionStatus);

        // Admin filter endpoint
        var adminList = await saClient.GetFromJsonAsync<PagedResult<ConsultantEndpoints.ConsultantResponse>>(
            "/api/admin/consultants?specialization=Cardiology&subscriptionStatus=Active&pageNumber=1&pageSize=20",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(adminList);
        Assert.Contains(adminList.Items, c => c.Id == consultant.Id);

        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, consultantEmail);
        Assert.Equal("Consultant", consultantLogin.Role);
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.AccessToken);

        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);

        // Publish availability slots while active
        var slotStart = DateTimeOffset.UtcNow.AddDays(4);
        slotStart = new DateTimeOffset(slotStart.Year, slotStart.Month, slotStart.Day, 14, 0, 0, TimeSpan.Zero);

        var slotsRes = await consultantClient.PostAsJsonAsync(
            "/api/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(slotStart, slotStart.AddHours(1), 30),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotsRes.StatusCode);
        var slots = await slotsRes.Content.ReadFromJsonAsync<List<ConsultantEndpoints.AvailabilitySlotResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(slots);
        Assert.Equal(2, slots.Count);

        // Patient creates, consultant accepts, patient pays for consultation #1
        var c1Res = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(consultant.Id, "Palpitations", true, AvailabilitySlotId: slots[0].Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, c1Res.StatusCode);
        var c1 = await c1Res.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(c1);

        var acceptRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{c1.Id}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(350.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, acceptRes.StatusCode);

        var payRes = await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(c1.Id, 350.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, payRes.StatusCode);

        // 2. The deprecated subscription adapter maps Expired to a suspended account (consultants have no subscription since task 12)
        var expireRes = await saClient.PatchAsJsonAsync(
            $"/api/admin/consultants/{consultant.Id}/subscription",
            new AdminConsultantEndpoints.UpdateConsultantSubscriptionRequest(
                SubscriptionStatus.Expired,
                DateTimeOffset.UtcNow.AddMinutes(-5),
                "Subscription term ended"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, expireRes.StatusCode);
        var expired = (await expireRes.Content.ReadFromJsonAsync<ConsultantEndpoints.ConsultantResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Suspended", expired.AccountStatus);
        Assert.Equal("Suspended", expired.SubscriptionStatus);
        Assert.Null(expired.SubscriptionExpiresAtUtc);

        // 3. New bookings (direct & slot-held) answer the patient with the generic CONSULTANT_UNAVAILABLE (owner
        // decision, task 15b); publishing new slots is blocked for the consultant with 403 CONSULTANT_SUSPENDED
        var blockedDirectRes = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(consultant.Id, "Chest discomfort", true),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, blockedDirectRes.StatusCode);
        Assert.Equal("CONSULTANT_UNAVAILABLE", (await blockedDirectRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);

        var blockedSlotBookRes = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(consultant.Id, "Slot hold test", true, AvailabilitySlotId: slots[1].Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, blockedSlotBookRes.StatusCode);
        Assert.Equal("CONSULTANT_UNAVAILABLE", (await blockedSlotBookRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);

        var blockedCreateSlotsRes = await consultantClient.PostAsJsonAsync(
            "/api/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(slotStart.AddHours(3), slotStart.AddHours(4), 30),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, blockedCreateSlotsRes.StatusCode);
        Assert.Equal("CONSULTANT_SUSPENDED", (await blockedCreateSlotsRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);

        // 4. Login, reading history, and completing the already-paid consultation remain allowed
        var reLogin = await TestAuthHelper.LoginAsync(rootClient, consultantEmail);
        Assert.False(string.IsNullOrWhiteSpace(reLogin.AccessToken));

        var listConsultationsRes = await consultantClient.GetAsync("/api/consultations?pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, listConsultationsRes.StatusCode);

        var startVideoRes = await consultantClient.PostAsync($"/api/consultations/{c1.Id}/start-video", null);
        Assert.Equal(HttpStatusCode.OK, startVideoRes.StatusCode);

        var endVideoRes = await consultantClient.PostAsync($"/api/consultations/{c1.Id}/end-video", null);
        Assert.Equal(HttpStatusCode.OK, endVideoRes.StatusCode);

        var issueRxRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{c1.Id}/prescriptions",
            new ConsultationEndpoints.IssuePrescriptionRequest(
                "Benign sinus tachycardia",
                [new ConsultationEndpoints.CreatePrescriptionItemRequest("Medication", null, "Magnesium 250mg", "1 tablet", "Once daily", "30 days")],
                DurationDays: 30),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, issueRxRes.StatusCode);
    }
}
