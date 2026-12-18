using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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
public class TenantIsolationAndClinicalAccessTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public TenantIsolationAndClinicalAccessTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private sealed record StaffMember(Guid UserId, HttpClient Client);

    private sealed record TenantFixture(
        Guid TenantId,
        Guid CenterId,
        Guid DepartmentId,
        StaffMember TenantAdmin,
        StaffMember Reception,
        StaffMember Nurse,
        StaffMember Doctor,
        StaffMember SecondDoctor);

    private sealed record TenantAStaff(
        StaffMember TenantAdmin,
        StaffMember Reception,
        StaffMember Doctor,
        StaffMember Nurse,
        HttpClient SuperAdmin);

    [Fact]
    public async Task CrossTenant_BookingReadsAndMutations_AreBlocked_AndSuperAdminIsReadOnly()
    {
        var rootClient = _factory.CreateClient();
        var a = await LoadTenantAStaffAsync(rootClient);
        var b = await ProvisionTenantAsync(rootClient, a.SuperAdmin);
        var (_, patientClient) = await RegisterPatientAsync(rootClient);

        var slots = await CreateSlotsAsync(b.TenantAdmin.Client, b, b.Doctor.UserId, count: 4);
        var bookingB1 = await BookOnlineAsync(patientClient, slots[0].Id);
        // A second patient: one patient holds at most one slot per doctor per day (task 26, M-11).
        var (_, secondPatientClient) = await RegisterPatientAsync(rootClient);
        var bookingB2 = await BookOnlineAsync(secondPatientClient, slots[1].Id);

        // Reads by id: another tenant's booking is not revealed
        foreach (var client in new[] { a.Reception.Client, a.TenantAdmin.Client, a.Doctor.Client, a.Nurse.Client })
            await AssertStatusAsync(await client.GetAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}"), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");

        Assert.Equal(HttpStatusCode.OK, (await b.Reception.Client.GetAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await b.Doctor.Client.GetAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.SuperAdmin.GetAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}")).StatusCode);

        // Lists are tenant-scoped; a doctor cannot widen the filter with another doctorUserId
        var receptionAList = await a.Reception.Client.GetFromJsonAsync<PagedResult<BookingResponse>>(
            $"/api/hospital-bookings/bookings?hospitalCenterId={b.CenterId}&pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        Assert.NotNull(receptionAList);
        Assert.Empty(receptionAList.Items);

        var doctorAList = await a.Doctor.Client.GetFromJsonAsync<PagedResult<BookingResponse>>(
            $"/api/hospital-bookings/bookings?doctorUserId={b.Doctor.UserId}&pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        Assert.NotNull(doctorAList);
        Assert.DoesNotContain(doctorAList.Items, x => x.Id == bookingB1.Id);

        var doctorBSecondList = await b.SecondDoctor.Client.GetFromJsonAsync<PagedResult<BookingResponse>>(
            $"/api/hospital-bookings/bookings?doctorUserId={b.Doctor.UserId}&pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        Assert.NotNull(doctorBSecondList);
        Assert.Empty(doctorBSecondList.Items);

        var receptionBList = await b.Reception.Client.GetFromJsonAsync<PagedResult<BookingResponse>>(
            $"/api/hospital-bookings/bookings?hospitalCenterId={b.CenterId}&pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        Assert.NotNull(receptionBList);
        Assert.Contains(receptionBList.Items, x => x.Id == bookingB1.Id);

        // Roles without hospital access
        var pharmacistClient = await LoginClientAsync(rootClient, "pharmacist@erp.local");
        var consultantClient = await ProvisionConsultantClientAsync(rootClient, a.SuperAdmin);
        foreach (var client in new[] { pharmacistClient, consultantClient })
        {
            await AssertStatusAsync(await client.GetAsync("/api/hospital-bookings/bookings?pageNumber=1&pageSize=10"), HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.GetAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}"), HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}/cancel", new CancelBookingRequest("x"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        // Cross-tenant mutations by tenant A front desk
        foreach (var client in new[] { a.Reception.Client, a.TenantAdmin.Client })
        {
            await AssertStatusAsync(await client.PostAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}/check-in", null), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
            await AssertStatusAsync(await client.PostAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}/no-show", null), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
            await AssertStatusAsync(await client.PostAsJsonAsync(
                $"/api/hospital-bookings/bookings/{bookingB1.Id}/cancel", new CancelBookingRequest("Cross-tenant attempt"), TestAuthHelper.JsonOptions),
                HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
            await AssertStatusAsync(await client.PostAsJsonAsync(
                $"/api/hospital-bookings/bookings/{bookingB1.Id}/reschedule", new RescheduleBookingRequest(slots[2].Id, "Cross-tenant attempt"), TestAuthHelper.JsonOptions),
                HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
            await AssertStatusAsync(await client.PostAsJsonAsync(
                "/api/hospital-bookings/bookings/swap", new SwapBookingsRequest(bookingB1.Id, bookingB2.Id, "Cross-tenant attempt"), TestAuthHelper.JsonOptions),
                HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
            await AssertStatusAsync(await client.PostAsJsonAsync(
                "/api/hospital-bookings/bookings/walk-in", new CreateWalkInBookingRequest(CoreDbSeeder.DefaultPatientId, BookingPaymentMethod.Cash, slots[3].Id), TestAuthHelper.JsonOptions),
                HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.PostAsJsonAsync(
                "/api/hospital-bookings/bookings/walk-in",
                new CreateWalkInBookingRequest(
                    CoreDbSeeder.DefaultPatientId, BookingPaymentMethod.Cash,
                    HospitalCenterId: b.CenterId, DepartmentId: b.DepartmentId, DoctorUserId: b.Doctor.UserId,
                    ScheduledStartUtc: slots[3].EndAtUtc.AddHours(2), ScheduledEndUtc: slots[3].EndAtUtc.AddHours(3)),
                TestAuthHelper.JsonOptions),
                HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.DeleteAsync($"/api/hospital-bookings/schedules/slots/{slots[3].Id}"), HttpStatusCode.NotFound, "SLOT_NOT_FOUND");
        }

        await AssertStatusAsync(await a.TenantAdmin.Client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots", SlotRequest(b, b.Doctor.UserId, FutureStart(), 1), TestAuthHelper.JsonOptions),
            HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await a.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/hospitals/{b.CenterId}/departments", new CreateDepartmentRequest("Intrusion", "Cardiology", null), TestAuthHelper.JsonOptions),
            HttpStatusCode.Forbidden, "FORBIDDEN");

        // Reports and analytics never include another tenant's data
        var reportA = await a.TenantAdmin.Client.GetFromJsonAsync<PagedResult<VisitReportItemResponse>>(
            $"/api/hospital-bookings/reports/visits?hospitalCenterId={b.CenterId}&pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        Assert.NotNull(reportA);
        Assert.Empty(reportA.Items);

        // Research analytics: another tenant's center is refused as a filter and its bookings never count for this tenant;
        // the owner's two bookings of one patient are below the minimum group size and stay suppressed.
        var analyticsRange = ScenarioHelper.ResearchRange(slots[0].StartAtUtc);
        await AssertStatusAsync(await a.Doctor.Client.GetAsync($"/api/hospital-bookings/analytics/research?hospitalCenterId={b.CenterId}&{analyticsRange}"),
            HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var analyticsA = await a.Doctor.Client.GetFromJsonAsync<ResearchAnalyticsResponse>(
            $"/api/hospital-bookings/analytics/research?{analyticsRange}", TestAuthHelper.JsonOptions);
        Assert.NotNull(analyticsA);
        Assert.Null(analyticsA.TotalBookings);
        Assert.Empty(analyticsA.BySpecialty);

        var analyticsB = await b.TenantAdmin.Client.GetFromJsonAsync<ResearchAnalyticsResponse>(
            $"/api/hospital-bookings/analytics/research?{analyticsRange}", TestAuthHelper.JsonOptions);
        Assert.NotNull(analyticsB);
        Assert.Null(analyticsB.TotalBookings);
        Assert.True(analyticsB.SuppressedGroupsCount > 0);

        // SuperAdmin performs no tenant operational mutation
        var sa = a.SuperAdmin;
        await AssertStatusAsync(await sa.PostAsJsonAsync("/api/hospital-bookings/bookings/walk-in", new CreateWalkInBookingRequest(CoreDbSeeder.DefaultPatientId, BookingPaymentMethod.Cash, slots[3].Id), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await sa.PostAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}/check-in", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await sa.PostAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}/no-show", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await sa.PostAsJsonAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}/cancel", new CancelBookingRequest("SuperAdmin attempt"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await sa.PostAsJsonAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}/reschedule", new RescheduleBookingRequest(slots[2].Id, "SuperAdmin attempt"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await sa.PostAsJsonAsync("/api/hospital-bookings/bookings/swap", new SwapBookingsRequest(bookingB1.Id, bookingB2.Id, "SuperAdmin attempt"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await sa.PostAsJsonAsync("/api/hospital-bookings/schedules/slots", SlotRequest(b, b.Doctor.UserId, FutureStart(), 1), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await sa.DeleteAsync($"/api/hospital-bookings/schedules/slots/{slots[3].Id}"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await sa.PostAsJsonAsync($"/api/hospital-bookings/hospitals/{b.CenterId}/departments", new CreateDepartmentRequest("SA Dept", "Cardiology", null), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");

        // Own-tenant positives are unaffected
        Assert.Equal(HttpStatusCode.OK, (await b.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{bookingB1.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await b.Reception.Client.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in", new CreateWalkInBookingRequest(CoreDbSeeder.DefaultPatientId, BookingPaymentMethod.Cash, slots[3].Id), TestAuthHelper.JsonOptions)).StatusCode);
    }

    [Fact]
    public async Task ClinicalWrites_AreTreatingDoctorOnly_AndPrescriptionChangesAreAudited()
    {
        var rootClient = _factory.CreateClient();
        var a = await LoadTenantAStaffAsync(rootClient);
        var b = await ProvisionTenantAsync(rootClient, a.SuperAdmin);
        var (_, patientClient) = await RegisterPatientAsync(rootClient);

        var slots = await CreateSlotsAsync(b.TenantAdmin.Client, b, b.Doctor.UserId, count: 1);
        var booking = await BookOnlineAsync(patientClient, slots[0].Id);
        Assert.Equal(HttpStatusCode.OK, (await b.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);

        var visitRequest = new CompleteVisitRequest(
            "Acute bronchitis",
            PrescriptionItems: [new PrescriptionItemInput("Amoxicillin 500mg", "1 capsule", "Three times daily", "7 days", null)]);

        // Non-doctors and non-treating doctors cannot write clinical records
        foreach (var client in new[] { a.SuperAdmin, a.TenantAdmin.Client, b.TenantAdmin.Client, b.Reception.Client, b.Nurse.Client })
            await AssertStatusAsync(await client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{booking.Id}/visit", visitRequest, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await a.Doctor.Client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{booking.Id}/visit", visitRequest, TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        await AssertStatusAsync(await b.SecondDoctor.Client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{booking.Id}/visit", visitRequest, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");

        var visitRes = await b.Doctor.Client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{booking.Id}/visit", visitRequest, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, visitRes.StatusCode);
        var visit = (await visitRes.Content.ReadFromJsonAsync<ClinicalVisitResponse>(TestAuthHelper.JsonOptions))!;
        var existingItemId = visit.Prescription!.Items.Single().Id;
        var itemInput = new PrescriptionItemInput("Paracetamol 500mg", "1 tablet", "Every 8 hours", "5 days", null);

        foreach (var client in new[] { a.SuperAdmin, b.TenantAdmin.Client, a.TenantAdmin.Client })
        {
            await AssertStatusAsync(await client.PostAsJsonAsync($"/api/hospital-bookings/visits/{visit.Id}/prescription/items", itemInput, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.PutAsJsonAsync($"/api/hospital-bookings/visits/{visit.Id}/prescription/items/{existingItemId}", itemInput, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.DeleteAsync($"/api/hospital-bookings/visits/{visit.Id}/prescription/items/{existingItemId}"), HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        await AssertStatusAsync(await a.Doctor.Client.PostAsJsonAsync($"/api/hospital-bookings/visits/{visit.Id}/prescription/items", itemInput, TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "VISIT_NOT_FOUND");
        await AssertStatusAsync(await b.SecondDoctor.Client.PostAsJsonAsync($"/api/hospital-bookings/visits/{visit.Id}/prescription/items", itemInput, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");

        // Treating doctor edits are audited
        var addRes = await b.Doctor.Client.PostAsJsonAsync($"/api/hospital-bookings/visits/{visit.Id}/prescription/items", itemInput, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, addRes.StatusCode);
        var addedItem = (await addRes.Content.ReadFromJsonAsync<VisitPrescriptionDto>(TestAuthHelper.JsonOptions))!.Items.Single(i => i.MedicationName == "Paracetamol 500mg");
        Assert.Equal(HttpStatusCode.OK, (await b.Doctor.Client.PutAsJsonAsync(
            $"/api/hospital-bookings/visits/{visit.Id}/prescription/items/{addedItem.Id}",
            itemInput with { Duration = "3 days" }, TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await b.Doctor.Client.DeleteAsync($"/api/hospital-bookings/visits/{visit.Id}/prescription/items/{addedItem.Id}")).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var itemAudits = await coreDb.AuditLogs.AsNoTracking()
                .Where(x => x.EntityName == "VisitPrescriptionItem" && x.EntityId == addedItem.Id.ToString())
                .Select(x => new { x.UserId, x.TenantId, x.ActionType })
                .ToListAsync();
            Assert.Equal(3, itemAudits.Count);
            Assert.All(itemAudits, x => Assert.Equal(b.Doctor.UserId, x.UserId));
            Assert.All(itemAudits, x => Assert.Equal(b.TenantId, x.TenantId));
            Assert.Contains(itemAudits, x => x.ActionType == AuditActionType.AddPrescriptionItem);
            Assert.Contains(itemAudits, x => x.ActionType == AuditActionType.UpdatePrescriptionItem);
            Assert.Contains(itemAudits, x => x.ActionType == AuditActionType.RemovePrescriptionItem);
            Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(x =>
                x.EntityName == "ClinicalVisit" && x.EntityId == visit.Id.ToString() && x.ActionType == AuditActionType.CompleteClinicalVisit));
        }
    }

    [Fact]
    public async Task PatientHistory_RequiresActiveCareRelationship_AndAdminRolesNeverSeeClinicalFields()
    {
        var rootClient = _factory.CreateClient();
        var a = await LoadTenantAStaffAsync(rootClient);
        var b = await ProvisionTenantAsync(rootClient, a.SuperAdmin);
        var (patientId, patientClient) = await RegisterPatientAsync(rootClient);

        var slots = await CreateSlotsAsync(b.TenantAdmin.Client, b, b.Doctor.UserId, count: 1);
        var booking = await BookOnlineAsync(patientClient, slots[0].Id);
        var historyPath = $"/api/hospital-bookings/patients/{patientId}/visits?pageNumber=1&pageSize=20";
        var summaryPath = $"/api/core/patients/{patientId}/clinical-summary";

        // A nurse handles a patient only while assigned to the booking's care team; being checked in is not enough
        await AssertStatusAsync(await b.Nurse.Client.GetAsync(historyPath), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await b.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);
        await AssertStatusAsync(await b.Nurse.Client.GetAsync(historyPath), HttpStatusCode.Forbidden, "FORBIDDEN");
        var assigned = await b.Reception.Client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{booking.Id}/care-team", new AssignCareTeamNurseRequest(b.Nurse.UserId), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var assignmentId = Assert.Single((await assigned.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!.CareTeam!).AssignmentId;
        Assert.Equal(HttpStatusCode.OK, (await b.Nurse.Client.GetAsync(historyPath)).StatusCode);
        await AssertAuditAsync(b.Nurse.UserId, b.TenantId, patientId.ToString(), AuditActionType.ReadClinicalHistory, crossTenant: false);
        Assert.Equal(HttpStatusCode.OK, (await b.Nurse.Client.GetAsync(summaryPath)).StatusCode);

        var visitRes = await b.Doctor.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/visit",
            new CompleteVisitRequest("Acute bronchitis", ClinicalNotes: "Rest and fluids"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, visitRes.StatusCode);
        var visit = (await visitRes.Content.ReadFromJsonAsync<ClinicalVisitResponse>(TestAuthHelper.JsonOptions))!;

        // The treating doctor and the assigned nurse keep access after the visit; removing the nurse from the care team ends it
        await AssertHistoryContainsAsync(b.Doctor.Client, historyPath, visit.Id);
        await AssertAuditAsync(b.Doctor.UserId, b.TenantId, patientId.ToString(), AuditActionType.ReadClinicalHistory, crossTenant: false);
        Assert.Equal(HttpStatusCode.OK, (await b.Doctor.Client.GetAsync(summaryPath)).StatusCode);
        await AssertHistoryContainsAsync(b.Nurse.Client, historyPath, visit.Id);
        Assert.Equal(HttpStatusCode.OK, (await b.Reception.Client.DeleteAsync($"/api/hospital-bookings/bookings/{booking.Id}/care-team/{assignmentId}")).StatusCode);
        await AssertStatusAsync(await b.Nurse.Client.GetAsync(historyPath), HttpStatusCode.Forbidden, "FORBIDDEN");

        // Another doctor of the same tenant, and doctor/nurse of another tenant, have no relationship
        foreach (var client in new[] { b.SecondDoctor.Client, a.Doctor.Client, a.Nurse.Client })
        {
            await AssertStatusAsync(await client.GetAsync(historyPath), HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.GetAsync(summaryPath), HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        // Reception, TenantAdmin and SuperAdmin never read clinical history or the summary, even for their own tenant
        foreach (var client in new[] { b.Reception.Client, b.TenantAdmin.Client, a.Reception.Client, a.TenantAdmin.Client, a.SuperAdmin })
        {
            await AssertStatusAsync(await client.GetAsync(historyPath), HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.GetAsync(summaryPath), HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        // Visit print: the patient and the treating doctor only
        var printPath = $"/api/hospital-bookings/visits/{visit.Id}/print";
        Assert.Equal(HttpStatusCode.OK, (await patientClient.GetAsync(printPath)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await b.Doctor.Client.GetAsync(printPath)).StatusCode);
        await AssertAuditAsync(b.Doctor.UserId, b.TenantId, visit.Id.ToString(), AuditActionType.PrintClinicalVisit, crossTenant: false);
        foreach (var client in new[] { b.SecondDoctor.Client, a.Doctor.Client })
            await AssertStatusAsync(await client.GetAsync(printPath), HttpStatusCode.NotFound, "VISIT_NOT_FOUND");
        foreach (var client in new[] { b.Nurse.Client, b.Reception.Client, b.TenantAdmin.Client, a.SuperAdmin })
            await AssertStatusAsync(await client.GetAsync(printPath), HttpStatusCode.Forbidden, "FORBIDDEN");

        // Reports and analytics: diagnoses only for the doctor
        var reportPath = $"/api/hospital-bookings/reports/visits?hospitalCenterId={b.CenterId}&pageNumber=1&pageSize=20";
        var doctorReport = await b.Doctor.Client.GetFromJsonAsync<PagedResult<VisitReportItemResponse>>(reportPath, TestAuthHelper.JsonOptions);
        Assert.Equal("Acute bronchitis", Assert.Single(doctorReport!.Items, i => i.BookingId == booking.Id).Diagnosis);
        foreach (var client in new[] { b.Nurse.Client, b.Reception.Client, b.TenantAdmin.Client, a.SuperAdmin })
        {
            var report = await client.GetFromJsonAsync<PagedResult<VisitReportItemResponse>>(reportPath, TestAuthHelper.JsonOptions);
            var row = Assert.Single(report!.Items, i => i.BookingId == booking.Id);
            Assert.Equal(visit.Id, row.VisitId);
            Assert.Null(row.Diagnosis);
        }

        // Research analytics never carry free-text diagnoses, and one patient is below the minimum group size.
        // The platform view covers every tenant on those days, so only the tenant's own views can assert the suppression.
        var analyticsPath = $"/api/hospital-bookings/analytics/research?{ScenarioHelper.ResearchRange(slots[0].StartAtUtc)}";
        foreach (var client in new[] { b.Doctor.Client, b.TenantAdmin.Client, a.SuperAdmin })
        {
            var raw = await client.GetStringAsync(analyticsPath);
            Assert.DoesNotContain("Acute bronchitis", raw, StringComparison.OrdinalIgnoreCase);
            var analytics = System.Text.Json.JsonSerializer.Deserialize<ResearchAnalyticsResponse>(raw, TestAuthHelper.JsonOptions);
            if (client != a.SuperAdmin)
                Assert.Null(analytics!.TotalBookings);
            Assert.Empty(analytics!.ByDiagnosis);
        }

        // A booking with a tenant A doctor opens only tenant A's own visits: tenant B's visit stays hidden without the
        // patient's history-sharing consent, so creating a booking never reveals another tenant's records.
        var tenantASlot = await CreateDefaultDoctorSlotAsync(a.TenantAdmin.Client);
        await BookOnlineAsync(patientClient, tenantASlot.Id);
        await AssertHistoryExcludesAsync(a.Doctor.Client, historyPath, visit.Id);
        await AssertAuditAsync(a.Doctor.UserId, CoreDbSeeder.DefaultTenantId, patientId.ToString(), AuditActionType.ReadClinicalHistory, crossTenant: false);
        await AssertStatusAsync(await a.Nurse.Client.GetAsync(historyPath), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await a.Doctor.Client.GetAsync(summaryPath)).StatusCode);

        // A held (PendingPayment) booking does not open history to its doctor
        var secondDoctorSlots = await CreateSlotsAsync(b.TenantAdmin.Client, b, b.SecondDoctor.UserId, count: 1);
        Assert.Equal(HttpStatusCode.OK, (await patientClient.PostAsync($"/api/hospital-bookings/schedules/slots/{secondDoctorSlots[0].Id}/hold", null)).StatusCode);
        await AssertStatusAsync(await b.SecondDoctor.Client.GetAsync(historyPath), HttpStatusCode.Forbidden, "FORBIDDEN");

        // 31 days after the visit the tenant B relationship expires; the active tenant A booking still grants access
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            var expired = DateTimeOffset.UtcNow.AddDays(-31);
            await hospitalDb.ClinicalVisits
                .Where(v => v.Id == visit.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(v => v.VisitedAtUtc, expired)
                    .SetProperty(v => v.CompletedAtUtc, (DateTimeOffset?)expired));
        }

        foreach (var client in new[] { b.Doctor.Client, b.Nurse.Client })
        {
            await AssertStatusAsync(await client.GetAsync(historyPath), HttpStatusCode.Forbidden, "FORBIDDEN");
            await AssertStatusAsync(await client.GetAsync(summaryPath), HttpStatusCode.Forbidden, "FORBIDDEN");
        }
        await AssertHistoryExcludesAsync(a.Doctor.Client, historyPath, visit.Id);
    }

    [Fact]
    public async Task HospitalSettings_AndCreation_RequireOwningTenant()
    {
        var rootClient = _factory.CreateClient();
        var a = await LoadTenantAStaffAsync(rootClient);
        var b = await ProvisionTenantAsync(rootClient, a.SuperAdmin);
        var settings = new UpdateHospitalSettingsRequest(AllowReceptionRescheduleOrSwap: true, Reason: "Enable desk swaps");

        await AssertStatusAsync(await a.SuperAdmin.PutAsJsonAsync($"/api/hospital-bookings/hospitals/{b.CenterId}/settings", settings, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await a.TenantAdmin.Client.PutAsJsonAsync($"/api/hospital-bookings/hospitals/{b.CenterId}/settings", settings, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertStatusAsync(await b.Reception.Client.PutAsJsonAsync($"/api/hospital-bookings/hospitals/{b.CenterId}/settings", settings, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await b.TenantAdmin.Client.PutAsJsonAsync($"/api/hospital-bookings/hospitals/{b.CenterId}/settings", settings, TestAuthHelper.JsonOptions)).StatusCode);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var noTenant = new CreateHospitalCenterRequest($"Tenantless {suffix}", HospitalCenterType.Clinic, null, null);
        await AssertStatusAsync(await a.SuperAdmin.PostAsJsonAsync("/api/hospital-bookings/hospitals", noTenant, TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await AssertStatusAsync(await a.SuperAdmin.PostAsJsonAsync("/api/hospital-bookings/hospitals", noTenant with { TenantId = Guid.NewGuid() }, TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "TENANT_NOT_FOUND");
        await AssertStatusAsync(await b.TenantAdmin.Client.PostAsJsonAsync("/api/hospital-bookings/hospitals", noTenant with { TenantId = CoreDbSeeder.DefaultTenantId }, TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");

        var saCreate = await a.SuperAdmin.PostAsJsonAsync("/api/hospital-bookings/hospitals", noTenant with { Name = $"Branch {suffix}", TenantId = b.TenantId }, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, saCreate.StatusCode);
        Assert.Equal(b.TenantId, (await saCreate.Content.ReadFromJsonAsync<HospitalCenterResponse>(TestAuthHelper.JsonOptions))!.TenantId);

        var taCreate = await b.TenantAdmin.Client.PostAsJsonAsync("/api/hospital-bookings/hospitals", noTenant with { Name = $"Own Branch {suffix}" }, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, taCreate.StatusCode);
        Assert.Equal(b.TenantId, (await taCreate.Content.ReadFromJsonAsync<HospitalCenterResponse>(TestAuthHelper.JsonOptions))!.TenantId);
    }

    [Fact]
    public async Task UnscheduledWalkIn_ValidatesDoctorAgainstHospitalTenant()
    {
        var rootClient = _factory.CreateClient();
        var a = await LoadTenantAStaffAsync(rootClient);
        var b = await ProvisionTenantAsync(rootClient, a.SuperAdmin);
        var start = FutureStart();

        CreateWalkInBookingRequest WalkIn(Guid doctorUserId, int offsetHours) => new(
            CoreDbSeeder.DefaultPatientId,
            BookingPaymentMethod.Cash,
            HospitalCenterId: b.CenterId,
            DepartmentId: b.DepartmentId,
            DoctorUserId: doctorUserId,
            ScheduledStartUtc: start.AddHours(offsetHours),
            ScheduledEndUtc: start.AddHours(offsetHours).AddMinutes(20),
            Fee: 100m);

        foreach (var invalidDoctorId in new[] { CoreDbSeeder.DefaultHospitalDoctorUserId, b.Nurse.UserId, Guid.NewGuid() })
        {
            await AssertStatusAsync(await b.Reception.Client.PostAsJsonAsync("/api/hospital-bookings/bookings/walk-in", WalkIn(invalidDoctorId, 0), TestAuthHelper.JsonOptions),
                HttpStatusCode.NotFound, "DOCTOR_NOT_FOUND");
        }

        var created = await b.Reception.Client.PostAsJsonAsync("/api/hospital-bookings/bookings/walk-in", WalkIn(b.Doctor.UserId, 1), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var walkIn = (await created.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(b.Doctor.UserId, walkIn.DoctorUserId);
        Assert.StartsWith("Isolation Doctor", walkIn.DoctorName);
    }

    [Fact]
    public async Task SlotCreation_ValidatesDoctorTenantAndSelf_AndHeldSlotsCannotBeDeleted()
    {
        var rootClient = _factory.CreateClient();
        var a = await LoadTenantAStaffAsync(rootClient);
        var b = await ProvisionTenantAsync(rootClient, a.SuperAdmin);

        Assert.Equal(HttpStatusCode.Created, (await b.Doctor.Client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots", SlotRequest(b, b.Doctor.UserId, FutureStart(), 1), TestAuthHelper.JsonOptions)).StatusCode);
        await AssertStatusAsync(await b.Doctor.Client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots", SlotRequest(b, b.SecondDoctor.UserId, FutureStart(), 1), TestAuthHelper.JsonOptions),
            HttpStatusCode.Forbidden, "FORBIDDEN");

        foreach (var invalidDoctorId in new[] { CoreDbSeeder.DefaultHospitalDoctorUserId, b.Reception.UserId, Guid.NewGuid() })
        {
            await AssertStatusAsync(await b.TenantAdmin.Client.PostAsJsonAsync(
                "/api/hospital-bookings/schedules/slots", SlotRequest(b, invalidDoctorId, FutureStart(), 1), TestAuthHelper.JsonOptions),
                HttpStatusCode.NotFound, "DOCTOR_NOT_FOUND");
        }

        var receptionSlotsRes = await b.Reception.Client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots", SlotRequest(b, b.SecondDoctor.UserId, FutureStart(), 1), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, receptionSlotsRes.StatusCode);
        var slot = (await receptionSlotsRes.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!.Single();

        var (_, patientClient) = await RegisterPatientAsync(rootClient);
        Assert.Equal(HttpStatusCode.OK, (await patientClient.PostAsync($"/api/hospital-bookings/schedules/slots/{slot.Id}/hold", null)).StatusCode);
        await AssertStatusAsync(await b.Reception.Client.DeleteAsync($"/api/hospital-bookings/schedules/slots/{slot.Id}"), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
    }

    private async Task AssertAuditAsync(Guid actorUserId, Guid actorTenantId, string entityId, AuditActionType actionType, bool crossTenant)
    {
        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var entries = await coreDb.AuditLogs.AsNoTracking()
            .Where(x => x.UserId == actorUserId && x.EntityId == entityId && x.ActionType == actionType)
            .Select(x => new { x.TenantId, x.NewValuesJson })
            .ToListAsync();

        Assert.Contains(entries, entry =>
        {
            if (entry.TenantId != actorTenantId || entry.NewValuesJson is null)
                return false;
            using var json = JsonDocument.Parse(entry.NewValuesJson);
            return json.RootElement.GetProperty("Endpoint").GetString()!.StartsWith("GET /api/hospital-bookings/") &&
                   json.RootElement.GetProperty("CrossTenant").GetBoolean() == crossTenant;
        });
    }

    private static async Task AssertHistoryContainsAsync(HttpClient client, string historyPath, Guid visitId)
    {
        var response = await client.GetAsync(historyPath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var history = await response.Content.ReadFromJsonAsync<PagedResult<HospitalVisitSummaryResponse>>(TestAuthHelper.JsonOptions);
        Assert.Contains(history!.Items, v => v.VisitId == visitId);
    }

    private static async Task AssertHistoryExcludesAsync(HttpClient client, string historyPath, Guid visitId)
    {
        var response = await client.GetAsync(historyPath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var history = await response.Content.ReadFromJsonAsync<PagedResult<HospitalVisitSummaryResponse>>(TestAuthHelper.JsonOptions);
        Assert.DoesNotContain(history!.Items, v => v.VisitId == visitId);
    }

    private async Task<ScheduleSlotResponse> CreateDefaultDoctorSlotAsync(HttpClient tenantAdminClient)
    {
        DateTimeOffset start;
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            while (true)
            {
                start = FutureStart();
                var end = start.AddMinutes(30);
                var overlaps = await hospitalDb.ScheduleSlots.AsNoTracking().AnyAsync(s =>
                    s.DoctorUserId == CoreDbSeeder.DefaultHospitalDoctorUserId && !s.IsDeleted && s.StartAtUtc < end && s.EndAtUtc > start);
                if (!overlaps)
                    break;
            }
        }

        var res = await tenantAdminClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                HospitalBookingsDbSeeder.DefaultHospitalCenterId,
                HospitalBookingsDbSeeder.DefaultCardiologyDepartmentId,
                CoreDbSeeder.DefaultHospitalDoctorUserId,
                "Dr. Tarek Mansour, MD",
                "Cardiology",
                start,
                start.AddMinutes(30),
                150m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!.Single();
    }

    private static async Task AssertStatusAsync(HttpResponseMessage response, HttpStatusCode expected, string expectedCode)
    {
        Assert.Equal(expected, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(error);
        Assert.Equal(expectedCode, error.Code);
    }

    private async Task<TenantAStaff> LoadTenantAStaffAsync(HttpClient rootClient)
    {
        var saClient = await LoginClientAsync(rootClient, "superadmin@erp.local");
        var nurseA = await CreateStaffAsync(rootClient, saClient, CoreDbSeeder.DefaultTenantId, UserRole.Nurse, "nursea");

        return new TenantAStaff(
            new StaffMember(CoreDbSeeder.DefaultAdminUserId, await LoginClientAsync(rootClient, "admin@erp.local")),
            new StaffMember(CoreDbSeeder.DefaultReceptionUserId, await LoginClientAsync(rootClient, "reception@erp.local")),
            new StaffMember(CoreDbSeeder.DefaultHospitalDoctorUserId, await LoginClientAsync(rootClient, "doctor@erp.local")),
            nurseA,
            saClient);
    }

    private async Task<TenantFixture> ProvisionTenantAsync(HttpClient rootClient, HttpClient saClient)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var taEmail = $"iso.admin.{suffix}@erp.local";

        var tenantRes = await saClient.PostAsJsonAsync(
            "/api/admin/tenants",
            new AdminEndpoints.CreateTenantRequest(
                Name: $"Isolation Hospital {suffix}",
                TenantType: TenantType.Hospital,
                SubscriptionPlan: SubscriptionPlan.Enterprise,
                AdminEmail: taEmail,
                AdminPhoneNumber: RandomPhone(),
                AdminPassword: "Password123!",
                AdminFullName: $"Isolation Admin {suffix}",
                SubscriptionStatus: SubscriptionStatus.Active,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(30)),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, tenantRes.StatusCode);
        var provisioned = (await tenantRes.Content.ReadFromJsonAsync<AdminEndpoints.TenantProvisionedResponse>(TestAuthHelper.JsonOptions))!;
        var tenantId = provisioned.Tenant.Id;

        var tenantAdmin = new StaffMember(provisioned.AdminUser.Id, await LoginClientAsync(rootClient, taEmail));
        var reception = await CreateStaffAsync(rootClient, saClient, tenantId, UserRole.Reception, "rec");
        var nurse = await CreateStaffAsync(rootClient, saClient, tenantId, UserRole.Nurse, "nurse");
        var doctor = await CreateStaffAsync(rootClient, saClient, tenantId, UserRole.Doctor, "doc");
        var secondDoctor = await CreateStaffAsync(rootClient, saClient, tenantId, UserRole.Doctor, "doc2");

        Guid centerId;
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            centerId = await hospitalDb.HospitalCenters.AsNoTracking()
                .Where(h => h.TenantId == tenantId && !h.IsDeleted)
                .Select(h => h.Id)
                .SingleAsync();
        }

        var deptRes = await tenantAdmin.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/hospitals/{centerId}/departments",
            new CreateDepartmentRequest("Internal Medicine", "InternalMedicine", "Room 3"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, deptRes.StatusCode);
        var department = (await deptRes.Content.ReadFromJsonAsync<DepartmentResponse>(TestAuthHelper.JsonOptions))!;

        return new TenantFixture(tenantId, centerId, department.Id, tenantAdmin, reception, nurse, doctor, secondDoctor);
    }

    private async Task<StaffMember> CreateStaffAsync(HttpClient rootClient, HttpClient saClient, Guid tenantId, UserRole role, string label)
    {
        var email = $"iso.{label}.{Guid.NewGuid().ToString("N")[..10]}@erp.local";
        var res = await saClient.PostAsJsonAsync(
            "/api/admin/users",
            new AdminEndpoints.CreateStaffUserRequest(tenantId, email, RandomPhone(), "Password123!", $"Isolation {role} {label}", role),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var user = (await res.Content.ReadFromJsonAsync<AdminEndpoints.AdminUserResponse>(TestAuthHelper.JsonOptions))!;
        return new StaffMember(user.Id, await LoginClientAsync(rootClient, email));
    }

    private async Task<HttpClient> ProvisionConsultantClientAsync(HttpClient rootClient, HttpClient saClient)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var email = $"iso.consultant.{suffix}@erp.local";
        var res = await saClient.PostAsJsonAsync(
            "/api/admin/consultants",
            new AdminConsultantEndpoints.ProvisionConsultantRequest(
                email,
                RandomPhone(),
                "Password123!",
                $"Isolation Consultant {suffix}",
                $"LIC-ISO-{suffix}",
                ConsultationSpecialization.HerbalAndComplementaryMedicine,
                100m,
                CommissionPercent: 10m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await LoginClientAsync(rootClient, email);
    }

    private async Task<HttpClient> LoginClientAsync(HttpClient rootClient, string email)
    {
        var login = await TestAuthHelper.LoginAsync(rootClient, email, "Password123!");
        return TestAuthHelper.CreateAuthenticatedClient(_factory, login.AccessToken);
    }

    private async Task<(Guid PatientId, HttpClient Client)> RegisterPatientAsync(HttpClient rootClient)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var payload = $$"""
        {
          "email": "iso.patient.{{suffix}}@erp.local",
          "phoneNumber": "{{RandomPhone()}}",
          "password": "Password123!",
          "fullName": "Isolation Patient {{suffix}}",
          "nationalId": "29{{Random.Shared.NextInt64(100000000000, 999999999999)}}",
          "dateOfBirth": "1990-02-15",
          "gender": "Female",
          "bloodType": "APositive",
          "weightKg": 62.0,
          "heightCm": 165.0
        }
        """;

        var res = await rootClient.PostAsync("/api/core/auth/register-patient", new StringContent(payload, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        var reg = (await res.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(TestAuthHelper.JsonOptions))!;
        return (reg.PatientId, TestAuthHelper.CreateAuthenticatedClient(_factory, reg.Token));
    }

    private static async Task<List<ScheduleSlotResponse>> CreateSlotsAsync(HttpClient client, TenantFixture tenant, Guid doctorUserId, int count)
    {
        var res = await client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots", SlotRequest(tenant, doctorUserId, FutureStart(), count), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var slots = (await res.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(count, slots.Count);
        return slots;
    }

    private static async Task<BookingResponse> BookOnlineAsync(HttpClient patientClient, Guid slotId)
    {
        var res = await patientClient.PostAsJsonAsync("/api/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slotId), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static CreateScheduleSlotsRequest SlotRequest(TenantFixture tenant, Guid doctorUserId, DateTimeOffset start, int count)
        => new(
            tenant.CenterId,
            tenant.DepartmentId,
            doctorUserId,
            "Isolation Doctor",
            "InternalMedicine",
            start,
            start.AddMinutes(30 * count),
            120.00m,
            30);

    // Each call lands on a distinct far-future day so slots never overlap across tests or reruns on the same database.
    private static DateTimeOffset FutureStart()
    {
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(2000, 9000));
        return new DateTimeOffset(day.Year, day.Month, day.Day, Random.Shared.Next(8, 16), 0, 0, TimeSpan.Zero);
    }

    private static string RandomPhone() => $"+2011{Random.Shared.Next(10000000, 99999999)}";
}
