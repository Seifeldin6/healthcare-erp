using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Erp.Api.Services;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Hubs;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Sessions;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class DevicesAndBranchSessionsTests
{
    private const string ReadPath = "/api/core/notifications/unread-count";

    private readonly ErpTestWebApplicationFactory _factory;

    public DevicesAndBranchSessionsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RegisterDevice_ShowsTheKeyOnce_StoresOnlyItsHash_AndIsAudited()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();

        var registered = await RegisterDeviceAsync(tenant.TenantAdmin.Client, "Front desk PC", tenant.CenterId);
        Assert.StartsWith("erpdev_", registered.DeviceKey);
        Assert.Equal(registered.DeviceKey[..RegisteredDevice.DisplayPrefixLength], registered.Device.KeyPrefix);
        Assert.Equal("Active", registered.Device.Status);
        Assert.Equal(tenant.CenterId, registered.Device.BranchId);

        var listResponse = await tenant.TenantAdmin.Client.GetAsync("/api/tenant/devices");
        var listRaw = await listResponse.Content.ReadAsStringAsync();
        Assert.True(listResponse.IsSuccessStatusCode, listRaw);
        Assert.DoesNotContain(registered.DeviceKey, listRaw);
        Assert.Contains(registered.Device.KeyPrefix, listRaw);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var stored = await db.RegisteredDevices.AsNoTracking().SingleAsync(d => d.Id == registered.Device.Id);
        Assert.NotEqual(registered.DeviceKey, stored.DeviceKeyHash);
        Assert.Equal(RegisteredDevice.HashKey(registered.DeviceKey), stored.DeviceKeyHash);

        var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.RegisterDevice && a.EntityId == registered.Device.Id.ToString());
        Assert.Equal(tenant.TenantId, audit.TenantId);
        Assert.Equal(tenant.TenantAdmin.UserId, audit.UserId);
        Assert.DoesNotContain(registered.DeviceKey, audit.NewValuesJson ?? string.Empty);
    }

    [Fact]
    public async Task DeviceLogin_SetsTheBranchAndSessionClaims_AndRefusesUnknownRevokedAndForeignDevices()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var device = await RegisterDeviceAsync(tenant.TenantAdmin.Client, "Doctor tablet", tenant.CenterId);
        var otherBranch = await AddBranchAsync(tenant.TenantId, "Annex");

        // The registered device wins over a branch sent with it
        var login = await LoginAsync(s.Root, await EmailOfAsync(tenant.Doctor.UserId), device.DeviceKey, otherBranch);
        Assert.Equal(tenant.CenterId, login.BranchId);
        Assert.False(login.BranchSelectionRequired);
        Assert.NotNull(login.SessionId);
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(login.AccessToken).Claims.ToDictionary(c => c.Type, c => c.Value);
        Assert.Equal(tenant.CenterId.ToString(), claims["branch_id"]);
        Assert.Equal(login.SessionId.ToString(), claims["sid"]);
        Assert.Equal(device.Device.Id.ToString(), claims["did"]);
        Assert.Equal(HttpStatusCode.OK, (await ClientFor(login.AccessToken).GetAsync(ReadPath)).StatusCode);

        var doctorEmail = await EmailOfAsync(tenant.Doctor.UserId);
        await ScenarioHelper.AssertErrorAsync(await RawLoginAsync(s.Root, doctorEmail, "erpdev_" + new string('x', 40)), HttpStatusCode.Unauthorized, "DEVICE_KEY_INVALID");
        await ScenarioHelper.AssertErrorAsync(await RawLoginAsync(s.Root, await EmailOfAsync(other.Doctor.UserId), device.DeviceKey), HttpStatusCode.Forbidden, "DEVICE_TENANT_MISMATCH");
        await ScenarioHelper.AssertErrorAsync(await RawLoginAsync(s.Root, await EmailOfAsync(patient.UserId), device.DeviceKey), HttpStatusCode.Forbidden, "DEVICE_TENANT_MISMATCH");

        // A device key is never probed without valid credentials
        var wrongPassword = await s.Root.PostAsJsonAsync("/api/core/auth/login",
            new AuthEndpoints.LoginRequest(doctorEmail, "wrong-password", device.DeviceKey), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(wrongPassword, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");

        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}/revoke", new DeviceEndpoints.RevokeDeviceRequest("Device lost"), TestAuthHelper.JsonOptions)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await RawLoginAsync(s.Root, doctorEmail, device.DeviceKey), HttpStatusCode.Forbidden, "DEVICE_REVOKED");
    }

    [Fact]
    public async Task DeviceEndpoints_AreTenantAdminOnly_AndNeverReachAnotherTenantsBranchOrDevice()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        var device = await RegisterDeviceAsync(tenant.TenantAdmin.Client, "Nurse station", tenant.CenterId);

        var body = new DeviceEndpoints.RegisterDeviceRequest("Intruder", tenant.CenterId);
        foreach (var client in new[] { tenant.Reception.Client, tenant.Doctor.Client, tenant.Nurse.Client, sa })
        {
            await ScenarioHelper.AssertErrorAsync(await client.PostAsJsonAsync("/api/tenant/devices", body, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
            await ScenarioHelper.AssertErrorAsync(await client.GetAsync("/api/tenant/devices"), HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        // Another tenant's branch cannot be used, at registration or when moving a device
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync(
            "/api/tenant/devices", new DeviceEndpoints.RegisterDeviceRequest("Foreign", other.CenterId), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}", new DeviceEndpoints.UpdateDeviceRequest(BranchId: other.CenterId), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");

        // Another tenant's administrator sees nothing of the device
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}", new DeviceEndpoints.UpdateDeviceRequest("Stolen"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "DEVICE_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PostAsync($"/api/tenant/devices/{device.Device.Id}/rotate-key", null), HttpStatusCode.NotFound, "DEVICE_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}/revoke", new DeviceEndpoints.RevokeDeviceRequest("Not mine"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "DEVICE_NOT_FOUND");
        var foreignList = await other.TenantAdmin.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<DeviceEndpoints.DeviceResponse>>("/api/tenant/devices", TestAuthHelper.JsonOptions);
        Assert.Empty(foreignList!.Items);

        // Own tenant: rename and move work, audited, and nothing needs a branch name to be unique
        var annex = await AddBranchAsync(tenant.TenantId, "Annex");
        var moved = await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}", new DeviceEndpoints.UpdateDeviceRequest("Nurse station 2", annex), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var response = (await moved.Content.ReadFromJsonAsync<DeviceEndpoints.DeviceResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(annex, response.BranchId);
        Assert.Equal("Annex", response.BranchName);

        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}", new DeviceEndpoints.UpdateDeviceRequest(), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}/revoke", new DeviceEndpoints.RevokeDeviceRequest(""), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.ActionType == AuditActionType.MoveDevice && a.EntityId == device.Device.Id.ToString() && a.TenantId == tenant.TenantId));
    }

    [Fact]
    public async Task LoginWithoutABranch_StillWorks_AndSelectBranchStartsAndSwitchesTheBranchSession()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var annex = await AddBranchAsync(tenant.TenantId, "Annex");
        var email = await EmailOfAsync(tenant.Doctor.UserId);

        var login = await LoginAsync(s.Root, email);
        Assert.Null(login.BranchId);
        Assert.True(login.BranchSelectionRequired);
        Assert.DoesNotContain(new JwtSecurityTokenHandler().ReadJwtToken(login.AccessToken).Claims, c => c.Type == "branch_id");
        Assert.Equal(HttpStatusCode.OK, (await ClientFor(login.AccessToken).GetAsync(ReadPath)).StatusCode);

        var patientLogin = await LoginAsync(s.Root, await EmailOfAsync(patient.UserId));
        Assert.False(patientLogin.BranchSelectionRequired);
        Assert.NotNull(patientLogin.SessionId);

        // An unregistered device may name its branch at sign-in; a foreign or unknown branch is refused
        var named = await LoginAsync(s.Root, email, branchId: tenant.CenterId);
        Assert.Equal(tenant.CenterId, named.BranchId);
        Assert.False(named.BranchSelectionRequired);
        await ScenarioHelper.AssertErrorAsync(await RawLoginAsync(s.Root, email, branchId: other.CenterId), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await RawLoginAsync(s.Root, email, branchId: Guid.NewGuid()), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");

        // Selecting the branch after sign-in: new token, the old one is no longer valid
        var doctor = ClientFor(login.AccessToken);
        await ScenarioHelper.AssertErrorAsync(await SelectBranchAsync(doctor, other.CenterId), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");
        var selected = await SelectBranchOkAsync(doctor, tenant.CenterId);
        Assert.Equal(tenant.CenterId, selected.BranchId);
        Assert.NotEqual(login.SessionId, selected.SessionId);
        Assert.Equal(tenant.CenterId.ToString(), new JwtSecurityTokenHandler().ReadJwtToken(selected.AccessToken).Claims.Single(c => c.Type == "branch_id").Value);
        await ScenarioHelper.AssertErrorAsync(await doctor.GetAsync(ReadPath), HttpStatusCode.Unauthorized, "SESSION_REVOKED");

        // Switching branch ends the session and starts another; the refresh token carries on
        var switched = await SelectBranchOkAsync(ClientFor(selected.AccessToken), annex);
        Assert.Equal(annex, switched.BranchId);
        var refreshed = await s.Root.PostAsJsonAsync("/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(login.RefreshToken), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Equal(annex, (await refreshed.Content.ReadFromJsonAsync<AuthEndpoints.RefreshResponse>(TestAuthHelper.JsonOptions))!.BranchId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var firstSession = await db.BranchSessions.AsNoTracking().SingleAsync(x => x.Id == login.SessionId);
            Assert.Equal(SessionEndReason.BranchSwitched, (await db.BranchSessions.AsNoTracking().SingleAsync(x => x.Id == selected.SessionId)).EndReason);
            Assert.Equal(BranchSource.None, firstSession.BranchSource);
            Assert.Equal(BranchSource.UserSelected, (await db.BranchSessions.AsNoTracking().SingleAsync(x => x.Id == switched.SessionId)).BranchSource);
        }

        // Only tenant staff work in a branch, and a registered device cannot switch
        await ScenarioHelper.AssertErrorAsync(await SelectBranchAsync(ClientFor(patientLogin.AccessToken), tenant.CenterId), HttpStatusCode.Forbidden, "FORBIDDEN");
        var device = await RegisterDeviceAsync(tenant.TenantAdmin.Client, "Fixed PC", tenant.CenterId);
        var deviceLogin = await LoginAsync(s.Root, await EmailOfAsync(tenant.Nurse.UserId), device.DeviceKey);
        await ScenarioHelper.AssertErrorAsync(await SelectBranchAsync(ClientFor(deviceLogin.AccessToken), annex), HttpStatusCode.Conflict, "BRANCH_SWITCH_NOT_ALLOWED");
    }

    [Fact]
    public async Task RotatingAKeyEndsTheOldOne_AndRevokingADeviceEndsItsSessionsAtOnce()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var device = await RegisterDeviceAsync(tenant.TenantAdmin.Client, "Reception PC", tenant.CenterId);
        var email = await EmailOfAsync(tenant.Reception.UserId);
        var filter = _factory.Services.GetRequiredService<SessionValidationHubFilter>();

        var rotatedRes = await tenant.TenantAdmin.Client.PostAsync($"/api/tenant/devices/{device.Device.Id}/rotate-key", null);
        Assert.Equal(HttpStatusCode.OK, rotatedRes.StatusCode);
        var rotated = (await rotatedRes.Content.ReadFromJsonAsync<DeviceEndpoints.DeviceKeyResponse>(TestAuthHelper.JsonOptions))!;
        Assert.NotEqual(device.DeviceKey, rotated.DeviceKey);
        await ScenarioHelper.AssertErrorAsync(await RawLoginAsync(s.Root, email, device.DeviceKey), HttpStatusCode.Unauthorized, "DEVICE_KEY_INVALID");

        var login = await LoginAsync(s.Root, email, rotated.DeviceKey);
        var connection = await ConnectAsync(filter, login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await ClientFor(login.AccessToken).GetAsync(ReadPath)).StatusCode);

        var revoked = await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}/revoke", new DeviceEndpoints.RevokeDeviceRequest("Device lost"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        Assert.Equal("Revoked", (await revoked.Content.ReadFromJsonAsync<DeviceEndpoints.DeviceResponse>(TestAuthHelper.JsonOptions))!.Status);

        // The session, its refresh token and its hub connection all end at once
        await ScenarioHelper.AssertErrorAsync(await ClientFor(login.AccessToken).GetAsync(ReadPath), HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsJsonAsync(
            "/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(login.RefreshToken), TestAuthHelper.JsonOptions), HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");
        Assert.True(connection.Aborted);

        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsync($"/api/tenant/devices/{device.Device.Id}/rotate-key", null), HttpStatusCode.Forbidden, "DEVICE_REVOKED");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/devices/{device.Device.Id}", new DeviceEndpoints.UpdateDeviceRequest("Renamed"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "DEVICE_REVOKED");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(SessionEndReason.DeviceRevoked, (await db.BranchSessions.AsNoTracking().SingleAsync(x => x.Id == login.SessionId)).EndReason);
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.ActionType == AuditActionType.RotateDeviceKey && a.EntityId == device.Device.Id.ToString()));
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.ActionType == AuditActionType.RevokeDevice && a.EntityId == device.Device.Id.ToString() && a.Reason == "Device lost"));
    }

    [Fact]
    public async Task Sessions_AreListedAndSignedOutRemotely_ByTheirOwnerAndByTheTenantAdminOnly()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var filter = _factory.Services.GetRequiredService<SessionValidationHubFilter>();
        var email = await EmailOfAsync(tenant.Doctor.UserId);

        var first = await LoginAsync(s.Root, email, branchId: tenant.CenterId);
        var second = await LoginAsync(s.Root, email);
        var firstClient = ClientFor(first.AccessToken);
        var secondConnection = await ConnectAsync(filter, second.AccessToken);

        var list = await firstClient.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<SessionEndpoints.SessionResponse>>("/api/core/me/sessions", TestAuthHelper.JsonOptions);
        Assert.Contains(list!.Items, i => i.Id == second.SessionId);
        Assert.Single(list.Items, i => i.IsCurrent && i.Id == first.SessionId);
        Assert.Equal(tenant.CenterId, list.Items.Single(i => i.Id == first.SessionId).BranchId);

        // A user cannot reach another user's session, in the same tenant or another
        var colleague = await tenant.Reception.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<SessionEndpoints.SessionResponse>>("/api/core/me/sessions", TestAuthHelper.JsonOptions);
        Assert.DoesNotContain(colleague!.Items, i => i.Id == first.SessionId);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsync($"/api/core/me/sessions/{first.SessionId}/sign-out", null), HttpStatusCode.NotFound, "SESSION_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.Doctor.Client.PostAsync($"/api/core/me/sessions/{first.SessionId}/sign-out", null), HttpStatusCode.NotFound, "SESSION_NOT_FOUND");

        // The owner signs the second session out from the first: its token, refresh token and hub connection end
        var signedOut = await firstClient.PostAsync($"/api/core/me/sessions/{second.SessionId}/sign-out", null);
        Assert.Equal(HttpStatusCode.OK, signedOut.StatusCode);
        var ended = (await signedOut.Content.ReadFromJsonAsync<SessionEndpoints.SessionResponse>(TestAuthHelper.JsonOptions))!;
        Assert.False(ended.IsOpen);
        Assert.Equal("RemoteSignOut", ended.EndReason);
        await ScenarioHelper.AssertErrorAsync(await ClientFor(second.AccessToken).GetAsync(ReadPath), HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsJsonAsync(
            "/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(second.RefreshToken), TestAuthHelper.JsonOptions), HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");
        Assert.True(secondConnection.Aborted);
        Assert.Equal(HttpStatusCode.OK, (await firstClient.GetAsync(ReadPath)).StatusCode);

        // The TenantAdmin lists and signs out staff sessions of the tenant only
        var staffList = await tenant.TenantAdmin.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<SessionEndpoints.SessionResponse>>(
            $"/api/tenant/staff/{tenant.Doctor.UserId}/sessions", TestAuthHelper.JsonOptions);
        Assert.Contains(staffList!.Items, i => i.Id == first.SessionId);
        Assert.DoesNotContain(staffList.Items, i => i.Id == second.SessionId);

        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.GetAsync($"/api/tenant/staff/{tenant.Doctor.UserId}/sessions"), HttpStatusCode.NotFound, "USER_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PostAsync(
            $"/api/tenant/staff/{tenant.Doctor.UserId}/sessions/{first.SessionId}/sign-out", null), HttpStatusCode.NotFound, "USER_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsync(
            $"/api/tenant/staff/{tenant.Reception.UserId}/sessions/{first.SessionId}/sign-out", null), HttpStatusCode.NotFound, "SESSION_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.GetAsync($"/api/tenant/staff/{tenant.Doctor.UserId}/sessions"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await tenant.Doctor.Client.PostAsync(
            $"/api/tenant/staff/{tenant.Doctor.UserId}/sessions/{first.SessionId}/sign-out", null), HttpStatusCode.Forbidden, "FORBIDDEN");

        // The first session has an open hub connection and a stale last-seen time, so its revalidation would also write
        // the session row; the remote sign-out must still close the connection and refuse the token at once.
        var firstConnection = await ConnectAsync(filter, first.AccessToken);
        using (var staleScope = _factory.Services.CreateScope())
        {
            var staleDb = staleScope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await staleDb.BranchSessions.Where(x => x.Id == first.SessionId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LastSeenAtUtc, DateTimeOffset.UtcNow.AddMinutes(-10)));
        }

        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsync(
            $"/api/tenant/staff/{tenant.Doctor.UserId}/sessions/{first.SessionId}/sign-out", null)).StatusCode);
        Assert.True(firstConnection.Aborted);
        await ScenarioHelper.AssertErrorAsync(await firstClient.GetAsync(ReadPath), HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsJsonAsync(
            "/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(first.RefreshToken), TestAuthHelper.JsonOptions), HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.SignOutStaffSession && a.EntityId == first.SessionId.ToString());
        Assert.Equal(tenant.TenantId, audit.TenantId);
        Assert.Equal(tenant.TenantAdmin.UserId, audit.UserId);
    }

    [Fact]
    public async Task Refresh_KeepsTheSession_Logout_EndsIt_AndAnIdleSessionResumesAfterTheSweep()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var device = await RegisterDeviceAsync(tenant.TenantAdmin.Client, "Ward PC", tenant.CenterId);
        var email = await EmailOfAsync(tenant.Nurse.UserId);

        var login = await LoginAsync(s.Root, email, device.DeviceKey);
        var refreshed = await s.Root.PostAsJsonAsync("/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(login.RefreshToken), TestAuthHelper.JsonOptions);
        var afterRefresh = (await refreshed.Content.ReadFromJsonAsync<AuthEndpoints.RefreshResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(login.SessionId, afterRefresh.SessionId);
        Assert.Equal(tenant.CenterId, afterRefresh.BranchId);

        // The idle sweep ends the session at its last request time; the refresh token resumes with a new session
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var lastSeen = DateTimeOffset.UtcNow.AddHours(-20);
            await db.BranchSessions.Where(x => x.Id == login.SessionId).ExecuteUpdateAsync(x => x.SetProperty(y => y.LastSeenAtUtc, lastSeen));
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<BranchSessionSweeper>().SweepAsync(DateTimeOffset.UtcNow, CancellationToken.None));

            var ended = await db.BranchSessions.AsNoTracking().SingleAsync(x => x.Id == login.SessionId);
            Assert.Equal(SessionEndReason.Expired, ended.EndReason);
            Assert.Equal(lastSeen.ToUnixTimeSeconds(), ended.SignedOutAtUtc!.Value.ToUnixTimeSeconds());
        }

        await ScenarioHelper.AssertErrorAsync(await ClientFor(afterRefresh.AccessToken).GetAsync(ReadPath), HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        var resumedRes = await s.Root.PostAsJsonAsync("/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(afterRefresh.RefreshToken), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, resumedRes.StatusCode);
        var resumed = (await resumedRes.Content.ReadFromJsonAsync<AuthEndpoints.RefreshResponse>(TestAuthHelper.JsonOptions))!;
        Assert.NotEqual(login.SessionId, resumed.SessionId);
        Assert.Equal(tenant.CenterId, resumed.BranchId);
        var resumedClient = ClientFor(resumed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await resumedClient.GetAsync(ReadPath)).StatusCode);

        // Logout ends the session and the token tied to it
        var logout = await resumedClient.PostAsJsonAsync("/api/core/auth/logout", new AuthEndpoints.LogoutRequest(resumed.RefreshToken), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await resumedClient.GetAsync(ReadPath), HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        await ScenarioHelper.AssertErrorAsync(await s.Root.PostAsJsonAsync(
            "/api/core/auth/refresh", new AuthEndpoints.RefreshRequest(resumed.RefreshToken), TestAuthHelper.JsonOptions), HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(SessionEndReason.SignOut, (await verifyDb.BranchSessions.AsNoTracking().SingleAsync(x => x.Id == resumed.SessionId)).EndReason);
    }

    [Fact]
    public async Task DeactivatingAUser_EndsTheirOpenSessions()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var login = await LoginAsync(s.Root, await EmailOfAsync(tenant.Reception.UserId), branchId: tenant.CenterId);

        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/staff/{tenant.Reception.UserId}/status", new TenantEndpoints.UpdateTenantStaffStatusRequest(false, "Left"), TestAuthHelper.JsonOptions)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var session = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().BranchSessions.AsNoTracking().SingleAsync(x => x.Id == login.SessionId);
        Assert.Equal(SessionEndReason.UserRevoked, session.EndReason);
        Assert.NotNull(session.SignedOutAtUtc);
    }

    [Fact]
    public async Task BranchActivityReport_AggregatesClippedTimePerBranchAndStaff_ForTheOwnTenantOnly()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        var annex = await AddBranchAsync(tenant.TenantId, "Annex");
        var day = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            AddSession(db, tenant.Doctor.UserId, tenant.TenantId, tenant.CenterId, day.AddHours(10), day.AddHours(12));
            AddSession(db, tenant.Doctor.UserId, tenant.TenantId, tenant.CenterId, day.AddHours(12.5), day.AddHours(13));
            AddSession(db, tenant.Nurse.UserId, tenant.TenantId, annex, day.AddHours(11), day.AddHours(11.5));
            AddSession(db, tenant.Reception.UserId, tenant.TenantId, null, day.AddHours(9), day.AddHours(12));
            AddSession(db, other.Doctor.UserId, other.TenantId, other.CenterId, day.AddHours(10), day.AddHours(12));
            await db.SaveChangesAsync();
        }

        var range = $"from={Uri.EscapeDataString(day.AddHours(11).ToString("O"))}&to={Uri.EscapeDataString(day.AddHours(13).ToString("O"))}";
        var report = await GetReportAsync(tenant.TenantAdmin.Client, $"/api/tenant/reports/branch-activity?{range}&pageSize=50");
        Assert.Equal(3, report.Rows.TotalCount);
        var doctor = report.Rows.Items.Single(r => r.UserId == tenant.Doctor.UserId);
        Assert.Equal(tenant.CenterId, doctor.BranchId);
        Assert.Equal(2, doctor.Sessions);
        Assert.Equal(3600 + 1800, doctor.SignedInSeconds);
        Assert.Equal(day.AddHours(10), doctor.FirstSignInAtUtc);
        Assert.Equal(day.AddHours(13), doctor.LastSignOutAtUtc);
        var nurse = report.Rows.Items.Single(r => r.UserId == tenant.Nurse.UserId);
        Assert.Equal(annex, nurse.BranchId);
        Assert.Equal("Annex", nurse.BranchName);
        Assert.Equal(1800, nurse.SignedInSeconds);
        var reception = report.Rows.Items.Single(r => r.UserId == tenant.Reception.UserId);
        Assert.Null(reception.BranchId);
        Assert.Equal(3600, reception.SignedInSeconds);
        Assert.DoesNotContain(report.Rows.Items, r => r.UserId == other.Doctor.UserId);

        var oneBranch = await GetReportAsync(tenant.TenantAdmin.Client, $"/api/tenant/reports/branch-activity?{range}&branchId={tenant.CenterId}");
        Assert.Equal([tenant.Doctor.UserId], oneBranch.Rows.Items.Select(r => r.UserId));

        var paged = await GetReportAsync(tenant.TenantAdmin.Client, $"/api/tenant/reports/branch-activity?{range}&pageSize=2&pageNumber=2");
        Assert.Single(paged.Rows.Items);
        Assert.Equal(3, paged.Rows.TotalCount);

        // Another tenant's branch, a wrong role and a bad range are all refused
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.GetAsync(
            $"/api/tenant/reports/branch-activity?{range}&branchId={other.CenterId}"), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");
        foreach (var client in new[] { tenant.Reception.Client, tenant.Doctor.Client, sa })
            await ScenarioHelper.AssertErrorAsync(await client.GetAsync($"/api/tenant/reports/branch-activity?{range}"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.GetAsync("/api/tenant/reports/branch-activity"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.GetAsync(
            $"/api/tenant/reports/branch-activity?from={Uri.EscapeDataString(day.ToString("O"))}&to={Uri.EscapeDataString(day.AddDays(400).ToString("O"))}"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
    }

    private static void AddSession(CoreDbContext db, Guid userId, Guid tenantId, Guid? branchId, DateTimeOffset start, DateTimeOffset end)
    {
        var session = BranchSession.Start(userId, tenantId, Guid.NewGuid(), branchId, null, branchId.HasValue ? BranchSource.UserSelected : BranchSource.None, start);
        session.End(SessionEndReason.SignOut, end);
        db.BranchSessions.Add(session);
    }

    private static async Task<SessionEndpoints.BranchActivityResponse> GetReportAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SessionEndpoints.BranchActivityResponse>(TestAuthHelper.JsonOptions))!;
    }

    private async Task<Guid> AddBranchAsync(Guid tenantId, string name)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var center = HospitalCenter.Create(tenantId, name, HospitalCenterType.Clinic, null, null);
        db.HospitalCenters.Add(center);
        await db.SaveChangesAsync();
        return center.Id;
    }

    private static async Task<DeviceEndpoints.DeviceKeyResponse> RegisterDeviceAsync(HttpClient admin, string name, Guid branchId)
    {
        var response = await admin.PostAsJsonAsync("/api/tenant/devices", new DeviceEndpoints.RegisterDeviceRequest(name, branchId), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DeviceEndpoints.DeviceKeyResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static Task<HttpResponseMessage> RawLoginAsync(HttpClient client, string email, string? deviceKey = null, Guid? branchId = null)
        => client.PostAsJsonAsync("/api/core/auth/login", new AuthEndpoints.LoginRequest(email, "Password123!", deviceKey, branchId), TestAuthHelper.JsonOptions);

    private static async Task<AuthEndpoints.LoginResponse> LoginAsync(HttpClient client, string email, string? deviceKey = null, Guid? branchId = null)
    {
        var response = await RawLoginAsync(client, email, deviceKey, branchId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthEndpoints.LoginResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static Task<HttpResponseMessage> SelectBranchAsync(HttpClient client, Guid branchId)
        => client.PostAsJsonAsync("/api/core/auth/select-branch", new AuthEndpoints.SelectBranchRequest(branchId), TestAuthHelper.JsonOptions);

    private static async Task<AuthEndpoints.SelectBranchResponse> SelectBranchOkAsync(HttpClient client, Guid branchId)
    {
        var response = await SelectBranchAsync(client, branchId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthEndpoints.SelectBranchResponse>(TestAuthHelper.JsonOptions))!;
    }

    private HttpClient ClientFor(string accessToken) => TestAuthHelper.CreateAuthenticatedClient(_factory, accessToken);

    private async Task<string> EmailOfAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Users.AsNoTracking()
            .Where(u => u.Id == userId).Select(u => u.Email).SingleAsync();
    }

    private async Task<ConsultationHubInvoker.FakeCallerContext> ConnectAsync(SessionValidationHubFilter filter, string accessToken)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        var claims = jwt.Claims.Select(c => c.Type == JwtRegisteredClaimNames.Sub ? new Claim(ClaimTypes.NameIdentifier, c.Value) : c);
        var context = new ConsultationHubInvoker.FakeCallerContext(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")));
        await filter.OnConnectedAsync(new HubLifetimeContext(context, _factory.Services, new NotificationHub()), _ => Task.CompletedTask);
        Assert.False(context.Aborted);
        return context;
    }
}
