using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Sync;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class CareTeamTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public CareTeamTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CareTeam_IsManagedByTheDeskAndTheBookingsDoctor_InTheBookingsTenantOnly_AndTravelsInTheBookingsFeed()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        var path = $"/api/v1/hospital-bookings/bookings/{booking.Id}/care-team";
        var request = new AssignCareTeamNurseRequest(tenant.Nurse.UserId, Guid.NewGuid());

        // Wrong roles, another tenant, another doctor, and staff who are not nurses of this tenant
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        foreach (var client in new[] { tenant.Nurse.Client, patient.Client, superAdmin })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(path, request, TestAuthHelper.JsonOptions)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync(path, request, TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await tenant.SecondDoctor.Client.PostAsJsonAsync(path, request, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        foreach (var notANurse in new[] { tenant.Doctor.UserId, other.Nurse.UserId, Guid.NewGuid() })
            await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(path, request with { NurseUserId = notANurse }, TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "NURSE_NOT_ELIGIBLE");

        // The booking's own doctor assigns with a client-generated id; repeating it is refused, assigning again is a no-op
        var assigned = await tenant.Doctor.Client.PostAsJsonAsync(path, request, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var member = Assert.Single((await assigned.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!.CareTeam!);
        Assert.Equal(request.Id, member.AssignmentId);
        Assert.Equal(tenant.Nurse.UserId, member.NurseUserId);
        Assert.NotNull(member.NurseName);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(path, request, TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
        var repeated = await tenant.Reception.Client.PostAsJsonAsync(path, request with { Id = null }, TestAuthHelper.JsonOptions);
        Assert.Equal(member.AssignmentId, Assert.Single((await repeated.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!.CareTeam!).AssignmentId);

        // The booking, its history and the offline bookings feed show the care team
        var detail = await tenant.Reception.Client.GetFromJsonAsync<BookingDetailResponse>($"/api/v1/hospital-bookings/bookings/{booking.Id}", TestAuthHelper.JsonOptions);
        Assert.Single(detail!.Booking.CareTeam!);
        Assert.Contains(detail.History, h => h.ActionType == "CareTeamAssigned");
        var feed = await DrainBookingsAsync(tenant.Reception.Client);
        Assert.Single(feed.Last(c => c.Id == booking.Id).Data!.CareTeam!);

        // Removal: unknown ids and other tenants get 404; the history keeps the change
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.DeleteAsync($"{path}/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "CARE_ASSIGNMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.DeleteAsync($"{path}/{member.AssignmentId}"), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        var removed = await tenant.TenantAdmin.Client.DeleteAsync($"{path}/{member.AssignmentId}");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Empty((await removed.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!.CareTeam!);
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.DeleteAsync($"{path}/{member.AssignmentId}"), HttpStatusCode.NotFound, "CARE_ASSIGNMENT_NOT_FOUND");
        Assert.Empty((await DrainBookingsAsync(tenant.Reception.Client)).Last(c => c.Id == booking.Id).Data!.CareTeam!);

        // An unpaid hold has no care team
        // Another patient: one patient has at most one slot per doctor per day (task 26).
        var holder = await s.RegisterPatientAsync();
        Assert.Equal(HttpStatusCode.OK, (await holder.Client.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{slots[1].Id}/hold", null)).StatusCode);
        var list = await holder.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<BookingResponse>>("/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        var hold = Assert.Single(list!.Items, b => b.ScheduleSlotId == slots[1].Id);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{hold.Id}/care-team", request with { Id = null }, TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audits = await coreDb.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == member.AssignmentId.ToString())
            .Select(a => new { a.ActionType, a.TenantId })
            .ToListAsync();
        Assert.Contains(audits, a => a.ActionType == AuditActionType.AssignCareTeamNurse && a.TenantId == tenant.TenantId);
        Assert.Contains(audits, a => a.ActionType == AuditActionType.UnassignCareTeamNurse && a.TenantId == tenant.TenantId);
    }

    private static async Task<List<SyncChange<BookingSyncDto>>> DrainBookingsAsync(HttpClient client)
    {
        var changes = new List<SyncChange<BookingSyncDto>>();
        string? cursor = null;
        for (var i = 0; i < 50; i++)
        {
            var url = "/api/v1/hospital-bookings/sync/bookings?limit=500" + (cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}");
            var page = await client.GetFromJsonAsync<SyncFeedResponse<BookingSyncDto>>(url, TestAuthHelper.JsonOptions);
            changes.AddRange(page!.Changes);
            cursor = page.NextCursor;
            if (!page.HasMore)
                break;
        }

        return changes;
    }
}
