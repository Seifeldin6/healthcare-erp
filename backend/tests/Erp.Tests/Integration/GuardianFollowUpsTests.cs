using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Handlers;
using Erp.Modules.Core.Services;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Events;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Erp.Modules.Core.Endpoints.PatientRegistryEndpoints;

namespace Erp.Tests.Integration;

// Task 16b: every guardian with an open link receives a dependent's booking notifications, and a guardian adds a new
// child from the app and books for the child at once.
[Collection("IntegrationTests")]
public class GuardianFollowUpsTests : IClassFixture<LegalTestWebApplicationFactory>
{
    private const string MyDependents = "/api/v1/core/patients/me/dependents";
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly LegalTestWebApplicationFactory _factory;

    public GuardianFollowUpsTests(LegalTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Guardian_AddsANewChildInTheApp_AndBooksAtOnce_WithTheDeskDuplicateChecks()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var guardian = await RegisterAppPatientAsync(s, new DateOnly(1984, 2, 20));
        var otherGuardian = await RegisterAppPatientAsync(s, new DateOnly(1979, 7, 1));

        var request = new AddMyDependentRequest("Laila Kid " + Guid.NewGuid().ToString("N")[..6], new DateOnly(2020, 6, 6), Gender.Female,
            GuardianRelationship.Parent, consent.DocumentVersionId, Id: Guid.NewGuid(), LinkId: Guid.NewGuid());

        // Staff and the platform owner have no such route
        foreach (var client in new[] { tenant.Reception.Client, tenant.TenantAdmin.Client, tenant.Doctor.Client, sa })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(MyDependents, request, Json)).StatusCode);

        // Only a child under 18; a national id must match the date of birth
        var adultDob = new DateOnly(2004, 1, 1);
        await ScenarioHelper.AssertErrorAsync(await guardian.Client.PostAsJsonAsync(MyDependents, request with { DateOfBirth = adultDob }, Json),
            HttpStatusCode.Conflict, "GUARDIANSHIP_NOT_ELIGIBLE");
        await ScenarioHelper.AssertErrorAsync(await guardian.Client.PostAsJsonAsync(MyDependents,
            request with { NationalId = IdentityProtectionAndQueueDisplayTests.ValidNationalId(new DateOnly(2019, 1, 1)) }, Json), HttpStatusCode.BadRequest, "NATIONAL_ID_INVALID");

        var created = await guardian.Client.PostAsJsonAsync(MyDependents, request, Json);
        var raw = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.Created, raw);
        var child = JsonSerializer.Deserialize<MyDependentResponse>(raw, Json)!;
        Assert.Equal(request.Id, child.PatientId);
        Assert.False(child.VerifiedByDesk);
        Assert.True(child.CreatedByGuardian);
        await ScenarioHelper.AssertErrorAsync(await guardian.Client.PostAsJsonAsync(MyDependents, request, Json), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");

        // The same name and birth date (this family or any record without an app account) goes to the desk, unnamed
        foreach (var client in new[] { guardian.Client, otherGuardian.Client })
        {
            var twin = await client.PostAsJsonAsync(MyDependents, request with { FullName = request.FullName.ToUpperInvariant(), Id = null, LinkId = null }, Json);
            var twinRaw = await twin.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.Conflict, twin.StatusCode);
            Assert.Contains("DEPENDENT_REQUIRES_DESK_VISIT", twinRaw);
            Assert.DoesNotContain(child.PatientId.ToString(), twinRaw);
        }

        // A child with its own national id; the same id from another guardian goes to the desk as well
        var olderDob = new DateOnly(2014, 3, 9);
        var olderId = IdentityProtectionAndQueueDisplayTests.ValidNationalId(olderDob);
        var older = await guardian.Client.PostAsJsonAsync(MyDependents,
            new AddMyDependentRequest("Omar Kid " + Guid.NewGuid().ToString("N")[..6], olderDob, Gender.Male, GuardianRelationship.LegalGuardian, consent.DocumentVersionId, NationalId: olderId), Json);
        Assert.Equal(HttpStatusCode.Created, older.StatusCode);
        var stolen = await otherGuardian.Client.PostAsJsonAsync(MyDependents,
            new AddMyDependentRequest("Another Name", olderDob, Gender.Male, GuardianRelationship.Parent, consent.DocumentVersionId, NationalId: olderId), Json);
        await ScenarioHelper.AssertErrorAsync(stolen, HttpStatusCode.Conflict, "DEPENDENT_REQUIRES_DESK_VISIT");

        // The guardian lists and books for the child at once; another guardian cannot
        var mine = (await guardian.Client.GetFromJsonAsync<List<MyDependentResponse>>(MyDependents, Json))!;
        Assert.Equal(2, mine.Count);
        Assert.Empty((await otherGuardian.Client.GetFromJsonAsync<List<MyDependentResponse>>(MyDependents, Json))!);

        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        await ScenarioHelper.AssertErrorAsync(await otherGuardian.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slots[1].Id, DependentPatientId: child.PatientId), Json), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        var booked = await guardian.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slots[0].Id, DependentPatientId: child.PatientId), Json);
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        Assert.Equal(child.PatientId, (await booked.Content.ReadFromJsonAsync<BookingResponse>(Json))!.PatientId);

        // No history, no account of its own, the guardian's consent recorded as given by the guardian, and audited
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var record = await (from p in db.Patients.AsNoTracking()
                            join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                            where p.Id == child.PatientId
                            select new { p.RegisteredByTenantId, u.IsDeskRegistered }).SingleAsync();
        Assert.Null(record.RegisteredByTenantId);
        Assert.True(record.IsDeskRegistered);
        var link = await db.PatientGuardianships.AsNoTracking().SingleAsync(g => g.DependentPatientId == child.PatientId);
        Assert.Equal(request.LinkId, link.Id);
        Assert.False(link.VerifiedByDesk);
        Assert.True(link.CreatedByGuardian);
        Assert.Null(link.VerifiedAtTenantId);
        var healthConsent = await db.PatientConsents.AsNoTracking().SingleAsync(c => c.PatientId == child.PatientId && c.WithdrawnAtUtc == null);
        Assert.Equal(ConsentMethod.GuardianApp, healthConsent.Method);
        Assert.Equal(guardian.UserId, healthConsent.RecordedByUserId);
        Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.AddDependentByGuardian && a.EntityId == link.Id.ToString() && a.UserId == guardian.UserId));
        Assert.Equal(2, await db.AuditLogs.CountAsync(a => a.ActionType == AuditActionType.AddDependentByGuardian && a.UserId == guardian.UserId));
    }

    [Fact]
    public async Task DependentBookingNotifications_ReachEveryOpenGuardianOnce_AndStopWhenTheDeskEndsTheLink()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var mother = await RegisterAppPatientAsync(s, new DateOnly(1988, 5, 5));
        var father = await RegisterAppPatientAsync(s, new DateOnly(1986, 8, 8));
        var stranger = await RegisterAppPatientAsync(s, new DateOnly(1990, 9, 9));
        foreach (var parent in new[] { mother, father })
            Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
                PatientRegistryTests.NewPatient(consent, parent.DateOfBirth) with { NationalId = parent.NationalId }, Json)).StatusCode);

        var firstName = "Salma" + Guid.NewGuid().ToString("N")[..4];
        var linked = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{mother.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, NewDependent: new NewDependentInput($"{firstName} Child", new DateOnly(2021, 1, 1), Gender.Female, consent)), Json);
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        var childId = (await linked.Content.ReadFromJsonAsync<DependentLinkResponse>(Json))!.DependentPatientId;
        Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{father.PatientId}/dependents",
            new LinkDependentRequest(GuardianRelationship.Parent, DependentPatientId: childId), Json)).StatusCode);

        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        var booked = await mother.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slots[0].Id, DependentPatientId: childId), Json);
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var booking = (await booked.Content.ReadFromJsonAsync<BookingResponse>(Json))!;

        // Both guardians get the confirmation in their own inbox, naming the child by first name in the text only
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            foreach (var parent in new[] { mother, father })
            {
                var note = Assert.Single(await NotificationsAsync(db, parent.UserId, "BOOKING_CONFIRMED", booking.Id));
                Assert.Contains(firstName, note.Message);
                Assert.DoesNotContain(firstName, note.Title);
                Assert.Contains(childId.ToString(), note.MetadataJson!);
                Assert.False(await db.NotificationDeliveries.AnyAsync(d => d.NotificationId == note.Id &&
                    (d.Channel == NotificationChannel.Sms || d.Channel == NotificationChannel.WhatsApp)));
            }

            Assert.Empty(await NotificationsAsync(db, stranger.UserId, "BOOKING_CONFIRMED", booking.Id));
        }

        // A redelivered event notifies each guardian once
        var redelivered = new HospitalBookingCancelledIntegrationEvent(Guid.NewGuid(), childId, null, false, false, "System", Guid.Empty, "Hold expired", DateTimeOffset.UtcNow);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var handler = new NotificationEventHandlers(
                scope.ServiceProvider.GetRequiredService<CoreDbContext>(),
                scope.ServiceProvider.GetRequiredService<NotificationDispatcher>(),
                scope.ServiceProvider.GetRequiredService<PatientNotificationFanOut>());
            await handler.Handle(redelivered, CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            foreach (var parent in new[] { mother, father })
                Assert.Single(await NotificationsAsync(db, parent.UserId, "BOOKING_CANCELLED", redelivered.BookingId));
        }

        // The desk ends the father's link: the next cancellation reaches the mother only
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{father.PatientId}/dependents/{childId}/end",
            new EndDependentLinkRequest("Custody order"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mother.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/cancel",
            new CancelBookingRequest("Feeling better"), Json)).StatusCode);

        // An adult without a guardian link is notified as before
        var own = await ScenarioHelper.BookOnlineAsync(stranger.Client, slots[1].Id);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Single(await NotificationsAsync(db, mother.UserId, "BOOKING_CANCELLED", booking.Id));
            Assert.Empty(await NotificationsAsync(db, father.UserId, "BOOKING_CANCELLED", booking.Id));
            var ownNote = Assert.Single(await NotificationsAsync(db, stranger.UserId, "BOOKING_CONFIRMED", own.Id));
            Assert.DoesNotContain(PatientNotificationFanOut.DependentMetadataKey, ownNote.MetadataJson!);
            Assert.Empty(await NotificationsAsync(db, mother.UserId, "BOOKING_CONFIRMED", own.Id));
        }
    }

    private static async Task<List<Erp.Modules.Core.Entities.Notification>> NotificationsAsync(CoreDbContext db, Guid userId, string type, Guid bookingId)
        => (await db.Notifications.AsNoTracking().Where(n => n.RecipientUserId == userId && n.Type == type).ToListAsync())
            .Where(n => n.MetadataJson is not null && n.MetadataJson.Contains(bookingId.ToString()))
            .ToList();

    private sealed record AppPatient(Guid PatientId, Guid UserId, HttpClient Client, DateOnly DateOfBirth, string NationalId);

    private async Task<AppPatient> RegisterAppPatientAsync(ScenarioHelper s, DateOnly dob)
    {
        var nationalId = IdentityProtectionAndQueueDisplayTests.ValidNationalId(dob);
        var response = await s.Root.PostAsync("/api/v1/core/auth/register-patient", IdentityProtectionAndQueueDisplayTests.RegistrationPayload(nationalId, null, null, dob));
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, raw);
        var registration = JsonSerializer.Deserialize<AuthEndpoints.RegisterPatientResponse>(raw, Json)!;
        var client = TestAuthHelper.CreateAuthenticatedClient(_factory, registration.Token);
        await ScenarioHelper.AcceptAllPendingAsync(client);
        return new AppPatient(registration.PatientId, registration.UserId, client, dob, nationalId);
    }
}
