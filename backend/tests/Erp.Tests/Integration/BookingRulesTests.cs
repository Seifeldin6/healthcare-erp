using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class BookingRulesTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public BookingRulesTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task NoShow_OnlyTenMinutesAfterStart_KeepsPayment_WritesHistory_AndNotifiesPatient()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        // Another patient: one patient has at most one slot per doctor per day (task 26).
        var checkedIn = await ScenarioHelper.BookOnlineAsync((await s.RegisterPatientAsync()).Client, slots[1].Id);

        await ScenarioHelper.AssertErrorAsync(await NoShow(tenant.Reception.Client, booking.Id), HttpStatusCode.Conflict, "NO_SHOW_TOO_EARLY");
        await MoveBookingStartAsync(booking.Id, DateTimeOffset.UtcNow.AddMinutes(-5));
        await ScenarioHelper.AssertErrorAsync(await NoShow(tenant.Reception.Client, booking.Id), HttpStatusCode.Conflict, "NO_SHOW_TOO_EARLY");

        await MoveBookingStartAsync(booking.Id, DateTimeOffset.UtcNow.AddMinutes(-11));
        var res = await NoShow(tenant.Reception.Client, booking.Id);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var marked = (await res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("NoShow", marked.Status);
        Assert.Equal("Paid", marked.PaymentStatus);
        await ScenarioHelper.AssertErrorAsync(await NoShow(tenant.Reception.Client, booking.Id), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        // A checked-in patient is not a no-show
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{checkedIn.Id}/check-in", null)).StatusCode);
        await MoveBookingStartAsync(checkedIn.Id, DateTimeOffset.UtcNow.AddMinutes(-30));
        await ScenarioHelper.AssertErrorAsync(await NoShow(tenant.Reception.Client, checkedIn.Id), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        using var scope = _factory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await hospitalDb.BookingHistories.AsNoTracking().AnyAsync(h =>
            h.BookingId == booking.Id && h.ActionType == BookingHistoryAction.NoShow && h.PerformedByUserId == tenant.Reception.UserId));
        Assert.Equal(HospitalSlotStatus.Booked, (await hospitalDb.ScheduleSlots.AsNoTracking().SingleAsync(x => x.Id == slots[0].Id)).Status);
        Assert.Equal(PaymentStatus.Paid, (await coreDb.Payments.AsNoTracking().SingleAsync(p => p.ReferenceEntityId == booking.Id)).Status);
        Assert.Contains(await NotificationMetadataAsync(coreDb, patient.UserId, "BOOKING_NO_SHOW"), m => m.Contains(booking.Id.ToString()));
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a =>
            a.ActionType == AuditActionType.MarkNoShow && a.EntityId == booking.Id.ToString() && a.TenantId == tenant.TenantId));
    }

    [Fact]
    public async Task HoldExpiry_SystemCancellation_WritesSystemHistoryInSameRun_AndNotifiesPatient()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var otherPatient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var liveSlots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1);

        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsync($"/api/hospital-bookings/schedules/slots/{slots[0].Id}/hold", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await otherPatient.Client.PostAsync($"/api/hospital-bookings/schedules/slots/{liveSlots[0].Id}/hold", null)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        await hospitalDb.ScheduleSlots.Where(x => x.Id == slots[0].Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.HeldUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));

        var cleanup = scope.ServiceProvider.GetServices<IHostedService>().OfType<ExpiredHospitalSlotCleanupService>().Single();
        Assert.True(await cleanup.ReleaseExpiredHoldsAsync(CancellationToken.None) >= 1);

        var expired = await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.ScheduleSlotId == slots[0].Id);
        Assert.Equal(BookingStatus.Cancelled, expired.Status);
        // The hold wrote the Created row; expiry adds the System cancellation
        var historyRows = await hospitalDb.BookingHistories.AsNoTracking().Where(h => h.BookingId == expired.Id).OrderBy(h => h.OccurredAtUtc).ToListAsync();
        Assert.Equal([BookingHistoryAction.Created, BookingHistoryAction.Cancelled], historyRows.Select(h => h.ActionType));
        Assert.Equal(patient.UserId, historyRows[0].PerformedByUserId);
        var history = historyRows[1];
        Assert.Equal(SystemActor.UserId, history.PerformedByUserId);
        Assert.Equal(SystemActor.Role, history.PerformedByRole);
        Assert.Equal(HospitalSlotStatus.Available, (await hospitalDb.ScheduleSlots.AsNoTracking().SingleAsync(x => x.Id == slots[0].Id)).Status);

        // A live hold is untouched
        var live = await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.ScheduleSlotId == liveSlots[0].Id);
        Assert.Equal(BookingStatus.PendingPayment, live.Status);
        Assert.Equal(BookingHistoryAction.Created, (await hospitalDb.BookingHistories.AsNoTracking().SingleAsync(h => h.BookingId == live.Id)).ActionType);

        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Contains(await NotificationMetadataAsync(coreDb, patient.UserId, "BOOKING_CANCELLED"), m => m.Contains(expired.Id.ToString()));
        Assert.False(await coreDb.Notifications.AsNoTracking().AnyAsync(n => n.RecipientUserId == otherPatient.UserId && n.Type == "BOOKING_CANCELLED"));
    }

    [Fact]
    public async Task RescheduleAndSwap_AreSameDoctorOnly_AndNeverReleasePastSlots()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var doctorSlots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 5);
        var secondDoctorSlots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 2);
        var admin = tenant.TenantAdmin.Client;

        var b1 = await ScenarioHelper.BookOnlineAsync(patient.Client, doctorSlots[0].Id);
        // Another patient: one patient has at most one slot per doctor per day (task 26).
        var b2 = await ScenarioHelper.BookOnlineAsync((await s.RegisterPatientAsync()).Client, doctorSlots[1].Id);
        var b3 = await ScenarioHelper.BookOnlineAsync(patient.Client, secondDoctorSlots[0].Id);

        await ScenarioHelper.AssertErrorAsync(await Reschedule(admin, b1.Id, secondDoctorSlots[1].Id), HttpStatusCode.Conflict, "DOCTOR_MISMATCH");
        Assert.Equal(HttpStatusCode.OK, (await Reschedule(admin, b1.Id, doctorSlots[2].Id)).StatusCode);

        await ScenarioHelper.AssertErrorAsync(await Swap(admin, b1.Id, b3.Id), HttpStatusCode.Conflict, "DOCTOR_MISMATCH");
        Assert.Equal(HttpStatusCode.OK, (await Swap(admin, b1.Id, b2.Id)).StatusCode);

        // b2 now sits on slot 2; push that slot into the past and move the booking forward: the past slot stays closed
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            var past = DateTimeOffset.UtcNow.AddHours(-2);
            await hospitalDb.ScheduleSlots.Where(x => x.Id == doctorSlots[2].Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.StartAtUtc, past).SetProperty(x => x.EndAtUtc, past.AddMinutes(30)));
            await hospitalDb.Bookings.Where(b => b.Id == b2.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(b => b.ScheduledStartUtc, past).SetProperty(b => b.ScheduledEndUtc, past.AddMinutes(30)));
        }

        Assert.Equal(HttpStatusCode.OK, (await Reschedule(admin, b2.Id, doctorSlots[3].Id)).StatusCode);
        // A future slot vacated by a reschedule is released
        Assert.Equal(HttpStatusCode.OK, (await Reschedule(admin, b1.Id, doctorSlots[4].Id)).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            Assert.Equal(HospitalSlotStatus.Booked, (await hospitalDb.ScheduleSlots.AsNoTracking().SingleAsync(x => x.Id == doctorSlots[2].Id)).Status);
            Assert.Equal(HospitalSlotStatus.Available, (await hospitalDb.ScheduleSlots.AsNoTracking().SingleAsync(x => x.Id == doctorSlots[1].Id)).Status);
            Assert.Equal(tenant.Doctor.UserId, (await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.Id == b1.Id)).DoctorUserId);
        }
    }

    [Fact]
    public async Task CompleteVisit_RequiresCheckInOrPaidWalkIn_AndCheckInRejectsUnpaidHolds()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 3);
        var visit = new CompleteVisitRequest("Hypertension follow-up");

        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsync($"/api/hospital-bookings/schedules/slots/{slots[0].Id}/hold", null)).StatusCode);
        Guid pendingId;
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            pendingId = (await hospitalDb.Bookings.AsNoTracking().SingleAsync(b => b.ScheduleSlotId == slots[0].Id)).Id;
        }

        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{pendingId}/check-in", null), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        await ScenarioHelper.AssertErrorAsync(await CompleteVisit(tenant.Doctor.Client, pendingId, visit), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        // Another patient: this patient's hold already takes the doctor's day (task 26).
        var online = await ScenarioHelper.BookOnlineAsync((await s.RegisterPatientAsync()).Client, slots[1].Id);
        await ScenarioHelper.AssertErrorAsync(await CompleteVisit(tenant.Doctor.Client, online.Id, visit), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{online.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CompleteVisit(tenant.Doctor.Client, online.Id, visit)).StatusCode);

        var walkInRes = await tenant.Reception.Client.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, slots[2].Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, walkInRes.StatusCode);
        var walkIn = (await walkInRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(HttpStatusCode.OK, (await CompleteVisit(tenant.Doctor.Client, walkIn.Id, visit)).StatusCode);
    }

    [Fact]
    public async Task SlotHolds_AreLimitedPerDoctorPerDay_AndInTotal()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var otherPatient = await s.RegisterPatientAsync();
        var admin = tenant.TenantAdmin.Client;

        var day1 = ScenarioHelper.FutureStart();
        var day1Doctor = await ScenarioHelper.CreateSlotsAsync(admin, tenant, tenant.Doctor.UserId, 2, day1);
        var day1Second = await ScenarioHelper.CreateSlotsAsync(admin, tenant, tenant.SecondDoctor.UserId, 1, day1);
        var day2Doctor = await ScenarioHelper.CreateSlotsAsync(admin, tenant, tenant.Doctor.UserId, 1, day1.AddDays(1));
        var day3Doctor = await ScenarioHelper.CreateSlotsAsync(admin, tenant, tenant.Doctor.UserId, 1, day1.AddDays(2));

        Assert.Equal(HttpStatusCode.OK, (await Hold(patient.Client, day1Doctor[0].Id)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await Hold(patient.Client, day1Doctor[1].Id), HttpStatusCode.Conflict, "HOLD_LIMIT_REACHED");
        Assert.Equal(HttpStatusCode.OK, (await Hold(patient.Client, day1Second[0].Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Hold(patient.Client, day2Doctor[0].Id)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await Hold(patient.Client, day3Doctor[0].Id), HttpStatusCode.Conflict, "HOLD_LIMIT_REACHED");

        // Limits are per patient
        Assert.Equal(HttpStatusCode.OK, (await Hold(otherPatient.Client, day3Doctor[0].Id)).StatusCode);

        // An expired hold no longer counts
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            await hospitalDb.ScheduleSlots.Where(x => x.Id == day1Doctor[0].Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.HeldUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }
        Assert.Equal(HttpStatusCode.OK, (await Hold(patient.Client, day1Doctor[1].Id)).StatusCode);
    }

    [Fact]
    public async Task SuspendedTenant_CannotCreateCentersOrDepartments()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();

        Assert.Equal(HttpStatusCode.Created, (await AddDepartment(tenant, "Cardiology")).StatusCode);

        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        Assert.Equal(HttpStatusCode.OK, (await superAdmin.PostAsJsonAsync(
            $"/api/v1/admin/tenants/{tenant.TenantId}/subscription/suspend",
            new Erp.Modules.Core.Endpoints.BillingEndpoints.SubscriptionReasonRequest("Unpaid invoice"),
            TestAuthHelper.JsonOptions)).StatusCode);

        await ScenarioHelper.AssertErrorAsync(await AddDepartment(tenant, "Neurology"), HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync(
            "/api/hospital-bookings/hospitals", new CreateHospitalCenterRequest("Second Branch", HospitalCenterType.Clinic, null, null), TestAuthHelper.JsonOptions),
            HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
    }

    [Fact]
    public async Task WalkInFeeOverride_IsAudited_AndNegativeFeeRejected()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 3);

        await ScenarioHelper.AssertErrorAsync(await WalkIn(tenant, patient.PatientId, slots[0].Id, -1m), HttpStatusCode.BadRequest, "INVALID_AMOUNT");

        var overridden = await WalkInOkAsync(tenant, patient.PatientId, slots[0].Id, 90m);
        var listed = await WalkInOkAsync(tenant, patient.PatientId, slots[1].Id, null);
        var sameAsListed = await WalkInOkAsync(tenant, patient.PatientId, slots[2].Id, 120m);
        Assert.Equal(90m, overridden.PaidAmount);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audit = await coreDb.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.WalkInFeeOverride && a.EntityId == overridden.Id.ToString());
        Assert.Equal(tenant.Reception.UserId, audit.UserId);
        Assert.Equal(tenant.TenantId, audit.TenantId);
        Assert.Contains("120", audit.OldValuesJson);
        Assert.Contains("90", audit.NewValuesJson);
        Assert.False(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.ActionType == AuditActionType.WalkInFeeOverride && a.EntityId == listed.Id.ToString()));
        Assert.False(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.ActionType == AuditActionType.WalkInFeeOverride && a.EntityId == sameAsListed.Id.ToString()));
    }

    private static Task<HttpResponseMessage> NoShow(HttpClient client, Guid bookingId)
        => client.PostAsync($"/api/hospital-bookings/bookings/{bookingId}/no-show", null);

    private static Task<HttpResponseMessage> Hold(HttpClient client, Guid slotId)
        => client.PostAsync($"/api/hospital-bookings/schedules/slots/{slotId}/hold", null);

    private static Task<HttpResponseMessage> Reschedule(HttpClient client, Guid bookingId, Guid slotId)
        => client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{bookingId}/reschedule", new RescheduleBookingRequest(slotId, "Doctor running late"), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> Swap(HttpClient client, Guid first, Guid second)
        => client.PostAsJsonAsync("/api/hospital-bookings/bookings/swap", new SwapBookingsRequest(first, second, "Patient request"), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> CompleteVisit(HttpClient client, Guid bookingId, CompleteVisitRequest request)
        => client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{bookingId}/visit", request, TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> AddDepartment(TenantScenario tenant, string name)
        => tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/hospitals/{tenant.CenterId}/departments", new CreateDepartmentRequest(name, name, null), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> WalkIn(TenantScenario tenant, Guid patientId, Guid slotId, decimal? fee)
        => tenant.Reception.Client.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, slotId, Fee: fee),
            TestAuthHelper.JsonOptions);

    private static async Task<BookingResponse> WalkInOkAsync(TenantScenario tenant, Guid patientId, Guid slotId, decimal? fee)
    {
        var res = await WalkIn(tenant, patientId, slotId, fee);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static Task<List<string>> NotificationMetadataAsync(CoreDbContext coreDb, Guid userId, string type)
        => coreDb.Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == userId && n.Type == type && n.MetadataJson != null)
            .Select(n => n.MetadataJson!)
            .ToListAsync();

    private async Task MoveBookingStartAsync(Guid bookingId, DateTimeOffset start)
    {
        using var scope = _factory.Services.CreateScope();
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        await hospitalDb.Bookings.Where(b => b.Id == bookingId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(b => b.ScheduledStartUtc, start).SetProperty(b => b.ScheduledEndUtc, start.AddMinutes(30)));
    }
}
