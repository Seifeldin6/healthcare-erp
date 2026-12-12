using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class RefundApprovalModeTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public RefundApprovalModeTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AdminOnly_IsTheDefault_ReceptionAndSuperAdminCannotRefund()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);

        var settings = await tenant.TenantAdmin.Client.GetFromJsonAsync<RefundApprovalEndpoints.RefundSettingsResponse>("/api/tenant/refund-settings", TestAuthHelper.JsonOptions);
        Assert.Equal("AdminOnly", settings!.RefundApprovalMode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.GetAsync("/api/tenant/refund-settings"), HttpStatusCode.Forbidden, "FORBIDDEN");

        await ScenarioHelper.AssertErrorAsync(await Approve(tenant.Reception.Client, paymentId), HttpStatusCode.Forbidden, "REFUND_APPROVAL_NOT_PERMITTED");
        var sa = await s.LoginAsync("superadmin@erp.local");
        await ScenarioHelper.AssertErrorAsync(await Approve(sa, paymentId), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await IssueCode(tenant.TenantAdmin.Client, paymentId), HttpStatusCode.Conflict, "APPROVAL_CODE_NOT_ENABLED");
        await ScenarioHelper.AssertErrorAsync(await IssueCode(tenant.Reception.Client, paymentId), HttpStatusCode.Forbidden, "FORBIDDEN");

        Assert.Equal(HttpStatusCode.OK, (await Approve(tenant.TenantAdmin.Client, paymentId)).StatusCode);
        await AssertPaymentStatusAsync(paymentId, PaymentStatus.Refunded);
    }

    [Fact]
    public async Task ReceptionAllowed_ReceptionRefundsOwnTenantOnly_AndModeChangeIsAudited()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);

        await SetModeAsync(tenant, RefundApprovalMode.ReceptionAllowed);
        await SetModeAsync(other, RefundApprovalMode.ReceptionAllowed);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PutAsJsonAsync(
            "/api/tenant/refund-settings", new RefundApprovalEndpoints.UpdateRefundSettingsRequest(RefundApprovalMode.ReceptionAllowed), TestAuthHelper.JsonOptions),
            HttpStatusCode.Forbidden, "FORBIDDEN");

        // Another tenant's reception is denied even though its own tenant allows reception refunds
        await ScenarioHelper.AssertErrorAsync(await Approve(other.Reception.Client, paymentId), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await Approve(other.TenantAdmin.Client, paymentId), HttpStatusCode.Forbidden, "FORBIDDEN");

        Assert.Equal(HttpStatusCode.OK, (await Approve(tenant.Reception.Client, paymentId)).StatusCode);
        await AssertPaymentStatusAsync(paymentId, PaymentStatus.Refunded);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a =>
            a.ActionType == AuditActionType.UpdateRefundApprovalMode && a.EntityId == tenant.TenantId.ToString() && a.UserId == tenant.TenantAdmin.UserId));
        var approval = await coreDb.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.ApproveRefund && a.EntityId == paymentId.ToString());
        Assert.Equal(tenant.Reception.UserId, approval.UserId);
        Assert.Equal("Reception", JsonValue(approval.NewValuesJson, "ApprovedByRole"));
    }

    [Fact]
    public async Task ReceptionWithApprovalCode_EnforcesAuthorizedIssuer_PaymentBinding_Expiry_AttemptLimit_AndSingleUse()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 4);
        var p1 = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);
        var p2 = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[1].Id);
        var p3 = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[2].Id);
        var otherSlots = await ScenarioHelper.CreateSlotsAsync(other.TenantAdmin.Client, other, other.Doctor.UserId, 1);
        var otherPayment = await s.CreateRefundPendingPaymentAsync(patient.Client, otherSlots[0].Id);

        await SetModeAsync(tenant, RefundApprovalMode.ReceptionWithApprovalCode);
        var reception = tenant.Reception.Client;

        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p1), HttpStatusCode.BadRequest, "APPROVAL_CODE_REQUIRED");

        // Issuer authorization: Doctor needs a grant; Reception can never be granted; other tenants' staff are not found
        await ScenarioHelper.AssertErrorAsync(await IssueCode(tenant.Doctor.Client, p1), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await SetPermission(tenant.TenantAdmin.Client, tenant.Reception.UserId, true), HttpStatusCode.BadRequest, "ROLE_NOT_ELIGIBLE");
        await ScenarioHelper.AssertErrorAsync(await SetPermission(tenant.TenantAdmin.Client, other.Doctor.UserId, true), HttpStatusCode.NotFound, "USER_NOT_FOUND");
        Assert.Equal(HttpStatusCode.OK, (await SetPermission(tenant.TenantAdmin.Client, tenant.Doctor.UserId, true)).StatusCode);
        var settings = await tenant.TenantAdmin.Client.GetFromJsonAsync<RefundApprovalEndpoints.RefundSettingsResponse>("/api/tenant/refund-settings", TestAuthHelper.JsonOptions);
        Assert.Equal("ReceptionWithApprovalCode", settings!.RefundApprovalMode);
        Assert.Contains(settings.AuthorizedCodeIssuers, i => i.UserId == tenant.Doctor.UserId);

        await ScenarioHelper.AssertErrorAsync(await IssueCode(tenant.Doctor.Client, otherPayment), HttpStatusCode.NotFound, "PAYMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await IssueCode(tenant.SecondDoctor.Client, p1), HttpStatusCode.Forbidden, "FORBIDDEN");

        var code1 = await IssueCodeOkAsync(tenant.Doctor.Client, p1);
        Assert.Matches("^[0-9]{6}$", code1.Code);
        Assert.True(code1.ExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(4) && code1.ExpiresAtUtc <= DateTimeOffset.UtcNow.AddMinutes(5).AddSeconds(5));
        using (var scope = factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var stored = await coreDb.RefundApprovalCodes.AsNoTracking().SingleAsync(c => c.Id == code1.CodeId);
            Assert.NotEqual(code1.Code, stored.CodeHash);
            Assert.DoesNotContain(code1.Code, stored.CodeHash);
            var issueAudit = await coreDb.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.IssueRefundApprovalCode && a.EntityId == code1.CodeId.ToString());
            Assert.Equal(tenant.Doctor.UserId, issueAudit.UserId);
            Assert.DoesNotContain(code1.Code, issueAudit.NewValuesJson ?? string.Empty);
        }

        // Wrong payment and wrong code are rejected and audited; nothing is refunded
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p2, code1.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p1, WrongCode(code1.Code)), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        Assert.Equal(0, spy.RefundCalls);

        Assert.Equal(HttpStatusCode.OK, (await Approve(reception, p1, code1.Code)).StatusCode);
        await AssertPaymentStatusAsync(p1, PaymentStatus.Refunded, factory);
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p1, code1.Code), HttpStatusCode.Conflict, "PAYMENT_ALREADY_REFUNDED");

        // Expiry
        var expiring = await IssueCodeOkAsync(tenant.TenantAdmin.Client, p2);
        using (var scope = factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await coreDb.RefundApprovalCodes.Where(c => c.Id == expiring.CodeId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.ExpiresAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1)));
        }
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p2, expiring.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");

        // Attempt limit: after five wrong attempts even the right code is refused
        var limited = await IssueCodeOkAsync(tenant.TenantAdmin.Client, p2);
        for (var i = 0; i < 5; i++)
            await ScenarioHelper.AssertErrorAsync(await Approve(reception, p2, WrongCode(limited.Code)), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p2, limited.Code), HttpStatusCode.Forbidden, "APPROVAL_CODE_LOCKED");

        // Issuer loses authorization: revoking the grant kills outstanding codes, and so does deactivating the issuer
        var revoked = await IssueCodeOkAsync(tenant.Doctor.Client, p2);
        Assert.Equal(HttpStatusCode.OK, (await SetPermission(tenant.TenantAdmin.Client, tenant.Doctor.UserId, false)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await IssueCode(tenant.Doctor.Client, p2), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p2, revoked.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");

        Assert.Equal(HttpStatusCode.OK, (await SetPermission(tenant.TenantAdmin.Client, tenant.Nurse.UserId, true)).StatusCode);
        var fromDeactivated = await IssueCodeOkAsync(tenant.Nurse.Client, p2);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/staff/{tenant.Nurse.UserId}/status", new TenantEndpoints.UpdateTenantStaffStatusRequest(false, "Left the clinic"), TestAuthHelper.JsonOptions)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p2, fromDeactivated.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");

        // Single use: a code consumed by an attempt whose gateway call failed cannot be replayed
        var singleUse = await IssueCodeOkAsync(tenant.TenantAdmin.Client, p2);
        spy.FailRefunds = true;
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p2, singleUse.Code), HttpStatusCode.Conflict, "REFUND_GATEWAY_FAILED");
        spy.FailRefunds = false;
        await AssertPaymentStatusAsync(p2, PaymentStatus.RefundPending, factory);
        await ScenarioHelper.AssertErrorAsync(await Approve(reception, p2, singleUse.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        var fresh = await IssueCodeOkAsync(tenant.TenantAdmin.Client, p2);
        Assert.Equal(HttpStatusCode.OK, (await Approve(reception, p2, fresh.Code)).StatusCode);

        // The tenant admin never needs a code
        Assert.Equal(HttpStatusCode.OK, (await Approve(tenant.TenantAdmin.Client, p3)).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var failures = await coreDb.AuditLogs.AsNoTracking()
                .Where(a => a.ActionType == AuditActionType.FailedRefundApprovalCode && a.UserId == tenant.Reception.UserId)
                .Select(a => a.NewValuesJson!)
                .ToListAsync();
            var failureKinds = failures.Select(f => JsonValue(f, "Failure")).ToList();
            Assert.Contains("WrongCode", failureKinds);
            Assert.Contains("Expired", failureKinds);
            Assert.Contains("AttemptLimitReached", failureKinds);
            Assert.Contains("IssuerNotAuthorized", failureKinds);
            Assert.Contains("NoActiveCode", failureKinds);
            Assert.All(failures, f => Assert.DoesNotContain(code1.Code, f));

            Assert.Equal(3, await coreDb.AuditLogs.AsNoTracking().CountAsync(a => a.ActionType == AuditActionType.UseRefundApprovalCode && a.UserId == tenant.Reception.UserId));
            Assert.Equal(2, await coreDb.AuditLogs.AsNoTracking().CountAsync(a =>
                a.ActionType == AuditActionType.UpdateRefundCodePermission && a.EntityId == tenant.Doctor.UserId.ToString()));
            var p1Approval = await coreDb.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.ApproveRefund && a.EntityId == p1.ToString());
            Assert.Equal(code1.CodeId.ToString(), JsonValue(p1Approval.NewValuesJson, "ApprovalCodeId"));
        }
    }

    private static string? JsonValue(string? json, string property)
        => json is null ? null : System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty(property).ToString();

    private static string WrongCode(string code) => ((int.Parse(code) + 1) % 1_000_000).ToString("D6");

    private static Task<HttpResponseMessage> Approve(HttpClient client, Guid paymentId, string? code = null)
        => client.PostAsJsonAsync(
            $"/api/tenant/payments/{paymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Cancelled ahead of time", code),
            TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> IssueCode(HttpClient client, Guid paymentId)
        => client.PostAsync($"/api/tenant/payments/{paymentId}/approval-codes", null);

    private static async Task<RefundApprovalEndpoints.RefundApprovalCodeResponse> IssueCodeOkAsync(HttpClient client, Guid paymentId)
    {
        var res = await IssueCode(client, paymentId);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<RefundApprovalEndpoints.RefundApprovalCodeResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static Task<HttpResponseMessage> SetPermission(HttpClient tenantAdmin, Guid userId, bool canIssue)
        => tenantAdmin.PutAsJsonAsync(
            $"/api/tenant/staff/{userId}/refund-code-permission",
            new RefundApprovalEndpoints.UpdateRefundCodePermissionRequest(canIssue, "Clinic owner"),
            TestAuthHelper.JsonOptions);

    private static async Task SetModeAsync(TenantScenario tenant, RefundApprovalMode mode)
    {
        var res = await tenant.TenantAdmin.Client.PutAsJsonAsync(
            "/api/tenant/refund-settings", new RefundApprovalEndpoints.UpdateRefundSettingsRequest(mode, "Desk workflow"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    private async Task AssertPaymentStatusAsync(Guid paymentId, PaymentStatus expected, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>? factory = null)
    {
        using var scope = (factory?.Services ?? _factory.Services).CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(expected, (await coreDb.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
    }
}
