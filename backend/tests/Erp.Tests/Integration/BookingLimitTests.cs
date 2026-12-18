using System.Net;
using System.Net.Http.Json;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Xunit;

namespace Erp.Tests.Integration;

// Task 26 (M-11): one limit for holds, online bookings and waitlist offers: at most one slot per doctor per day and three
// in total at a time, where upcoming PendingPayment, Confirmed and CheckedIn bookings all count.
[Collection("IntegrationTests")]
public class BookingLimitTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public BookingLimitTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task OnlineBooking_WithoutAHold_CountsAgainstTheSameDoctorSameDayLimit_AndParallelRequestsBookOnlyOne()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var sameDay = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 4);

        await ScenarioHelper.BookOnlineAsync(patient.Client, sameDay[0].Id);
        await ScenarioHelper.AssertErrorAsync(await BookAsync(patient.Client, sameDay[1].Id), HttpStatusCode.Conflict, "HOLD_LIMIT_REACHED");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{sameDay[1].Id}/hold", null),
            HttpStatusCode.Conflict, "HOLD_LIMIT_REACHED");

        // Another doctor the same day is fine; the other patient is not affected.
        var otherDoctor = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1, sameDay[0].StartAtUtc);
        await ScenarioHelper.BookOnlineAsync(patient.Client, otherDoctor[0].Id);

        // Two parallel online bookings of one patient for the same doctor and day: exactly one wins.
        var second = await s.RegisterPatientAsync();
        var responses = await Task.WhenAll(BookAsync(second.Client, sameDay[2].Id), BookAsync(second.Client, sameDay[3].Id));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        await ScenarioHelper.AssertErrorAsync(Assert.Single(responses, r => r.StatusCode != HttpStatusCode.Created), HttpStatusCode.Conflict, "HOLD_LIMIT_REACHED");
    }

    [Fact]
    public async Task ThreeUpcomingBookings_BlockAFourthHoldOrBooking_AndPayingTheOwnHoldStillWorks()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();

        var firstDay = ScenarioHelper.FutureStart();

        // A hold on its own slot does not count against paying it.
        var held = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1, firstDay))[0];
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{held.Id}/hold", null)).StatusCode);
        await ScenarioHelper.BookOnlineAsync(patient.Client, held.Id);

        for (var day = 1; day <= 2; day++)
        {
            var slot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1, firstDay.AddDays(day)))[0];
            await ScenarioHelper.BookOnlineAsync(patient.Client, slot.Id);
        }

        var fourth = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1, firstDay.AddDays(3)))[0];
        await ScenarioHelper.AssertErrorAsync(await BookAsync(patient.Client, fourth.Id), HttpStatusCode.Conflict, "HOLD_LIMIT_REACHED");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{fourth.Id}/hold", null),
            HttpStatusCode.Conflict, "HOLD_LIMIT_REACHED");
    }

    private static Task<HttpResponseMessage> BookAsync(HttpClient client, Guid slotId)
        => client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slotId), TestAuthHelper.JsonOptions);
}
