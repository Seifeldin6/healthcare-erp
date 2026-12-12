using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Erp.Modules.Core.Endpoints.PatientRegistryEndpoints;

namespace Erp.Tests.Integration;

// Task 15b: children registered as dependents of a guardian (booked and followed from the guardian's account) and
// foreign patients registered with a passport. Desk registration needs a published consent text, so these tests run on
// the database where the legal placeholders are published.
[Collection("IntegrationTests")]
public class FamilyAndForeignPatientTests : IClassFixture<LegalTestWebApplicationFactory>
{
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly LegalTestWebApplicationFactory _factory;

    public FamilyAndForeignPatientTests(LegalTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ForeignPatients_RegisterAtTheDeskWithAPassport_UniquePerNationality_WithTheSameDuplicateChecks()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var consent = await PatientRegistryTests.HealthConsentAsync(s);
        var passport = $"N{Random.Shared.Next(10000000, 99999999)}";
        var dob = new DateOnly(1982, 9, 14);
        var request = PatientRegistryTests.NewPatient(consent, dob) with { NationalId = null, PassportNumber = passport, Nationality = "sy" };

        var created = await PatientRegistryTests.RegisterAsync(tenant.Reception.Client, request);
        Assert.Null(created.MaskedNationalId);
        Assert.Equal("SY", created.Nationality);
        Assert.Equal("****" + passport[^4..], created.MaskedPassportNumber);

        // The same passport, nationality and date of birth at another tenant is the same patient; another date of birth is refused
        var linked = await other.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients", request with { Id = null, PhoneNumber = ScenarioHelper.RandomPhone(), HealthDataConsent = consent with { Id = null } }, Json);
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        Assert.Equal(created.PatientId, (await linked.Content.ReadFromJsonAsync<RegisteredPatientResponse>(Json))!.Patient.PatientId);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent, dob.AddDays(3)) with { NationalId = null, PassportNumber = passport, Nationality = "SY" }, Json), HttpStatusCode.Conflict, "PASSPORT_ALREADY_EXISTS");

        // Unique per nationality: the same number of another country is another passport
        var jordanian = await PatientRegistryTests.RegisterAsync(tenant.Reception.Client,
            PatientRegistryTests.NewPatient(consent, dob) with { NationalId = null, PassportNumber = passport, Nationality = "JO", ConfirmNotDuplicate = true });
        Assert.NotEqual(created.PatientId, jordanian.PatientId);

        // The same name and birth date at the tenant still needs confirmation
        var twin = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent, dob) with { FullName = request.FullName, NationalId = null, PassportNumber = passport + "7", Nationality = "SY" }, Json);
        await ScenarioHelper.AssertErrorAsync(twin, HttpStatusCode.Conflict, "POSSIBLE_DUPLICATE_PATIENT");

        // An adult needs a document; Egyptians use the national id; one document only
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent) with { NationalId = null }, Json), HttpStatusCode.BadRequest, "IDENTITY_DOCUMENT_REQUIRED");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent) with { NationalId = null, PassportNumber = "A7654321", Nationality = "EG" }, Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent) with { PassportNumber = "A7654321", Nationality = "SY" }, Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        // Exact passport search needs the nationality, finds the patient masked, and is audited without the number
        var found = await Search(tenant.Reception.Client, $"q={passport.ToLowerInvariant()}&nationality=SY");
        Assert.Equal(created.PatientId, Assert.Single(found.Items).PatientId);
        var stranger = await s.ProvisionTenantAsync();
        var masked = Assert.Single((await Search(stranger.Reception.Client, $"q={passport}&nationality=SY")).Items);
        Assert.False(masked.KnownToTenant);
        Assert.Null(masked.FileNumber);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.GetAsync($"/api/v1/tenant/patients/search?q={passport}&nationality=EG"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var row = await db.Patients.AsNoTracking().SingleAsync(p => p.Id == created.PatientId);
        Assert.DoesNotContain(passport, Encoding.UTF8.GetString(row.PassportNumberCiphertext!));
        var audits = await db.AuditLogs.AsNoTracking()
            .Where(a => (a.ActionType == AuditActionType.RegisterPatientAtDesk && a.EntityId == created.PatientId.ToString()) ||
                        (a.ActionType == AuditActionType.SearchPatients && a.UserId == tenant.Reception.UserId))
            .ToListAsync();
        Assert.Contains(audits, a => a.NewValuesJson!.Contains("Passport"));
        Assert.All(audits, a => Assert.DoesNotContain(passport, a.NewValuesJson!));
    }

    [Fact]
    public async Task Children_AreDependentsOfAGuardian_WhoBooksAndReadsForThem_AndNobodyElseCan()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        var consent = await PatientRegistryTests.HealthConsentAsync(s);

        // The guardian has an app account and a file at the tenant (the desk links the national id card)
        var guardianDob = new DateOnly(1985, 4, 10);
        var guardianNationalId = IdentityProtectionAndQueueDisplayTests.ValidNationalId(guardianDob);
        var guardian = await RegisterAppPatientAsync(s, guardianNationalId, guardianDob);
        var link = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/patients",
            PatientRegistryTests.NewPatient(consent, guardianDob) with { NationalId = guardianNationalId }, Json);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        var stranger = await RegisterAppPatientAsync(s, IdentityProtectionAndQueueDisplayTests.ValidNationalId(guardianDob), guardianDob);
        var dependentsPath = $"/api/v1/tenant/patients/{guardian.PatientId}/dependents";

        // A child without a national id is registered as the guardian's dependent
        var child = new NewDependentInput("Youssef Child " + Guid.NewGuid().ToString("N")[..6], new DateOnly(2019, 5, 5), Gender.Male, consent);
        var linkRequest = new LinkDependentRequest(GuardianRelationship.Parent, NewDependent: child);
        foreach (var client in new[] { tenant.Doctor.Client, tenant.Nurse.Client, sa, guardian.Client })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(dependentsPath, linkRequest, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync(dependentsPath, linkRequest, Json), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{stranger.PatientId}/dependents", linkRequest, Json), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");

        var created = await tenant.Reception.Client.PostAsJsonAsync(dependentsPath, linkRequest, Json);
        var createdRaw = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.Created, createdRaw);
        var childLink = JsonSerializer.Deserialize<DependentLinkResponse>(createdRaw, Json)!;
        var childId = childLink.DependentPatientId;
        Assert.True(childLink.VerifiedByDesk);
        Assert.Equal("Parent", childLink.Relationship);
        Assert.Null(childLink.Dependent!.Phone);
        Assert.Null(childLink.Dependent.MaskedNationalId);
        Assert.True(childLink.Dependent.KnownToTenant);
        Assert.Contains(guardian.PatientId, childLink.Dependent.GuardianPatientIds!);

        // Eligibility and duplicate rules
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(dependentsPath,
            linkRequest with { NewDependent = child with { DateOfBirth = new DateOnly(1999, 1, 1) } }, Json), HttpStatusCode.BadRequest, "IDENTITY_DOCUMENT_REQUIRED");
        var adultDob = new DateOnly(2000, 3, 3);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(dependentsPath,
            linkRequest with { NewDependent = child with { DateOfBirth = adultDob, NationalId = IdentityProtectionAndQueueDisplayTests.ValidNationalId(adultDob) } }, Json),
            HttpStatusCode.Conflict, "GUARDIANSHIP_NOT_ELIGIBLE");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(dependentsPath,
            linkRequest with { NewDependent = child with { NationalId = IdentityProtectionAndQueueDisplayTests.ValidNationalId(new DateOnly(2018, 1, 1)) } }, Json),
            HttpStatusCode.BadRequest, "NATIONAL_ID_INVALID");
        var duplicate = await tenant.Reception.Client.PostAsJsonAsync(dependentsPath, linkRequest with { NewDependent = child with { FullName = child.FullName.ToUpperInvariant() } }, Json);
        await ScenarioHelper.AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "POSSIBLE_DUPLICATE_PATIENT");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(dependentsPath,
            new LinkDependentRequest(GuardianRelationship.Parent, DependentPatientId: childId), Json), HttpStatusCode.Conflict, "DEPENDENT_ALREADY_LINKED");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(dependentsPath,
            new LinkDependentRequest(GuardianRelationship.LegalGuardian, DependentPatientId: guardian.PatientId), Json), HttpStatusCode.Conflict, "GUARDIANSHIP_NOT_ELIGIBLE");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/tenant/patients/{childId}/dependents",
            new LinkDependentRequest(GuardianRelationship.LegalGuardian, DependentPatientId: guardian.PatientId), Json), HttpStatusCode.Conflict, "GUARDIANSHIP_NOT_ELIGIBLE");

        // A child with an own national id gets it validated and stored like anyone's
        var olderDob = new DateOnly(2012, 8, 8);
        var older = await tenant.TenantAdmin.Client.PostAsJsonAsync(dependentsPath, linkRequest with
        {
            NewDependent = new NewDependentInput("Mariam Child " + Guid.NewGuid().ToString("N")[..6], olderDob, Gender.Female, consent,
                NationalId: IdentityProtectionAndQueueDisplayTests.ValidNationalId(olderDob))
        }, Json);
        Assert.Equal(HttpStatusCode.Created, older.StatusCode);
        var olderLink = (await older.Content.ReadFromJsonAsync<DependentLinkResponse>(Json))!;
        Assert.NotNull(olderLink.Dependent!.MaskedNationalId);

        // The guardian's national id identifies the family at the desk; the lists are tenant-scoped
        var family = await Search(tenant.Reception.Client, $"q={guardianNationalId}");
        Assert.Equal(new[] { guardian.PatientId, childId, olderLink.DependentPatientId }.Order(), family.Items.Select(c => c.PatientId).Order());
        var listed = await tenant.Doctor.Client.GetFromJsonAsync<List<DependentLinkResponse>>(dependentsPath, Json);
        Assert.Equal(2, listed!.Count);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.GetAsync(dependentsPath), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await sa.GetAsync(dependentsPath)).StatusCode);

        // The guardian's app lists the dependents; nobody else's account does
        var mine = await guardian.Client.GetFromJsonAsync<List<MyDependentResponse>>("/api/v1/core/patients/me/dependents", Json);
        Assert.Equal(new[] { childId, olderLink.DependentPatientId }.Order(), mine!.Select(d => d.PatientId).Order());
        Assert.Empty((await stranger.Client.GetFromJsonAsync<List<MyDependentResponse>>("/api/v1/core/patients/me/dependents", Json))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync("/api/v1/core/patients/me/dependents")).StatusCode);

        // Booking for the child happens from the guardian's account; a stranger can neither book, hold, list, read nor cancel
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 3);
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slots[0].Id, DependentPatientId: childId), Json), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{slots[1].Id}/hold?dependentPatientId={childId}", null),
            HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");

        var booked = await guardian.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slots[0].Id, DependentPatientId: childId), Json);
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var booking = (await booked.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
        Assert.Equal(childId, booking.PatientId);

        // Confirming attendance again changes nothing but still returns the child's booking, so both calls are audited
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var attendance = await guardian.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/confirm-attendance", null);
            Assert.Equal(HttpStatusCode.OK, attendance.StatusCode);
            Assert.NotNull((await attendance.Content.ReadFromJsonAsync<BookingResponse>(Json))!.AttendanceConfirmedAtUtc);
        }

        // Another doctor: the child already has this doctor's slot today (one per doctor per day, task 26).
        var secondDoctorSlot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1, slots[1].StartAtUtc))[0];
        Assert.Equal(HttpStatusCode.OK, (await guardian.Client.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{secondDoctorSlot.Id}/hold?dependentPatientId={childId}", null)).StatusCode);

        Assert.DoesNotContain((await BookingsAsync(guardian.Client, null)).Items, b => b.Id == booking.Id);
        Assert.Contains((await BookingsAsync(guardian.Client, childId)).Items, b => b.Id == booking.Id);
        Assert.Equal(HttpStatusCode.OK, (await guardian.Client.GetAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.GetAsync($"/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=20&dependentPatientId={childId}"),
            HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.Client.GetAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/cancel", new CancelBookingRequest("Not mine"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guardian.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/cancel", new CancelBookingRequest("Child is better"), Json)).StatusCode);

        // The child's visit history is read through the guardian's account only
        var walkIn = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(childId, BookingPaymentMethod.Cash, slots[2].Id), Json);
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        var visitBooking = (await walkIn.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{visitBooking.Id}/visit",
            new CompleteVisitRequest("Seasonal cold"), Json)).StatusCode);
        var visits = await guardian.Client.GetFromJsonAsync<PagedResult<HospitalVisitSummaryResponse>>(
            $"/api/v1/hospital-bookings/patients/me/visits?pageNumber=1&pageSize=10&dependentPatientId={childId}", Json);
        Assert.Single(visits!.Items);
        Assert.Empty((await guardian.Client.GetFromJsonAsync<PagedResult<HospitalVisitSummaryResponse>>("/api/v1/hospital-bookings/patients/me/visits?pageNumber=1&pageSize=10", Json))!.Items);
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.GetAsync($"/api/v1/hospital-bookings/patients/me/visits?pageNumber=1&pageSize=10&dependentPatientId={childId}"),
            HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");

        // Ending the link removes the guardian's access at once
        var endPath = $"{dependentsPath}/{childId}/end";
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.PostAsJsonAsync(endPath, new EndDependentLinkRequest("Order ended"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync(endPath, new EndDependentLinkRequest("Order ended"), Json), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        var ended = await tenant.Reception.Client.PostAsJsonAsync(endPath, new EndDependentLinkRequest("Guardianship moved to the other parent"), Json);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        Assert.NotNull((await ended.Content.ReadFromJsonAsync<DependentLinkResponse>(Json))!.EndedAtUtc);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(endPath, new EndDependentLinkRequest("Again"), Json), HttpStatusCode.NotFound, "DEPENDENT_LINK_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await guardian.Client.GetAsync($"/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=20&dependentPatientId={childId}"),
            HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        Assert.Equal(HttpStatusCode.Forbidden, (await guardian.Client.GetAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}")).StatusCode);
        Assert.Single((await guardian.Client.GetFromJsonAsync<List<MyDependentResponse>>("/api/v1/core/patients/me/dependents", Json))!);

        // Every link change and every guardian action or read for the child is audited
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == childLink.Id.ToString() && a.ActionType == AuditActionType.LinkDependent));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == childLink.Id.ToString() && a.ActionType == AuditActionType.EndDependentLink));
        var guardianAudits = await db.AuditLogs.AsNoTracking().Where(a => a.UserId == guardian.UserId).ToListAsync();
        Assert.Contains(guardianAudits, a => a.ActionType == AuditActionType.ActForDependent && a.EntityId == booking.Id.ToString());
        Assert.Equal(2, guardianAudits.Count(a => a.ActionType == AuditActionType.ActForDependent && a.EntityId == booking.Id.ToString() &&
                                                  a.NewValuesJson!.Contains("ConfirmAttendance")));
        Assert.Contains(guardianAudits, a => a.ActionType == AuditActionType.ReadDependentRecord && a.NewValuesJson!.Contains("Visits"));
        Assert.All(guardianAudits.Where(a => a.ActionType is AuditActionType.ActForDependent or AuditActionType.ReadDependentRecord),
            a => Assert.Contains(childId.ToString(), a.NewValuesJson!));
    }

    private async Task<PatientScenario> RegisterAppPatientAsync(ScenarioHelper s, string nationalId, DateOnly dob)
    {
        var response = await s.Root.PostAsync("/api/v1/core/auth/register-patient", IdentityProtectionAndQueueDisplayTests.RegistrationPayload(nationalId, null, null, dob));
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, raw);
        var registration = JsonSerializer.Deserialize<AuthEndpoints.RegisterPatientResponse>(raw, Json)!;
        var client = TestAuthHelper.CreateAuthenticatedClient(_factory, registration.Token);
        await ScenarioHelper.AcceptAllPendingAsync(client);
        return new PatientScenario(registration.PatientId, registration.UserId, client);
    }

    private static async Task<PagedResult<PatientRegistryCard>> Search(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/v1/tenant/patients/search?{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PagedResult<PatientRegistryCard>>(Json))!;
    }

    private static async Task<PagedResult<BookingResponse>> BookingsAsync(HttpClient client, Guid? dependentPatientId)
        => (await client.GetFromJsonAsync<PagedResult<BookingResponse>>(
            $"/api/v1/hospital-bookings/bookings?pageNumber=1&pageSize=50{(dependentPatientId is { } id ? $"&dependentPatientId={id}" : string.Empty)}", Json))!;
}
