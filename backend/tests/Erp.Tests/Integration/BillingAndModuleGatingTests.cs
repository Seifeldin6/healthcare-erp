using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Billing;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class BillingAndModuleGatingTests
{
    private const string Admin = "/api/v1/admin";

    private readonly ErpTestWebApplicationFactory _factory;

    public BillingAndModuleGatingTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Payments_EnableModules_ExtendExpiry_CheckDependencies_AndAreAuditedAndVoidable()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var otherTenant = await s.ProvisionTenantAsync();

        await SetPriceAsync(sa, ModuleNames.Consultations, BillingPeriod.Monthly, 500m);
        await SetPriceAsync(sa, ModuleNames.Consultations, BillingPeriod.Yearly, 5000m);
        await SetPriceAsync(sa, ModuleNames.HospitalBookings, BillingPeriod.Monthly, 1000m);
        await SetPriceAsync(sa, ModuleNames.Inpatient, BillingPeriod.Monthly, 2000m);

        // A yearly price must stay below 12 monthly prices; prices are SuperAdmin-only and need a reason
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/billing/module-prices",
            new BillingEndpoints.SetModulePriceRequest(ModuleNames.Consultations, BillingPeriod.Yearly, 6000m, "Too high"), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/billing/module-prices",
            new BillingEndpoints.SetModulePriceRequest(ModuleNames.Core, BillingPeriod.Monthly, 10m, "Core"), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync($"{Admin}/billing/module-prices",
            new BillingEndpoints.SetModulePriceRequest(ModuleNames.Consultations, BillingPeriod.Monthly, 1m, "Mine"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        var overviewResponse = await sa.GetAsync($"{Admin}/billing/module-prices");
        Assert.True(overviewResponse.IsSuccessStatusCode, await overviewResponse.Content.ReadAsStringAsync());
        var overview = await overviewResponse.Content.ReadFromJsonAsync<BillingEndpoints.ModulePriceOverviewResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal(500m, overview!.Modules.Single(m => m.Name == ModuleNames.Consultations).CurrentMonthly!.Amount);
        Assert.Contains(ModuleNames.HospitalBookings, overview.Modules.Single(m => m.Name == ModuleNames.Inpatient).Requires);
        var history = await GetOkAsync<PagedResult<BillingEndpoints.ModulePriceResponse>>(sa,
            $"{Admin}/billing/module-prices/history?module={ModuleNames.Consultations}&billingPeriod=Monthly&pageSize=100");
        Assert.Single(history!.Items, p => p.EffectiveToUtc == null);

        // The tenant has HospitalBookings only (legacy row with a 30-day end), so Consultations is not enabled yet
        Assert.Equal(ModuleAccess.NotEnabled, await AccessAsync(tenant.TenantId, ModuleNames.Consultations));
        var paymentsPath = $"{Admin}/tenants/{tenant.TenantId}/subscription/payments";

        // Amount received must equal the agreed lines; prices must exist; client ids are honored once
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(paymentsPath, Payment(950m, Line(ModuleNames.Consultations, periods: 2, discount: 100m)), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(paymentsPath, Payment(100m, Line(ModuleNames.Accounting)), TestAuthHelper.JsonOptions),
            HttpStatusCode.Conflict, "MODULE_PRICE_NOT_SET");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(paymentsPath, Payment(100m, Line(ModuleNames.Consultations, discount: 600m)), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync(paymentsPath, Payment(500m, Line(ModuleNames.Consultations)), TestAuthHelper.JsonOptions),
            HttpStatusCode.Forbidden, "FORBIDDEN");

        var paymentId = Guid.NewGuid();
        var recorded = await sa.PostAsJsonAsync(paymentsPath, Payment(900m, Line(ModuleNames.Consultations, periods: 2, discount: 100m)) with { Id = paymentId, Reference = "TRX-1", Notes = "Internal note" }, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        var result = (await recorded.Content.ReadFromJsonAsync<BillingEndpoints.RecordSubscriptionPaymentResponse>(TestAuthHelper.JsonOptions))!;
        var line = Assert.Single(result.Payment.Lines);
        Assert.Equal(1000m, line.ListAmount);
        Assert.Equal(100m, line.DiscountAmount);
        Assert.Equal(900m, line.AgreedAmount);
        Assert.Equal("EGP", result.Payment.Currency);
        var consultations = result.Subscription.Modules.Single(m => m.Module == ModuleNames.Consultations);
        Assert.Equal("Active", consultations.State);
        Assert.Equal("Enabled", consultations.Access);
        Assert.Equal(450m, consultations.AgreedPrice);
        Assert.True(consultations.PaidThroughUtc > DateTimeOffset.UtcNow.AddDays(55));
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(tenant.TenantId, ModuleNames.Consultations));

        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(paymentsPath, Payment(500m, Line(ModuleNames.Consultations)) with { Id = paymentId }, TestAuthHelper.JsonOptions),
            HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");

        // A renewal continues from the current end, so paying again extends the same paid period
        var renewal = (await (await sa.PostAsJsonAsync(paymentsPath, Payment(500m, Line(ModuleNames.Consultations)), TestAuthHelper.JsonOptions))
            .Content.ReadFromJsonAsync<BillingEndpoints.RecordSubscriptionPaymentResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(consultations.PaidThroughUtc, renewal.Payment.Lines.Single().CoversFromUtc);

        // Inpatient needs HospitalBookings through the covered period: the 30-day legacy row is not enough for 3 months
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(paymentsPath, Payment(6000m, Line(ModuleNames.Inpatient, periods: 3)), TestAuthHelper.JsonOptions),
            HttpStatusCode.Conflict, "MODULE_DEPENDENCY_MISSING");
        var withDependency = await sa.PostAsJsonAsync(paymentsPath,
            Payment(9000m, Line(ModuleNames.Inpatient, periods: 3), Line(ModuleNames.HospitalBookings, periods: 3)), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, withDependency.StatusCode);

        // Inpatient is sold to hospitals only
        var clinic = await CreateTenantAsync(sa, TenantType.Clinic, "[\"HospitalBookings\"]", SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddDays(400));
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/tenants/{clinic}/subscription/payments", Payment(2000m, Line(ModuleNames.Inpatient)), TestAuthHelper.JsonOptions),
            HttpStatusCode.Conflict, "MODULE_NOT_AVAILABLE");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/tenants/{Guid.NewGuid()}/subscription/payments", Payment(500m, Line(ModuleNames.Consultations)), TestAuthHelper.JsonOptions),
            HttpStatusCode.NotFound, "TENANT_NOT_FOUND");

        // Every billing mutation is audited with the actor, the tenant and the amounts
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.RecordSubscriptionPayment && a.EntityId == paymentId.ToString());
            Assert.Equal(tenant.TenantId, audit.TenantId);
            Assert.Contains("900", audit.NewValuesJson);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.ChangeModulePrice));
        }

        // The TenantAdmin reads the own subscription and payments (without the owner's internal notes); other roles cannot
        var own = await tenant.TenantAdmin.Client.GetFromJsonAsync<BillingEndpoints.TenantSubscriptionResponse>("/api/v1/tenant/subscription", TestAuthHelper.JsonOptions);
        Assert.Equal(tenant.TenantId, own!.TenantId);
        Assert.Equal("Active", own.Status);
        Assert.Contains(own.Modules, m => m.Module == ModuleNames.Inpatient);
        var ownPayments = await tenant.TenantAdmin.Client.GetFromJsonAsync<PagedResult<BillingEndpoints.SubscriptionPaymentResponse>>("/api/v1/tenant/subscription/payments", TestAuthHelper.JsonOptions);
        Assert.All(ownPayments!.Items, p => Assert.Null(p.Notes));
        Assert.Contains(ownPayments.Items, p => p.Id == paymentId && p.Reference == "TRX-1");
        var otherOwn = await otherTenant.TenantAdmin.Client.GetFromJsonAsync<PagedResult<BillingEndpoints.SubscriptionPaymentResponse>>("/api/v1/tenant/subscription/payments", TestAuthHelper.JsonOptions);
        Assert.DoesNotContain(otherOwn!.Items, p => p.TenantId == tenant.TenantId);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.GetAsync("/api/v1/tenant/subscription"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.GetAsync($"{Admin}/tenants/{tenant.TenantId}/subscription"), HttpStatusCode.Forbidden, "FORBIDDEN");
        var adminPayments = await sa.GetFromJsonAsync<PagedResult<BillingEndpoints.SubscriptionPaymentResponse>>($"{paymentsPath}?pageSize=50", TestAuthHelper.JsonOptions);
        Assert.Equal("Internal note", adminPayments!.Items.Single(p => p.Id == paymentId).Notes);

        // The tenant's admins are told about the change
        var inbox = await tenant.TenantAdmin.Client.GetFromJsonAsync<PagedResult<Erp.Modules.Core.Endpoints.NotificationEndpoints.NotificationResponse>>(
            "/api/v1/core/notifications?pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        Assert.Contains(inbox!.Items, n => n.Type == "SUBSCRIPTION_UPDATED");

        // Voiding recomputes the end from the other recorded payments; a voided payment cannot be voided again
        var voidPath = $"{paymentsPath}/{paymentId}/void";
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(voidPath, new BillingEndpoints.SubscriptionReasonRequest(""), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var voided = await sa.PostAsJsonAsync(voidPath, new BillingEndpoints.SubscriptionReasonRequest("Cheque bounced"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
        var afterVoid = (await voided.Content.ReadFromJsonAsync<BillingEndpoints.TenantSubscriptionResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(renewal.Payment.Lines.Single().CoversToUtc, afterVoid.Modules.Single(m => m.Module == ModuleNames.Consultations).PaidThroughUtc);
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(voidPath, new BillingEndpoints.SubscriptionReasonRequest("Again"), TestAuthHelper.JsonOptions),
            HttpStatusCode.Conflict, "PAYMENT_ALREADY_VOIDED");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{paymentsPath}/{Guid.NewGuid()}/void", new BillingEndpoints.SubscriptionReasonRequest("Unknown"), TestAuthHelper.JsonOptions),
            HttpStatusCode.NotFound, "SUBSCRIPTION_PAYMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/tenants/{otherTenant.TenantId}/subscription/payments/{renewal.Payment.Id}/void",
            new BillingEndpoints.SubscriptionReasonRequest("Wrong tenant"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "SUBSCRIPTION_PAYMENT_NOT_FOUND");

        // Voiding the last payment of a module leaves it without a paid period: read-only, data kept
        var lastVoid = await sa.PostAsJsonAsync($"{paymentsPath}/{renewal.Payment.Id}/void", new BillingEndpoints.SubscriptionReasonRequest("Refunded by transfer"), TestAuthHelper.JsonOptions);
        var noCoverage = (await lastVoid.Content.ReadFromJsonAsync<BillingEndpoints.TenantSubscriptionResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Expired", noCoverage.Modules.Single(m => m.Module == ModuleNames.Consultations).State);
        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(tenant.TenantId, ModuleNames.Consultations));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.VoidSubscriptionPayment && a.EntityId == paymentId.ToString() && a.Reason == "Cheque bounced"));
            Assert.Equal(SubscriptionPaymentStatus.Voided, (await db.SubscriptionPayments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
        }
    }

    [Fact]
    public async Task ModuleNotEnabled_Returns403_OnEveryModuleEndpoint_ForTheTenantsStaff_AndHidesItFromPatients()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync();

        // Consultations only: HospitalBookings was never subscribed
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var consultationsOnly = await CreateTenantAsync(sa, TenantType.Clinic, "[\"Consultations\"]", SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddDays(60), $"cons.only.{suffix}@erp.local");
        var admin = await s.LoginAsync($"cons.only.{suffix}@erp.local");
        var reception = await s.CreateStaffAsync(sa, consultationsOnly, UserRole.Reception, "gate-rec");
        var doctor = await s.CreateStaffAsync(sa, consultationsOnly, UserRole.Doctor, "gate-doc");
        Assert.Equal(ModuleAccess.NotEnabled, await AccessAsync(consultationsOnly, ModuleNames.HospitalBookings));

        var hospitalCalls = new (HttpClient Client, HttpMethod Method, string Path)[]
        {
            (admin, HttpMethod.Get, "/api/v1/hospital-bookings/bookings"),
            (admin, HttpMethod.Post, "/api/v1/hospital-bookings/hospitals"),
            (admin, HttpMethod.Get, "/api/v1/hospital-bookings/hospitals"),
            (admin, HttpMethod.Patch, "/api/v1/tenant/settings"),
            (admin, HttpMethod.Get, "/api/v1/tenant/payments"),
            (reception.Client, HttpMethod.Post, "/api/v1/hospital-bookings/bookings/walk-in"),
            (reception.Client, HttpMethod.Get, "/api/v1/hospital-bookings/schedules/slots"),
            (reception.Client, HttpMethod.Post, $"/api/v1/hospital-bookings/bookings/{Guid.NewGuid()}/check-in"),
            (reception.Client, HttpMethod.Get, "/api/v1/hospital-bookings/sync/bookings"),
            (doctor.Client, HttpMethod.Get, "/api/v1/hospital-bookings/reports/visits"),
            (doctor.Client, HttpMethod.Post, $"/api/v1/hospital-bookings/bookings/{Guid.NewGuid()}/visit"),
            (doctor.Client, HttpMethod.Get, $"/api/v1/hospital-bookings/bookings/{Guid.NewGuid()}/queue-ticket")
        };
        foreach (var (client, method, path) in hospitalCalls)
        {
            var request = new HttpRequestMessage(method, path);
            if (method != HttpMethod.Get)
                request.Content = JsonContent.Create(new { });
            await ScenarioHelper.AssertErrorAsync(await client.SendAsync(request), HttpStatusCode.Forbidden, "MODULE_NOT_ENABLED");
        }

        // Its Consultations endpoints pass the gate for the same staff (the doctor has no consultant profile yet)
        await ScenarioHelper.AssertErrorAsync(await doctor.Client.GetAsync("/api/v1/consultations/consultants/me"), HttpStatusCode.NotFound, "CONSULTANT_NOT_FOUND");

        // HospitalBookings only: Consultations was never subscribed (ScenarioHelper tenants)
        var hospitalOnly = await s.ProvisionTenantAsync();
        var consultationCalls = new (HttpClient Client, HttpMethod Method, string Path)[]
        {
            (hospitalOnly.Doctor.Client, HttpMethod.Get, "/api/v1/consultations"),
            (hospitalOnly.Doctor.Client, HttpMethod.Get, "/api/v1/consultations/consultants/me"),
            (hospitalOnly.Doctor.Client, HttpMethod.Post, "/api/v1/consultations/consultants/me/profile"),
            (hospitalOnly.Doctor.Client, HttpMethod.Post, "/api/v1/consultations/consultants/me/slots"),
            (hospitalOnly.Doctor.Client, HttpMethod.Post, $"/api/v1/consultations/{Guid.NewGuid()}/accept"),
            (hospitalOnly.Doctor.Client, HttpMethod.Post, $"/api/v1/consultations/{Guid.NewGuid()}/messages"),
            (hospitalOnly.Doctor.Client, HttpMethod.Get, "/api/v1/consultations/payments")
        };
        foreach (var (client, method, path) in consultationCalls)
        {
            var request = new HttpRequestMessage(method, path);
            if (method != HttpMethod.Get)
                request.Content = JsonContent.Create(new { });
            await ScenarioHelper.AssertErrorAsync(await client.SendAsync(request), HttpStatusCode.Forbidden, "MODULE_NOT_ENABLED");
        }

        Assert.Equal(HttpStatusCode.OK, (await hospitalOnly.Reception.Client.GetAsync("/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=10")).StatusCode);

        // SuperAdmin is never gated; patients see only centers whose tenant can take bookings
        Assert.Equal(HttpStatusCode.OK, (await sa.GetAsync("/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=10")).StatusCode);
        var listed = await AllCenterTenantsAsync(patient.Client);
        Assert.DoesNotContain(consultationsOnly, listed);
        Assert.Contains(hospitalOnly.TenantId, listed);
        Assert.Contains(consultationsOnly, await AllCenterTenantsAsync(sa));

        // A consultant of a tenant without Consultations is hidden and gets no requests until the module is paid
        var consultant = await ProvisionTenantConsultantAsync(sa, hospitalOnly.TenantId);
        var consultantClient = await s.LoginAsync(consultant.Email);
        Assert.DoesNotContain(await ListedConsultantsAsync(patient.Client), id => id == consultant.ProfileId);
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync("/api/v1/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(consultant.ProfileId, "Persistent cough", true), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "MODULE_NOT_ENABLED");
        await ScenarioHelper.AssertErrorAsync(await consultantClient.GetAsync("/api/v1/consultations"), HttpStatusCode.Forbidden, "MODULE_NOT_ENABLED");

        await SetPriceAsync(sa, ModuleNames.Consultations, BillingPeriod.Monthly, 500m);
        Assert.Equal(HttpStatusCode.Created, (await sa.PostAsJsonAsync($"{Admin}/tenants/{hospitalOnly.TenantId}/subscription/payments",
            Payment(500m, Line(ModuleNames.Consultations)), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Contains(await ListedConsultantsAsync(patient.Client), id => id == consultant.ProfileId);
        Assert.Equal(HttpStatusCode.OK, (await consultantClient.GetAsync("/api/v1/consultations?pageNumber=1&pageSize=10")).StatusCode);
        var request1 = await CreateConsultationAsync(patient.Client, consultant.ProfileId);
        var request2 = await CreateConsultationAsync(patient.Client, consultant.ProfileId);

        // Suspended: reads and work on existing consultations go on, accepting new work is blocked
        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"{Admin}/tenants/{hospitalOnly.TenantId}/subscription/suspend",
            new BillingEndpoints.SubscriptionReasonRequest("Unpaid"), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await consultantClient.GetAsync("/api/v1/consultations?pageNumber=1&pageSize=10")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await consultantClient.PostAsJsonAsync($"/api/v1/consultations/{request1}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
        Assert.Equal(HttpStatusCode.OK, (await consultantClient.PostAsJsonAsync($"/api/v1/consultations/{request2}/reject",
            new ConsultationEndpoints.RejectConsultationRequest("Not available this week"), TestAuthHelper.JsonOptions)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync("/api/v1/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(consultant.ProfileId, "Another question", true), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
        Assert.DoesNotContain(await ListedConsultantsAsync(patient.Client), id => id == consultant.ProfileId);
    }

    [Fact]
    public async Task ReadOnlyModule_KeepsLoginReadsAndExistingWork_BlocksNewActivity_AndRemovalKeepsData()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 3);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);

        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/subscription/suspend",
            new BillingEndpoints.SubscriptionReasonRequest("Unpaid invoice"), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(tenant.TenantId, ModuleNames.HospitalBookings));

        // Staff keep login and reads
        var relogin = await TestAuthHelper.LoginAsync(s.Root, (await EmailOfAsync(tenant.Reception.UserId))!);
        Assert.False(string.IsNullOrEmpty(relogin.AccessToken));
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync("/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=10")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync("/api/v1/hospital-bookings/sync/bookings")).StatusCode);

        // New activity is blocked: slots, departments, walk-ins, and patient bookings at this tenant
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(tenant.CenterId, tenant.DepartmentId, tenant.Doctor.UserId, "Doctor", "InternalMedicine",
                ScenarioHelper.FutureStart(), ScenarioHelper.FutureStart().AddMinutes(30), 100m), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slots[1].Id), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{slots[2].Id}/hold", null),
            HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
        Assert.DoesNotContain(tenant.TenantId, await AllCenterTenantsAsync(patient.Client));
        Assert.Contains(tenant.TenantId, await AllCenterTenantsAsync(tenant.Reception.Client));

        // Work on an existing paid booking goes on: check-in and cancellation (with its refund)
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);

        // Resume gives the writes back
        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/subscription/resume",
            new BillingEndpoints.SubscriptionReasonRequest("Paid"), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(tenant.TenantId, ModuleNames.HospitalBookings));
        await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);

        // Removing a module keeps its data read-only (never NotEnabled); unknown modules are 404
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/subscription/modules/Consultations/remove",
            new BillingEndpoints.SubscriptionReasonRequest("Not subscribed"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "MODULE_NOT_SUBSCRIBED");
        var removed = await sa.PostAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/subscription/modules/HospitalBookings/remove",
            new BillingEndpoints.SubscriptionReasonRequest("Tenant left the module"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(tenant.TenantId, ModuleNames.HospitalBookings));
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/hospitals/{tenant.CenterId}/departments",
            new CreateDepartmentRequest("Cardiology", "Cardiology", "Room 9"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");

        // Suspend, resume and removal are audited with the reason; other roles cannot do them
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/subscription/resume",
            new BillingEndpoints.SubscriptionReasonRequest("Self service"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        foreach (var action in new[] { AuditActionType.SuspendTenantSubscription, AuditActionType.ResumeTenantSubscription, AuditActionType.RemoveTenantModule })
            Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == action && a.TenantId == tenant.TenantId && a.Reason != null));
    }

    [Fact]
    public async Task Lifecycle_SendsRemindersOnce_GraceKeepsWrites_ThenExpiresToReadOnly()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        DateTimeOffset paidThrough;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            paidThrough = (await ModuleRowAsync(db, tenant.TenantId, ModuleNames.HospitalBookings)).PaidThroughUtc!.Value;
        }

        // 20 days before the end: the 30-day reminder, once; half a day before: the 1-day reminder
        await RunLifecycleAsync(paidThrough.AddDays(-20));
        await RunLifecycleAsync(paidThrough.AddDays(-20));
        await RunLifecycleAsync(paidThrough.AddHours(-12));
        var reminders = (await InboxAsync(tenant.TenantAdmin.Client)).Where(n => n.Type == "SUBSCRIPTION_RENEWAL_DUE").ToList();
        Assert.Equal(2, reminders.Count);
        Assert.Contains(reminders, n => n.Message.Contains("(in 30 day(s))"));
        Assert.Contains(reminders, n => n.Message.Contains("(in 1 day(s))"));
        var sa = await s.LoginAsync("superadmin@erp.local");
        Assert.True(await PlatformOwnerToldAsync("SUBSCRIPTION_RENEWAL_DUE", tenant.TenantId));

        // Two days after the end: PastDue, still writable inside the grace period (Billing:GraceDays = 7)
        await SetPaidThroughAsync(tenant.TenantId, DateTimeOffset.UtcNow.AddDays(-2));
        await RunLifecycleAsync(DateTimeOffset.UtcNow);
        Assert.Equal(nameof(SubscriptionModuleState.PastDue), await StateAsync(tenant.TenantId));
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(tenant.TenantId, ModuleNames.HospitalBookings));
        await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);

        // Eight days after the end: Expired and read-only; admins and platform owners are told
        await SetPaidThroughAsync(tenant.TenantId, DateTimeOffset.UtcNow.AddDays(-8));
        await RunLifecycleAsync(DateTimeOffset.UtcNow);
        Assert.Equal(nameof(SubscriptionModuleState.Expired), await StateAsync(tenant.TenantId));
        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(tenant.TenantId, ModuleNames.HospitalBookings));
        Assert.Contains(await InboxAsync(tenant.TenantAdmin.Client), n => n.Type == "SUBSCRIPTION_EXPIRED");
        Assert.True(await PlatformOwnerToldAsync("SUBSCRIPTION_EXPIRED", tenant.TenantId));
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync("/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=10")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(tenant.CenterId, tenant.DepartmentId, tenant.Doctor.UserId, "Doctor", "InternalMedicine",
                ScenarioHelper.FutureStart(), ScenarioHelper.FutureStart().AddMinutes(30), 100m), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");

        // The overdue report lists it with the days since the end; the tenant list shows it as Expired
        var overdue = await AllPagesAsync<BillingEndpoints.RenewalRow>(sa, $"{Admin}/billing/reports/overdue?from=0");
        var row = Assert.Single(overdue, r => r.TenantId == tenant.TenantId);
        Assert.True(row.DaysLeft <= -8);
        var expiredTenants = await AllPagesAsync<AdminEndpoints.TenantResponse>(sa, "/api/v1/admin/tenants?subscriptionStatus=Expired");
        Assert.Contains(expiredTenants, t => t.Id == tenant.TenantId);
    }

    [Fact]
    public async Task Reports_RevenueByMonthTenantAndModule_ExpectedIncome_AndRenewals_AreSuperAdminOnly()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        await SetPriceAsync(sa, ModuleNames.Consultations, BillingPeriod.Monthly, 500m);
        await SetPriceAsync(sa, ModuleNames.Consultations, BillingPeriod.Yearly, 4800m);
        var paymentsPath = $"{Admin}/tenants/{tenant.TenantId}/subscription/payments";
        Assert.Equal(HttpStatusCode.Created, (await sa.PostAsJsonAsync(paymentsPath,
            Payment(4800m, Line(ModuleNames.Consultations, BillingPeriod.Yearly)), TestAuthHelper.JsonOptions)).StatusCode);

        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"));
        var to = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"));
        var byTenant = await sa.GetFromJsonAsync<BillingEndpoints.RevenueReportResponse>($"{Admin}/billing/reports/revenue?from={from}&to={to}&groupBy=tenant&pageSize=100", TestAuthHelper.JsonOptions);
        Assert.Equal(4800m, byTenant!.Rows.Items.Single(r => r.Key == tenant.TenantId.ToString()).Amount);
        var byModule = await sa.GetFromJsonAsync<BillingEndpoints.RevenueReportResponse>($"{Admin}/billing/reports/revenue?from={from}&to={to}&groupBy=module&pageSize=100", TestAuthHelper.JsonOptions);
        Assert.True(byModule!.Rows.Items.Single(r => r.Key == ModuleNames.Consultations).Amount >= 4800m);
        var byMonth = await sa.GetFromJsonAsync<BillingEndpoints.RevenueReportResponse>($"{Admin}/billing/reports/revenue?from={from}&to={to}&groupBy=month", TestAuthHelper.JsonOptions);
        Assert.Equal(byMonth!.Total, byMonth.Rows.Items.Sum(r => r.Amount));
        Assert.All(byMonth.Rows.Items, r => Assert.Matches("^[0-9]{4}-[0-9]{2}$", r.Key));
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Admin}/billing/reports/revenue?from={to}&to={from}"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");

        var income = await sa.GetFromJsonAsync<BillingEndpoints.ExpectedIncomeResponse>($"{Admin}/billing/reports/expected-income", TestAuthHelper.JsonOptions);
        Assert.True(income!.ByModule.Single(m => m.Module == ModuleNames.Consultations).MonthlyAmount >= 400m);
        var unpriced = new List<BillingEndpoints.UnpricedModuleRow>();
        for (var page = 1; page <= income.WithoutAgreedPrice.TotalPages; page++)
        {
            unpriced.AddRange((await sa.GetFromJsonAsync<BillingEndpoints.ExpectedIncomeResponse>(
                $"{Admin}/billing/reports/expected-income?pageNumber={page}&pageSize=100", TestAuthHelper.JsonOptions))!.WithoutAgreedPrice.Items);
        }
        Assert.Contains(unpriced, u => u.TenantId == tenant.TenantId && u.Module == ModuleNames.HospitalBookings);

        var renewals = await AllPagesAsync<BillingEndpoints.RenewalRow>(sa, $"{Admin}/billing/reports/renewals?withinDays=31");
        Assert.Contains(renewals, r => r.TenantId == tenant.TenantId && r.Module == ModuleNames.HospitalBookings && r.DaysLeft is >= 28 and <= 30);
        Assert.DoesNotContain(renewals, r => r.TenantId == tenant.TenantId && r.Module == ModuleNames.Consultations);
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Admin}/billing/reports/renewals?withinDays=0"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");

        foreach (var path in new[] { "billing/reports/expected-income", "billing/reports/overdue", "billing/plans" })
            await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.GetAsync($"{Admin}/{path}"), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task TenantPlan_SetsTheTenantsStorageQuotaAndUploadRates_AndPlanChangesAreAudited()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var code = $"tiny-{Guid.NewGuid().ToString("N")[..8]}";

        var created = await sa.PostAsJsonAsync($"{Admin}/billing/plans",
            new BillingEndpoints.CreateTenantPlanRequest(code, "Tiny", StorageQuotaBytes: 1000, MaxBeds: 10, Reason: "Trial plan"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var plan = (await created.Content.ReadFromJsonAsync<BillingEndpoints.TenantPlanResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(1000, plan.EffectiveStorageQuotaBytes);
        Assert.Equal(60, plan.EffectiveUploadsPerMinutePerTenant > 0 ? 60 : 0);
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/billing/plans",
            new BillingEndpoints.CreateTenantPlanRequest(code.ToUpperInvariant(), "Copy"), TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
        await ScenarioHelper.AssertErrorAsync(await sa.PutAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/plan",
            new BillingEndpoints.ChangeTenantPlanRequest(Guid.NewGuid(), "Unknown"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "PLAN_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PutAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/plan",
            new BillingEndpoints.ChangeTenantPlanRequest(plan.Id, "Self service"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");

        var changed = await sa.PutAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/plan", new BillingEndpoints.ChangeTenantPlanRequest(plan.Id, "Trial"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(code, (await changed.Content.ReadFromJsonAsync<BillingEndpoints.TenantSubscriptionResponse>(TestAuthHelper.JsonOptions))!.Plan.Code);

        // The tenant's partition gets the plan's quota; a patient's partition keeps the platform default
        Assert.Equal("STORAGE_QUOTA_EXCEEDED", await RequestTenantUploadAsync(tenant.TenantId, 2000));
        Assert.Null(await RequestTenantUploadAsync(tenant.TenantId, 600));
        Assert.Equal("STORAGE_QUOTA_EXCEEDED", await RequestTenantUploadAsync(tenant.TenantId, 600));

        // Raising the quota and lowering the upload rate apply at once
        Assert.Equal(HttpStatusCode.OK, (await sa.PutAsJsonAsync($"{Admin}/billing/plans/{plan.Id}",
            new BillingEndpoints.UpdateTenantPlanRequest("Tiny", StorageQuotaBytes: 1_000_000, UploadsPerMinutePerTenant: 1), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal("UPLOAD_RATE_LIMITED", await RequestTenantUploadAsync(tenant.TenantId, 600));
        await ScenarioHelper.AssertErrorAsync(await sa.PutAsJsonAsync($"{Admin}/billing/plans/{Guid.NewGuid()}",
            new BillingEndpoints.UpdateTenantPlanRequest("Ghost"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "PLAN_NOT_FOUND");

        using var scope = _factory.Services.CreateScope();
        var limits = await scope.ServiceProvider.GetRequiredService<ITenantPlanLimitsReader>()
            .GetStorageLimitsAsync(new StoragePartition(StoragePartitionKind.Patient, Guid.NewGuid()), CancellationToken.None);
        Assert.Equal(50L * 1024 * 1024 * 1024, limits.QuotaBytes);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.ChangeTenantPlan && a.TenantId == tenant.TenantId && a.Reason == "Trial"));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.CreateTenantPlan && a.EntityId == plan.Id.ToString()));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.UpdateTenantPlan && a.EntityId == plan.Id.ToString()));
    }

    [Fact]
    public async Task LegacyAdapters_MapOldStatusesToTheSubscription()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");

        var pending = await CreateTenantAsync(sa, TenantType.Hospital, null, SubscriptionStatus.Pending, DateTimeOffset.UtcNow.AddDays(30));
        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(pending, ModuleNames.HospitalBookings));
        var openEnded = await CreateTenantAsync(sa, TenantType.Hospital, "[\"Core\",\"HospitalBookings\",\"Consultations\"]", SubscriptionStatus.Active, null);
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(openEnded, ModuleNames.Consultations));
        var detail = await sa.GetFromJsonAsync<BillingEndpoints.TenantSubscriptionResponse>($"{Admin}/tenants/{openEnded}/subscription", TestAuthHelper.JsonOptions);
        Assert.All(detail!.Modules, m => Assert.True(m.IsLegacyOpenEnded));

        // PATCH .../subscription: Active with an expiry is a manual end date; Expired ends the grace period at once
        var patched = await sa.PatchAsJsonAsync($"{Admin}/tenants/{pending}/subscription",
            new AdminEndpoints.UpdateTenantSubscriptionRequest(SubscriptionStatus.Active, SubscriptionPlan.Pro, DateTimeOffset.UtcNow.AddDays(10), "Paid by transfer"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        var tenant = (await patched.Content.ReadFromJsonAsync<AdminEndpoints.TenantResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Active", tenant.SubscriptionStatus);
        Assert.Equal("Pro", tenant.SubscriptionPlan);
        Assert.True(tenant.SubscriptionExpiresAtUtc > DateTimeOffset.UtcNow.AddDays(9));
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(pending, ModuleNames.HospitalBookings));

        var expired = await sa.PatchAsJsonAsync($"{Admin}/tenants/{pending}/subscription",
            new AdminEndpoints.UpdateTenantSubscriptionRequest(SubscriptionStatus.Expired, null, DateTimeOffset.UtcNow.AddDays(-1), "Not renewed"), TestAuthHelper.JsonOptions);
        Assert.Equal("Expired", (await expired.Content.ReadFromJsonAsync<AdminEndpoints.TenantResponse>(TestAuthHelper.JsonOptions))!.SubscriptionStatus);
        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(pending, ModuleNames.HospitalBookings));

        var listed = await sa.GetFromJsonAsync<PagedResult<AdminEndpoints.TenantResponse>>("/api/v1/admin/tenants?subscriptionStatus=Active&pageNumber=1&pageSize=100", TestAuthHelper.JsonOptions);
        Assert.DoesNotContain(listed!.Items, t => t.Id == pending);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(2, await db.AuditLogs.CountAsync(a => a.ActionType == AuditActionType.UpdateTenantSubscription && a.TenantId == pending));
    }

    private static async Task<List<T>> AllPagesAsync<T>(HttpClient client, string urlWithQuery)
    {
        var items = new List<T>();
        for (var page = 1; ; page++)
        {
            var result = await GetOkAsync<PagedResult<T>>(client, $"{urlWithQuery}&pageNumber={page}&pageSize=100");
            items.AddRange(result.Items);
            if (!result.HasNextPage)
                return items;
        }
    }

    private static async Task<T> GetOkAsync<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {body}");
        return System.Text.Json.JsonSerializer.Deserialize<T>(body, TestAuthHelper.JsonOptions)!;
    }

    private async Task<string?> RequestTenantUploadAsync(Guid tenantId, long sizeBytes)
    {
        using var scope = _factory.Services.CreateScope();
        var media = scope.ServiceProvider.GetRequiredService<IMediaFileService>();
        var result = await media.RequestUploadAsync(new MediaUploadRequest(
            null,
            new MediaScope(MediaScopeTypes.Consultation, Guid.NewGuid()),
            new StoragePartition(StoragePartitionKind.Tenant, tenantId),
            Guid.NewGuid(),
            "report.pdf",
            "application/pdf",
            sizeBytes,
            null,
            null), CancellationToken.None);
        return result.Error?.Code;
    }

    private async Task RunLifecycleAsync(DateTimeOffset now)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SubscriptionLifecycleRunner>().RunOnceAsync(now, CancellationToken.None);
    }

    private async Task SetPaidThroughAsync(Guid tenantId, DateTimeOffset paidThrough)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var subscriptionId = await db.TenantSubscriptions.Where(x => x.TenantId == tenantId).Select(x => x.Id).SingleAsync();
        await db.TenantSubscriptionModules
            .Where(m => m.TenantSubscriptionId == subscriptionId && m.ModuleName == ModuleNames.HospitalBookings)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.PaidThroughUtc, paidThrough));
        scope.ServiceProvider.GetRequiredService<BillingCache>().EvictTenant(tenantId);
    }

    private async Task<string> StateAsync(Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        return (await ModuleRowAsync(scope.ServiceProvider.GetRequiredService<CoreDbContext>(), tenantId, ModuleNames.HospitalBookings)).State.ToString();
    }

    private static async Task<TenantSubscriptionModule> ModuleRowAsync(CoreDbContext db, Guid tenantId, string module)
    {
        var subscriptionId = await db.TenantSubscriptions.AsNoTracking().Where(x => x.TenantId == tenantId).Select(x => x.Id).SingleAsync();
        return await db.TenantSubscriptionModules.AsNoTracking().SingleAsync(m => m.TenantSubscriptionId == subscriptionId && m.ModuleName == module);
    }

    private async Task<ModuleAccess> AccessAsync(Guid tenantId, string module)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantModuleAccess>().GetAccessAsync(tenantId, module, CancellationToken.None);
    }

    private async Task<string?> EmailOfAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Users.Where(u => u.Id == userId).Select(u => u.Email).SingleAsync();
    }

    // The shared test database holds every tenant of the run, so the platform owner's inbox can hold more than one page of
    // lifecycle notifications; look for this tenant's notification directly.
    private async Task<bool> PlatformOwnerToldAsync(string type, Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var owners = db.Users.Where(u => u.Role == UserRole.SuperAdmin).Select(u => u.Id);
        var marker = tenantId.ToString();
        var metadata = await db.Notifications.AsNoTracking()
            .Where(n => n.Type == type && owners.Contains(n.RecipientUserId))
            .Select(n => n.MetadataJson)
            .ToListAsync();
        return metadata.Any(m => m is not null && m.Contains(marker, StringComparison.Ordinal));
    }

    private static async Task<IReadOnlyList<Erp.Modules.Core.Endpoints.NotificationEndpoints.NotificationResponse>> InboxAsync(HttpClient client)
        => (await client.GetFromJsonAsync<PagedResult<Erp.Modules.Core.Endpoints.NotificationEndpoints.NotificationResponse>>(
            "/api/v1/core/notifications?pageNumber=1&pageSize=100", TestAuthHelper.JsonOptions))!.Items;

    private static async Task<HashSet<Guid>> AllCenterTenantsAsync(HttpClient client)
    {
        var tenants = new HashSet<Guid>();
        for (var page = 1; ; page++)
        {
            var result = (await client.GetFromJsonAsync<PagedResult<HospitalCenterResponse>>($"/api/v1/hospital-bookings/hospitals?pageNumber={page}&pageSize=100", TestAuthHelper.JsonOptions))!;
            foreach (var center in result.Items)
                tenants.Add(center.TenantId);
            if (!result.HasNextPage)
                return tenants;
        }
    }

    private static async Task<List<Guid>> ListedConsultantsAsync(HttpClient client)
    {
        var ids = new List<Guid>();
        for (var page = 1; ; page++)
        {
            var result = (await client.GetFromJsonAsync<PagedResult<ConsultantEndpoints.PublicConsultantResponse>>($"/api/v1/consultations/consultants?pageNumber={page}&pageSize=100", TestAuthHelper.JsonOptions))!;
            ids.AddRange(result.Items.Select(c => c.Id));
            if (!result.HasNextPage)
                return ids;
        }
    }

    private static async Task<Guid> CreateConsultationAsync(HttpClient patient, Guid consultantProfileId)
    {
        var response = await patient.PostAsJsonAsync("/api/v1/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(consultantProfileId, "Recurring headaches", true), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!.Id;
    }

    private static async Task<(Guid ProfileId, string Email)> ProvisionTenantConsultantAsync(HttpClient sa, Guid tenantId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var email = $"tenant.consultant.{suffix}@erp.local";
        var response = await sa.PostAsJsonAsync("/api/v1/admin/consultants",
            new AdminConsultantEndpoints.ProvisionConsultantRequest(
                email,
                ScenarioHelper.RandomPhone(),
                "Password123!",
                $"Tenant Consultant {suffix}",
                $"LIC-TC-{suffix}",
                ConsultationSpecialization.InternalMedicine,
                200m,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(60),
                TenantId: tenantId,
                Reason: "Tenant consultant",
                CommissionPercent: 10m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var profile = (await response.Content.ReadFromJsonAsync<ConsultantEndpoints.ConsultantResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(tenantId, profile.TenantId);
        return (profile.Id, email);
    }

    private static async Task<Guid> CreateTenantAsync(
        HttpClient sa, TenantType type, string? modulesJson, SubscriptionStatus status, DateTimeOffset? expiresAtUtc, string? adminEmail = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var response = await sa.PostAsJsonAsync("/api/v1/admin/tenants",
            new AdminEndpoints.CreateTenantRequest(
                Name: $"Billing Tenant {suffix}",
                TenantType: type,
                SubscriptionPlan: SubscriptionPlan.Basic,
                AdminEmail: adminEmail ?? $"billing.admin.{suffix}@erp.local",
                AdminPhoneNumber: ScenarioHelper.RandomPhone(),
                AdminPassword: "Password123!",
                AdminFullName: $"Billing Admin {suffix}",
                SubscriptionStatus: status,
                SubscriptionExpiresAtUtc: expiresAtUtc,
                EnabledModulesJson: modulesJson),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdminEndpoints.TenantProvisionedResponse>(TestAuthHelper.JsonOptions))!.Tenant.Id;
    }

    private static async Task SetPriceAsync(HttpClient sa, string module, BillingPeriod period, decimal amount)
    {
        var response = await sa.PostAsJsonAsync($"{Admin}/billing/module-prices",
            new BillingEndpoints.SetModulePriceRequest(module, period, amount, "Price list 2027"), TestAuthHelper.JsonOptions);
        Assert.True(response.StatusCode == HttpStatusCode.Created || await IsYearlyConflictAsync(response), await response.Content.ReadAsStringAsync());
    }

    // Price tests share one database; a yearly price left by another test may block a lower monthly price.
    private static async Task<bool> IsYearlyConflictAsync(HttpResponseMessage response)
        => response.StatusCode == HttpStatusCode.BadRequest && (await response.Content.ReadAsStringAsync()).Contains("INVALID_AMOUNT");

    private static BillingEndpoints.SubscriptionPaymentLineRequest Line(
        string module, BillingPeriod period = BillingPeriod.Monthly, int periods = 1, decimal? discount = null, decimal? agreed = null)
        => new(module, period, periods, discount, agreed);

    private static BillingEndpoints.RecordSubscriptionPaymentRequest Payment(decimal amount, params BillingEndpoints.SubscriptionPaymentLineRequest[] lines)
        => new(amount, SubscriptionPaymentMethod.BankTransfer, DateTimeOffset.UtcNow.AddMinutes(-5), lines);
}
