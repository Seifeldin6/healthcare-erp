using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Core.Data;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Endpoints;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class InpatientClinicalTests
{
    private const string WithInpatient = "[\"HospitalBookings\",\"Inpatient\"]";
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly ErpTestWebApplicationFactory _factory;

    public InpatientClinicalTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static readonly VitalSignsValues Normal = new(16, 97, SpO2Scale.Scale1, false, null, null, 120, 80, 70, Consciousness.Alert, 37.0m, null, null, null);

    [Fact]
    public void News2_ScoresThePublishedThresholds_AndBands()
    {
        var low = EarlyWarningScoring.Score(Normal)!;
        Assert.Equal(0, low.Total);
        Assert.Equal(EarlyWarningBand.Low, low.Band);
        Assert.Equal(720, low.NextObservationMinutes);

        // A single parameter scoring 3 (new confusion) is LowMedium even with a total of 3.
        var single = EarlyWarningScoring.Score(Normal with { Consciousness = Consciousness.NewConfusion })!;
        Assert.Equal(3, single.Total);
        Assert.True(single.AnySingleParameterThree);
        Assert.Equal(EarlyWarningBand.LowMedium, single.Band);

        // RR 22 (2) + SpO2 94 (1) + oxygen (2) = 5: Medium.
        var medium = EarlyWarningScoring.Score(Normal with { RespirationRate = 22, SpO2 = 94, OnOxygen = true })!;
        Assert.Equal(5, medium.Total);
        Assert.Equal(EarlyWarningBand.Medium, medium.Band);

        // RR 26 (3) + SpO2 90 (3) + SBP 95 (2) + pulse 120 (2) + temp 39.5 (2) = 12: High.
        var high = EarlyWarningScoring.Score(Normal with { RespirationRate = 26, SpO2 = 90, SystolicPressure = 95, Pulse = 120, TemperatureCelsius = 39.5m })!;
        Assert.Equal(12, high.Total);
        Assert.Equal(EarlyWarningBand.High, high.Band);
        Assert.Equal(15, high.NextObservationMinutes);

        // Scale 2: 90 on air scores 0, 97 on oxygen scores 3 (+2 for oxygen).
        Assert.Equal(0, EarlyWarningScoring.Score(Normal with { SpO2 = 90, SpO2Scale = SpO2Scale.Scale2 })!.Total);
        Assert.Equal(5, EarlyWarningScoring.Score(Normal with { SpO2 = 97, SpO2Scale = SpO2Scale.Scale2, OnOxygen = true })!.Total);

        // A partial set is not scored.
        Assert.Null(EarlyWarningScoring.Score(Normal with { Pulse = null }));
    }

    [Fact]
    public async Task Vitals_AreScored_Escalated_AppendOnly_AndOnlyTheCareTeamReachesThem()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var other = await s.ProvisionTenantAsync(WithInpatient);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var admission = await AdmitAsync(s, tenant);
        var url = $"/api/v1/inpatient/admissions/{admission.Id}";

        // A high set by a nurse opens an alert; the next set in the same band within the renotify window does not.
        var high = await PostVitalsAsync(tenant.Nurse.Client, admission.Id, HighSet());
        Assert.Equal(nameof(EarlyWarningBand.High), high.EarlyWarningBand);
        Assert.Equal(12, high.EarlyWarningScore);
        Assert.False(high.EarlyWarningPolicyReviewed);
        Assert.NotNull(high.AlertId);
        Assert.NotNull(high.NextObservationDueAtUtc);
        var again = await PostVitalsAsync(tenant.Nurse.Client, admission.Id, HighSet());
        Assert.Null(again.AlertId);

        // Partial set: stored, not scored.
        var partial = await PostVitalsAsync(tenant.Nurse.Client, admission.Id, new RecordVitalsRequest(18, null, null, null, null, null, null, null, 80, null, null, 3, null, null, null, null, null, null, null));
        Assert.Null(partial.EarlyWarningScore);
        Assert.Equal("IncompleteSet", partial.NotScoredReason);

        // The attending doctor is told, with no clinical content in the text.
        var notification = await WaitForNotificationAsync(tenant.Doctor.UserId, "EWS_ESCALATION");
        Assert.Contains(admission.AdmissionNumber, notification);
        Assert.DoesNotContain("score", notification, StringComparison.OrdinalIgnoreCase);

        // Roles and tenants.
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync($"{url}/vitals")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"{url}/vitals", HighSet(), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sa.GetAsync($"{url}/vitals")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.GetAsync($"{url}/vitals")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PostAsJsonAsync($"{url}/vitals", HighSet(), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Nurse.Client.GetAsync($"{url}/vitals"), HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.Doctor.Client.PostAsJsonAsync($"{url}/early-warning-alerts/{high.AlertId}/acknowledge", new AcknowledgeAlertRequest(null), Json),
            HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.GetAsync($"{url}/vitals")).StatusCode);

        // Only a doctor of the care team acknowledges, once.
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.PostAsJsonAsync($"{url}/early-warning-alerts/{high.AlertId}/acknowledge", new AcknowledgeAlertRequest(null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PostAsJsonAsync($"{url}/early-warning-alerts/{high.AlertId}/acknowledge", new AcknowledgeAlertRequest(null), Json)).StatusCode);
        var ack = await tenant.Doctor.Client.PostAsJsonAsync($"{url}/early-warning-alerts/{high.AlertId}/acknowledge", new AcknowledgeAlertRequest("Reviewed at bedside"), Json);
        Assert.Equal(HttpStatusCode.OK, ack.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Doctor.Client.PostAsJsonAsync($"{url}/early-warning-alerts/{high.AlertId}/acknowledge", new AcknowledgeAlertRequest(null), Json),
            HttpStatusCode.Conflict, "ALERT_ALREADY_ACKNOWLEDGED");

        // A correction is a new record; the original stays visible as superseded and the table refuses updates.
        var correction = await PostVitalsAsync(tenant.Nurse.Client, admission.Id, HighSet() with
        {
            CorrectsRecordId = again.Id, CorrectionKind = ClinicalCorrectionKind.EnteredInError, CorrectionReason = "Wrong patient"
        });
        Assert.Equal("EnteredInError", correction.NotScoredReason);
        var list = await tenant.Nurse.Client.GetFromJsonAsync<List<VitalSignsResponse>>($"{url}/vitals", Json);
        Assert.True(list!.Single(v => v.Id == again.Id).Superseded);
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/vitals", HighSet() with
        {
            CorrectsRecordId = Guid.NewGuid(), CorrectionKind = ClinicalCorrectionKind.Amended, CorrectionReason = "Typo"
        }, Json), HttpStatusCode.NotFound, "CLINICAL_RECORD_NOT_FOUND");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
            await Assert.ThrowsAnyAsync<Exception>(() => db.VitalSigns.Where(v => v.Id == high.Id).ExecuteUpdateAsync(x => x.SetProperty(v => v.Pulse, 60)));
            await Assert.ThrowsAnyAsync<Exception>(() => db.VitalSigns.Where(v => v.Id == high.Id).ExecuteDeleteAsync());
        }

        // A replayed client id returns the stored record.
        var replay = await tenant.Nurse.Client.PostAsJsonAsync($"{url}/vitals", HighSet() with { Id = high.Id }, Json);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);

        // The attending doctor's exclusion stops scoring; a chart with records can no longer be cancelled as made in error.
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PutAsJsonAsync($"{url}/early-warning-exclusion", new EarlyWarningExclusionRequest("End of life"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await tenant.Doctor.Client.PutAsJsonAsync($"{url}/early-warning-exclusion", new EarlyWarningExclusionRequest("End-of-life care"), Json)).StatusCode);
        Assert.Equal("ExcludedByDoctor", (await PostVitalsAsync(tenant.Nurse.Client, admission.Id, HighSet())).NotScoredReason);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync($"{url}/cancel", new ReasonRequest("Wrong patient"), Json),
            HttpStatusCode.Conflict, "ADMISSION_CANCEL_NOT_ALLOWED");
    }

    [Fact]
    public async Task Children_AreNotScored()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var child = await s.RegisterPatientAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var dob = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-10);
            await core.Patients.Where(p => p.Id == child.PatientId).ExecuteUpdateAsync(x => x.SetProperty(p => p.DateOfBirth, dob));
        }

        var admission = await AdmitAsync(s, tenant, child.PatientId);
        var vitals = await PostVitalsAsync(tenant.Nurse.Client, admission.Id, HighSet());
        Assert.Null(vitals.EarlyWarningScore);
        Assert.Equal("UnderMinimumAge", vitals.NotScoredReason);
        Assert.Null(vitals.AlertId);
    }

    [Fact]
    public async Task MedicationRecord_DerivesDueDoses_RefusesDuplicates_FlagsOfflineDuplicates_AndChargesGivenDoses()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var other = await s.ProvisionTenantAsync(WithInpatient);
        var admission = await AdmitAsync(s, tenant);
        var url = $"/api/v1/inpatient/admissions/{admission.Id}";
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);

        // Only a doctor of the care team orders.
        var request = new CreateMedicationOrderRequest("Ceftriaxone", null, 1m, "g", MedicationRoute.Intravenous, MedicationScheduleType.Scheduled,
            null, 12, null, null, start, null, "Over 30 minutes", false, false, "CEF1G", null);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.PostAsJsonAsync($"{url}/medication-orders", request, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PostAsJsonAsync($"{url}/medication-orders", request, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"{url}/medication-orders", request, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Doctor.Client.PostAsJsonAsync($"{url}/medication-orders", request, Json), HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");
        var order = await CreateOrderAsync(tenant.Doctor.Client, admission.Id, request);

        // The first dose is due now, the next one upcoming.
        var schedule = await tenant.Nurse.Client.GetFromJsonAsync<MedicationScheduleResponse>($"{url}/medication-schedule", Json);
        var doses = schedule!.Doses.Where(d => d.MedicationOrderId == order.Id).ToList();
        Assert.Equal(nameof(DoseStatus.Due), doses[0].Status);
        Assert.Equal(nameof(DoseStatus.Upcoming), doses[1].Status);
        var dueAt = doses[0].ScheduledForUtc;

        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/medication-administrations",
            Give(order.Id, dueAt.AddMinutes(7)), Json), HttpStatusCode.BadRequest, "DOSE_NOT_SCHEDULED");
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync($"{url}/medication-administrations", Give(order.Id, dueAt), Json)).StatusCode);

        var given = await PostAdministrationAsync(tenant.Nurse.Client, admission.Id, Give(order.Id, dueAt));
        Assert.Equal(doses[0].DoseId, given.DoseId);
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/medication-administrations", Give(order.Id, dueAt), Json),
            HttpStatusCode.Conflict, "DOSE_ALREADY_GIVEN");

        // An acknowledged second dose is stored with its reason; an offline duplicate is always stored and flagged.
        var acknowledged = await PostAdministrationAsync(tenant.Nurse.Client, admission.Id, Give(order.Id, dueAt) with { AcknowledgeDuplicate = true, DuplicateReason = "First dose was spilled" });
        Assert.True(acknowledged.DuplicateAcknowledged);
        var offline = await PostAdministrationAsync(tenant.Nurse.Client, admission.Id, Give(order.Id, dueAt) with { RecordedOffline = true });
        Assert.True(offline.PossibleDuplicate);
        Assert.NotNull(offline.SafetyFlagId);
        await WaitForNotificationAsync(tenant.Doctor.UserId, "MEDICATION_DUPLICATE_FLAGGED");

        var flags = await tenant.Doctor.Client.GetFromJsonAsync<List<MedicationSafetyFlagResponse>>($"{url}/medication-safety-flags", Json);
        Assert.Equal("DOSE_ALREADY_GIVEN", Assert.Single(flags!).Kind);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync($"{url}/medication-safety-flags/{offline.SafetyFlagId}/review", new ReviewSafetyFlagRequest("ok"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync($"{url}/medication-safety-flags/{offline.SafetyFlagId}/review", new ReviewSafetyFlagRequest("Duplicate entry, one dose given"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/medication-safety-flags/{offline.SafetyFlagId}/review", new ReviewSafetyFlagRequest("again"), Json),
            HttpStatusCode.Conflict, "SAFETY_FLAG_ALREADY_REVIEWED");

        // The schedule shows the dose as given.
        schedule = await tenant.Nurse.Client.GetFromJsonAsync<MedicationScheduleResponse>($"{url}/medication-schedule", Json);
        Assert.Equal(nameof(DoseStatus.Given), schedule!.Doses.Single(d => d.DoseId == doses[0].DoseId).Status);

        // Each given dose of a coded order is charged (unpriced at 0 without a price list item); a correction voids it.
        var item = await WaitForChargeAsync(given.Id);
        Assert.Equal(ChargeableServiceTypes.InpatientMedication, item.ServiceType);
        Assert.Equal(ChargePriceSources.Unpriced, item.PriceSource);
        Assert.Equal(0m, item.Amount);
        await PostAdministrationAsync(tenant.Nurse.Client, admission.Id, Give(order.Id, dueAt) with
        {
            CorrectsRecordId = acknowledged.Id, CorrectionKind = ClinicalCorrectionKind.EnteredInError, CorrectionReason = "Entered twice"
        });
        await WaitForVoidAsync(acknowledged.Id);

        // PRN limits: minimum interval and maximum per 24 hours.
        var prn = await CreateOrderAsync(tenant.Doctor.Client, admission.Id, new CreateMedicationOrderRequest("Paracetamol", null, 1m, "g", MedicationRoute.Oral,
            MedicationScheduleType.Prn, null, null, 240, 2, null, null, "For pain", false, false, null, null));
        var t0 = DateTimeOffset.UtcNow.AddHours(-9);
        await PostAdministrationAsync(tenant.Nurse.Client, admission.Id, Give(prn.Id, null) with { AdministeredAtUtc = t0 });
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/medication-administrations", Give(prn.Id, null) with { AdministeredAtUtc = t0.AddHours(1) }, Json),
            HttpStatusCode.Conflict, "PRN_INTERVAL_NOT_REACHED");
        await PostAdministrationAsync(tenant.Nurse.Client, admission.Id, Give(prn.Id, null) with { AdministeredAtUtc = t0.AddHours(5) });
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/medication-administrations", Give(prn.Id, null), Json),
            HttpStatusCode.Conflict, "PRN_MAX_DOSES_REACHED");

        // High-alert medicines need another clinician of the tenant as witness.
        var insulin = await CreateOrderAsync(tenant.Doctor.Client, admission.Id, new CreateMedicationOrderRequest("Insulin", null, 4m, "units", MedicationRoute.Subcutaneous,
            MedicationScheduleType.Once, null, null, null, null, DateTimeOffset.UtcNow, null, null, true, true, null, null));
        var insulinDose = insulin.StartAtUtc;
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/medication-administrations", Give(insulin.Id, insulinDose), Json),
            HttpStatusCode.BadRequest, "WITNESS_REQUIRED");
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/medication-administrations", Give(insulin.Id, insulinDose) with { WitnessUserId = other.Nurse.UserId }, Json),
            HttpStatusCode.BadRequest, "WITNESS_REQUIRED");
        var witnessed = await PostAdministrationAsync(tenant.Nurse.Client, admission.Id, Give(insulin.Id, insulinDose) with { WitnessUserId = tenant.SecondDoctor.UserId });
        Assert.Equal(tenant.SecondDoctor.UserId, witnessed.WitnessUserId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
            await Assert.ThrowsAnyAsync<Exception>(() => db.MedicationAdministrations.Where(a => a.Id == given.Id).ExecuteDeleteAsync());
        }

        // Discharge discontinues every active order with the system as actor.
        Assert.Equal(HttpStatusCode.OK, (await tenant.Nurse.Client.PostAsJsonAsync($"{url}/discharge", new DischargePatientRequest(DischargeType: DischargeType.AgainstMedicalAdvice), Json)).StatusCode);
        var orders = await tenant.Doctor.Client.GetFromJsonAsync<List<MedicationOrderResponse>>($"{url}/medication-orders", Json);
        Assert.All(orders!, o => Assert.Equal(nameof(MedicationOrderStatus.Discontinued), o.Status));
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/vitals", HighSet(), Json), HttpStatusCode.Conflict, "ADMISSION_NOT_OPEN");
    }

    [Fact]
    public async Task TwoConcurrentOnlineAdministrations_OfOneDose_RecordExactlyOne()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var admission = await AdmitAsync(s, tenant);
        var order = await CreateOrderAsync(tenant.Doctor.Client, admission.Id, new CreateMedicationOrderRequest("Heparin", null, 5000m, "units", MedicationRoute.Subcutaneous,
            MedicationScheduleType.Scheduled, null, 8, null, null, DateTimeOffset.UtcNow.AddMinutes(-5), null, null, false, true, null, null));
        var url = $"/api/v1/inpatient/admissions/{admission.Id}/medication-administrations";

        var responses = await Task.WhenAll(
            tenant.Nurse.Client.PostAsJsonAsync(url, Give(order.Id, order.StartAtUtc), Json),
            tenant.Doctor.Client.PostAsJsonAsync(url, Give(order.Id, order.StartAtUtc), Json),
            tenant.Nurse.Client.PostAsJsonAsync(url, Give(order.Id, order.StartAtUtc), Json));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            await ScenarioHelper.AssertErrorAsync(loser, HttpStatusCode.Conflict, "DOSE_ALREADY_GIVEN");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
        Assert.Equal(1, await db.MedicationAdministrations.CountAsync(a => a.MedicationOrderId == order.Id));
    }

    [Fact]
    public async Task Notes_AreAppendOnly_AndSbarHandover_IsAcknowledgedOnlyByTheReceivingNurse()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var other = await s.ProvisionTenantAsync(WithInpatient);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var receiving = await s.CreateStaffAsync(sa, tenant.TenantId, Erp.Modules.Core.Enums.UserRole.Nurse, "nurse2");
        var admission = await AdmitAsync(s, tenant);
        var url = $"/api/v1/inpatient/admissions/{admission.Id}";

        // Nurses write nursing notes, doctors of the care team progress notes; nobody else.
        var nursing = await tenant.Nurse.Client.PostAsJsonAsync($"{url}/notes", new WriteClinicalNoteRequest(ClinicalNoteKind.Nursing, "Settled overnight", null, null, null, null), Json);
        Assert.Equal(HttpStatusCode.Created, nursing.StatusCode);
        var note = (await nursing.Content.ReadFromJsonAsync<ClinicalNoteResponse>(Json))!;
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.PostAsJsonAsync($"{url}/notes", new WriteClinicalNoteRequest(ClinicalNoteKind.DoctorProgress, "x", null, null, null, null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await tenant.Doctor.Client.PostAsJsonAsync($"{url}/notes", new WriteClinicalNoteRequest(ClinicalNoteKind.DoctorProgress, "Improving", null, null, null, null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PostAsJsonAsync($"{url}/notes", new WriteClinicalNoteRequest(ClinicalNoteKind.DoctorProgress, "x", null, null, null, null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync($"{url}/notes")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Nurse.Client.GetAsync($"{url}/notes"), HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Created, (await tenant.Nurse.Client.PostAsJsonAsync($"{url}/notes",
            new WriteClinicalNoteRequest(ClinicalNoteKind.Nursing, "Settled until 03:00", null, note.Id, ClinicalCorrectionKind.Amended, "Time added"), Json)).StatusCode);
        var notes = await tenant.Doctor.Client.GetFromJsonAsync<List<ClinicalNoteResponse>>($"{url}/notes", Json);
        Assert.True(notes!.Single(n => n.Id == note.Id).Superseded);

        // Draft for the ward, then an SBAR handover to the receiving nurse.
        var draft = await tenant.Nurse.Client.GetFromJsonAsync<HandoverDraftResponse>($"/api/v1/inpatient/wards/{admission.WardId}/handover-draft", Json);
        var row = Assert.Single(draft!.Patients);
        Assert.Equal(admission.Id, row.AdmissionId);
        Assert.True(row.NotesSinceLastHandover >= 2);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.GetAsync($"/api/v1/inpatient/wards/{admission.WardId}/handover-draft")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Nurse.Client.GetAsync($"/api/v1/inpatient/wards/{admission.WardId}/handover-draft"), HttpStatusCode.NotFound, "WARD_NOT_FOUND");

        var entries = new List<HandoverEntryRequest> { new(admission.Id, "Stable", "Day 1 pneumonia", "Improving", "Continue antibiotics") };
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync("/api/v1/inpatient/handovers",
            new StartHandoverRequest(admission.WardId, today, "Day", tenant.Doctor.UserId, entries), Json), HttpStatusCode.BadRequest, "NURSE_NOT_ELIGIBLE");
        var started = await tenant.Nurse.Client.PostAsJsonAsync("/api/v1/inpatient/handovers", new StartHandoverRequest(admission.WardId, today, "Day", receiving.UserId, entries), Json);
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        var handover = (await started.Content.ReadFromJsonAsync<HandoverResponse>(Json))!;
        Assert.Equal(nameof(HandoverStatus.Draft), handover.Status);

        // A draft is not acknowledged; only the outgoing nurse gives it; only the receiving nurse acknowledges, once.
        await ScenarioHelper.AssertErrorAsync(await receiving.Client.PostAsJsonAsync($"/api/v1/inpatient/handovers/{handover.Id}/acknowledge", new AcknowledgeHandoverRequest(null), Json),
            HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        Assert.Equal(HttpStatusCode.Forbidden, (await receiving.Client.PostAsync($"/api/v1/inpatient/handovers/{handover.Id}/give", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Nurse.Client.PutAsJsonAsync($"/api/v1/inpatient/handovers/{handover.Id}/entries",
            new ReplaceHandoverEntriesRequest([new(admission.Id, "Stable", "Day 1", "Improving", "Recheck vitals at 20:00")]), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Nurse.Client.PostAsync($"/api/v1/inpatient/handovers/{handover.Id}/give", null)).StatusCode);
        await WaitForNotificationAsync(receiving.UserId, "HANDOVER_PENDING_ACK");
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.PostAsJsonAsync($"/api/v1/inpatient/handovers/{handover.Id}/acknowledge", new AcknowledgeHandoverRequest(null), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Nurse.Client.PostAsJsonAsync($"/api/v1/inpatient/handovers/{handover.Id}/acknowledge", new AcknowledgeHandoverRequest(null), Json),
            HttpStatusCode.NotFound, "HANDOVER_NOT_FOUND");
        var ack = await receiving.Client.PostAsJsonAsync($"/api/v1/inpatient/handovers/{handover.Id}/acknowledge", new AcknowledgeHandoverRequest("Received"), Json);
        Assert.Equal(HttpStatusCode.OK, ack.StatusCode);
        Assert.Equal(nameof(HandoverStatus.Acknowledged), (await ack.Content.ReadFromJsonAsync<HandoverResponse>(Json))!.Status);
        await ScenarioHelper.AssertErrorAsync(await receiving.Client.PostAsJsonAsync($"/api/v1/inpatient/handovers/{handover.Id}/acknowledge", new AcknowledgeHandoverRequest(null), Json),
            HttpStatusCode.Conflict, "HANDOVER_ALREADY_ACKNOWLEDGED");
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PutAsJsonAsync($"/api/v1/inpatient/handovers/{handover.Id}/entries", new ReplaceHandoverEntriesRequest(entries), Json),
            HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        var read = await tenant.Nurse.Client.GetFromJsonAsync<HandoverResponse>($"/api/v1/inpatient/handovers/{handover.Id}", Json);
        Assert.Equal("Recheck vitals at 20:00", Assert.Single(read!.Entries).Recommendation);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync($"/api/v1/inpatient/handovers/{handover.Id}")).StatusCode);
    }

    [Fact]
    public async Task Procedures_AndConsumables_AreCharged_CorrectionsVoidThem_AndTasksFollowTheirStates()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var other = await s.ProvisionTenantAsync(WithInpatient);
        var admission = await AdmitAsync(s, tenant);
        var url = $"/api/v1/inpatient/admissions/{admission.Id}";

        var admin = tenant.TenantAdmin.Client;
        var service = await admin.PostAsJsonAsync("/api/v1/billing/services", new { serviceType = ChargeableServiceTypes.InpatientProcedure, code = "CVC", name = "Central line", unit = "PerProcedure" }, Json);
        Assert.Equal(HttpStatusCode.Created, service.StatusCode);
        var serviceId = (await service.Content.ReadFromJsonAsync<Erp.Modules.Accounting.Endpoints.BillableServiceResponse>(Json))!.Id;
        var list = await admin.PostAsJsonAsync("/api/v1/billing/price-lists", new { name = "Self-pay", kind = "SelfPay", isDefault = true }, Json);
        var listId = (await list.Content.ReadFromJsonAsync<Erp.Modules.Accounting.Endpoints.PriceListResponse>(Json))!.Id;
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/billing/price-lists/{listId}/items/{serviceId}", new { unitPrice = 750m }, Json)).StatusCode);

        // A procedure by the attending doctor is charged at the list price; the desk cannot record one.
        var procedureRequest = new RecordProcedureRequest("CVC", null, null, "Right internal jugular", null, null, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync($"{url}/procedures", procedureRequest, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Nurse.Client.PostAsJsonAsync($"{url}/procedures", procedureRequest, Json), HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");
        var procedureResponse = await tenant.Doctor.Client.PostAsJsonAsync($"{url}/procedures", procedureRequest, Json);
        Assert.Equal(HttpStatusCode.Created, procedureResponse.StatusCode);
        var procedure = (await procedureResponse.Content.ReadFromJsonAsync<ProcedureResponse>(Json))!;
        var procedureItem = await WaitForChargeAsync(procedure.Id);
        Assert.Equal(750m, procedureItem.Amount);
        Assert.Equal(ChargePriceSources.PriceList, procedureItem.PriceSource);
        Assert.Equal(EncounterTypes.Inpatient, procedureItem.EncounterType);

        // Consumables without a price are recorded at 0 with their quantity; a correction voids the item and charges the new one.
        var used = await tenant.Nurse.Client.PostAsJsonAsync($"{url}/consumables", new RecordConsumableRequest("GAUZE", 3m, procedure.Id, null, null, null, null), Json);
        Assert.Equal(HttpStatusCode.Created, used.StatusCode);
        var consumable = (await used.Content.ReadFromJsonAsync<ConsumableResponse>(Json))!;
        var consumableItem = await WaitForChargeAsync(consumable.Id);
        Assert.Equal(3m, consumableItem.Quantity);
        Assert.Equal(ChargePriceSources.Unpriced, consumableItem.PriceSource);
        var corrected = await tenant.Nurse.Client.PostAsJsonAsync($"{url}/consumables",
            new RecordConsumableRequest("GAUZE", 2m, procedure.Id, null, consumable.Id, ClinicalCorrectionKind.Amended, "Two were used"), Json);
        Assert.Equal(HttpStatusCode.Created, corrected.StatusCode);
        await WaitForVoidAsync(consumable.Id);
        Assert.Equal(2m, (await WaitForChargeAsync((await corrected.Content.ReadFromJsonAsync<ConsumableResponse>(Json))!.Id)).Quantity);

        // Tasks: created by a nurse, completed twice without error, cancelled only while open; discharge cancels open ones.
        var created = await tenant.Nurse.Client.PostAsJsonAsync($"{url}/tasks", new CreateWardTaskRequest("Dressing change", null, DateTimeOffset.UtcNow.AddHours(2), "Day"), Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var task = (await created.Content.ReadFromJsonAsync<WardTaskResponse>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await tenant.Nurse.Client.PostAsync($"{url}/tasks/{task.Id}/complete", null)).StatusCode);
        var again = await tenant.Doctor.Client.PostAsync($"{url}/tasks/{task.Id}/complete", null);
        Assert.Equal(nameof(WardTaskStatus.Done), (await again.Content.ReadFromJsonAsync<WardTaskResponse>(Json))!.Status);
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"{url}/tasks/{task.Id}/cancel", new CancelWardTaskRequest("Not needed"), Json),
            HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        var open = (await (await tenant.Nurse.Client.PostAsJsonAsync($"{url}/tasks", new CreateWardTaskRequest("Remove cannula", null, null, null), Json)).Content.ReadFromJsonAsync<WardTaskResponse>(Json))!;
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync($"{url}/tasks")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await tenant.Nurse.Client.PostAsJsonAsync($"{url}/discharge", new DischargePatientRequest(DischargeType: DischargeType.AgainstMedicalAdvice), Json)).StatusCode);
        var tasks = await tenant.Nurse.Client.GetFromJsonAsync<List<WardTaskResponse>>($"{url}/tasks", Json);
        Assert.Equal(nameof(WardTaskStatus.Cancelled), tasks!.Single(t => t.Id == open.Id).Status);
    }

    private static RecordVitalsRequest HighSet()
        => new(26, 90, SpO2Scale.Scale1, false, null, null, 95, 60, 120, Consciousness.Alert, 39.5m, 4, null, null, null, null, null, null, null);

    private static RecordAdministrationRequest Give(Guid orderId, DateTimeOffset? scheduledFor)
        => new(orderId, scheduledFor, AdministrationOutcome.Given, null, null, null, null, null, null, true, true, null, false, false, null, null, null, null);

    private async Task<AdmissionResponse> AdmitAsync(ScenarioHelper s, TenantScenario tenant, Guid? patientId = null)
    {
        var admin = tenant.TenantAdmin.Client;
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var type = await admin.PostAsJsonAsync("/api/v1/inpatient/room-types", new CreateRoomTypeRequest($"T{suffix}", "Ward bed"), Json);
        Assert.Equal(HttpStatusCode.Created, type.StatusCode);
        var roomType = (await type.Content.ReadFromJsonAsync<RoomTypeResponse>(Json))!;
        var wardResponse = await admin.PostAsJsonAsync("/api/v1/inpatient/wards", new CreateWardRequest(tenant.CenterId, $"W{suffix}", "Medical ward", WardType.Medical, GenderPolicy.Mixed), Json);
        var ward = (await wardResponse.Content.ReadFromJsonAsync<WardResponse>(Json))!;
        var room = (await (await admin.PostAsJsonAsync($"/api/v1/inpatient/wards/{ward.Id}/rooms", new CreateRoomRequest("R1", roomType.Id), Json)).Content.ReadFromJsonAsync<RoomResponse>(Json))!;
        var bed = (await (await admin.PostAsJsonAsync($"/api/v1/inpatient/rooms/{room.Id}/beds", new CreateBedRequest("B1"), Json)).Content.ReadFromJsonAsync<BedResponse>(Json))!;

        var patient = patientId ?? (await s.RegisterPatientAsync()).PatientId;
        await s.OpenFileAsync(tenant.TenantId, patient);
        var response = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            new AdmitPatientRequest(bed.Id, PatientId: patient, AttendingDoctorUserId: tenant.Doctor.UserId, AdmissionType: AdmissionType.Emergency), Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<AdmissionResponse>(raw, Json)!;
    }

    private static async Task<VitalSignsResponse> PostVitalsAsync(HttpClient client, Guid admissionId, RecordVitalsRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/vitals", request, Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<VitalSignsResponse>(raw, Json)!;
    }

    private static async Task<MedicationOrderResponse> CreateOrderAsync(HttpClient client, Guid admissionId, CreateMedicationOrderRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/medication-orders", request, Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<MedicationOrderResponse>(raw, Json)!;
    }

    private static async Task<MedicationAdministrationResponse> PostAdministrationAsync(HttpClient client, Guid admissionId, RecordAdministrationRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/medication-administrations", request, Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<MedicationAdministrationResponse>(raw, Json)!;
    }

    private async Task<string> WaitForNotificationAsync(Guid userId, string type)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var message = await db.Notifications.AsNoTracking().Where(n => n.RecipientUserId == userId && n.Type == type).Select(n => n.Message).FirstOrDefaultAsync();
            if (message is not null)
                return message;
            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException($"No {type} notification reached the user.");
    }

    private async Task<Erp.Modules.Accounting.Entities.ChargeItem> WaitForChargeAsync(Guid chargeItemId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            var item = await db.ChargeItems.AsNoTracking().FirstOrDefaultAsync(c => c.Id == chargeItemId);
            if (item is not null)
                return item;
            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException("No medication charge item reached the charge items store.");
    }

    private async Task WaitForVoidAsync(Guid chargeItemId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            if (await db.ChargeItems.AsNoTracking().AnyAsync(c => c.Id == chargeItemId && c.VoidedAtUtc != null))
                return;
            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException("The corrected medication charge was not voided.");
    }
}
