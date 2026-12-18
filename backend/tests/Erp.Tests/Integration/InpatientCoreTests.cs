using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Endpoints;
using Erp.Modules.Accounting.Entities;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Endpoints;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Sync;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class InpatientCoreTests
{
    private const string WithInpatient = "[\"HospitalBookings\",\"Inpatient\"]";
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly ErpTestWebApplicationFactory _factory;

    public InpatientCoreTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Admission_Transfer_Discharge_Deposits_AndStayCharges_FollowTheRules_InsideTheTenant()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var other = await s.ProvisionTenantAsync(WithInpatient);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var setup = await SetUpWardAsync(tenant, beds: 3);
        var femaleWard = await SetUpWardAsync(tenant, beds: 1, GenderPolicy.Female, setup.RoomType);
        await PriceStayAsync(tenant, setup.RoomType.Code, 500m);
        var patient = await s.RegisterPatientAsync(tenant.TenantId);
        var second = await s.RegisterPatientAsync(tenant.TenantId);

        // Roles and tenants: SuperAdmin and patients have no staff route; another tenant does not see the bed.
        Assert.Equal(HttpStatusCode.Forbidden, (await sa.GetAsync("/api/v1/inpatient/admissions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync("/api/v1/inpatient/admissions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/room-types", new CreateRoomTypeRequest("X1", "X"), Json)).StatusCode);
        // Task 26 (M-01): a tenant with no file and no booking for the patient cannot admit (or probe) the patient.
        var otherSetup = await SetUpWardAsync(other, beds: 1);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(otherSetup.Beds[0], patient.PatientId, other.Doctor.UserId, AdmissionType.Emergency), Json), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.Doctor.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests",
            new CreateAdmissionRequestRequest(patient.PatientId, other.CenterId, other.Doctor.UserId, AdmissionType.Elective), Json), HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        await s.OpenFileAsync(other.TenantId, patient.PatientId);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(setup.Beds[0], patient.PatientId, other.Doctor.UserId, AdmissionType.Emergency), Json), HttpStatusCode.NotFound, "BED_NOT_FOUND");

        // Direct emergency admission by Reception; the bed is taken, the patient has one open admission.
        var admission = await AdmitAsync(tenant.Reception.Client, Direct(setup.Beds[0], patient.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency));
        Assert.StartsWith("A-", admission.AdmissionNumber);
        Assert.Equal(nameof(AdmissionStatus.Admitted), admission.Status);
        Assert.Single(admission.CareTeam, m => m.UserId == tenant.Doctor.UserId && m.Role == nameof(CareTeamRole.Attending));
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(setup.Beds[1], patient.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency), Json), HttpStatusCode.Conflict, "PATIENT_ALREADY_ADMITTED");
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(setup.Beds[0], second.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency), Json), HttpStatusCode.Conflict, "BED_NOT_AVAILABLE");
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(femaleWard.Beds[0], second.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency), Json), HttpStatusCode.Conflict, "WARD_GENDER_MISMATCH");
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.GetAsync($"/api/v1/inpatient/admissions/{admission.Id}"), HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");

        // The bed board shows the patient without clinical fields; another tenant cannot read this branch.
        var board = await tenant.Reception.Client.GetFromJsonAsync<BedBoardResponse>($"/api/v1/inpatient/bed-board?branchId={tenant.CenterId}", Json);
        var row = board!.Wards.Single(w => w.WardId == setup.WardId).Beds.Single(b => b.BedId == setup.Beds[0]);
        Assert.Equal(admission.Id, row.AdmissionId);
        Assert.Equal(nameof(BedStatus.Occupied), row.Status);
        Assert.NotNull(row.PatientName);
        Assert.NotNull(row.FileNumber);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.GetAsync($"/api/v1/inpatient/bed-board?branchId={tenant.CenterId}"), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");

        // Care team: the attending doctor adds doctors and nurses, the desk nurses only, other doctors nobody.
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/care-team",
            new AddCareTeamMemberRequest(tenant.SecondDoctor.UserId, CareTeamRole.Consulting), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/care-team",
            new AddCareTeamMemberRequest(tenant.SecondDoctor.UserId, CareTeamRole.Consulting), Json)).StatusCode);
        var withNurse = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/care-team",
            new AddCareTeamMemberRequest(tenant.Nurse.UserId, CareTeamRole.PrimaryNurse), Json);
        Assert.Equal(HttpStatusCode.OK, withNurse.StatusCode);
        var team = (await withNurse.Content.ReadFromJsonAsync<AdmissionResponse>(Json))!.CareTeam;
        Assert.Equal(3, team.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.DeleteAsync(
            $"/api/v1/inpatient/admissions/{admission.Id}/care-team/{team.Single(m => m.UserId == tenant.Nurse.UserId).Id}")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/care-team",
            new AddCareTeamMemberRequest(tenant.Doctor.UserId, CareTeamRole.PrimaryNurse), Json), HttpStatusCode.BadRequest, "NURSE_NOT_ELIGIBLE");
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.DeleteAsync(
            $"/api/v1/inpatient/admissions/{admission.Id}/care-team/{team.Single(m => m.UserId == tenant.SecondDoctor.UserId).Id}")).StatusCode);

        // Desk deposits with gapless receipts join the cashier's open drawer; clinicians do not take money.
        Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/cash-drawer/shifts",
            new OpenCashDrawerShiftRequest(tenant.CenterId, 50m), Json)).StatusCode);
        var deposit1 = await DepositAsync(tenant.Reception.Client, admission.Id, 1000m);
        var drawer = await tenant.Reception.Client.GetFromJsonAsync<CashDrawerShiftReport>($"/api/v1/hospital-bookings/cash-drawer/shifts/current?hospitalCenterId={tenant.CenterId}", Json);
        Assert.Equal(1000m, Assert.Single(drawer!.Deposits!).Amount);
        Assert.Equal(1050m, drawer.ExpectedCash);
        var deposit2 = await DepositAsync(tenant.TenantAdmin.Client, admission.Id, 200m);
        Assert.Equal(long.Parse(deposit1.ReceiptNumber[4..]) + 1, long.Parse(deposit2.ReceiptNumber[4..]));
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/deposits", new RecordDepositRequest(10m, DepositMethod.Cash), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync($"/api/v1/inpatient/deposits/{deposit1.Id}/receipt")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.GetAsync($"/api/v1/inpatient/deposits/{deposit1.Id}/receipt"), HttpStatusCode.NotFound, "DEPOSIT_NOT_FOUND");

        // Transfer within the branch by a nurse; the old bed is cleaned before the next patient.
        var transfer = await tenant.Nurse.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/transfer", new TransferPatientRequest(setup.Beds[1], "Closer to the nursing station"), Json);
        Assert.Equal(HttpStatusCode.OK, transfer.StatusCode);
        Assert.Equal(setup.Beds[1], (await transfer.Content.ReadFromJsonAsync<AdmissionResponse>(Json))!.BedId);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/inpatient/beds/{setup.Beds[0]}/mark-clean", new BedStatusChangeRequest(), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Nurse.Client.PostAsJsonAsync($"/api/v1/inpatient/beds/{setup.Beds[0]}/mark-clean", new BedStatusChangeRequest(), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Nurse.Client.PostAsJsonAsync($"/api/v1/inpatient/beds/{setup.Beds[0]}/mark-clean", new BedStatusChangeRequest(), Json),
            HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        // Discharge order only by a doctor of the care team; refunds only after discharge.
        var order = new OrderDischargeRequest(DischargeType.Routine, new DischargeSummaryRequest("J18.9", "Pneumonia treated; stable.",
            DischargeMedications: [new DischargeMedication("Amoxicillin", "500 mg", "3 times a day", "7 days", null)]));
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge-order", order, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge-order", order, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge-order", order, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/deposit-refunds",
            new RefundDepositRequest(100m, DepositMethod.Cash, "Too early"), Json), HttpStatusCode.Conflict, "DEPOSIT_REFUND_NOT_ALLOWED");

        var discharged = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge", new DischargePatientRequest(), Json);
        Assert.Equal(HttpStatusCode.OK, discharged.StatusCode);
        Assert.Equal(nameof(AdmissionStatus.Discharged), (await discharged.Content.ReadFromJsonAsync<AdmissionResponse>(Json))!.Status);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge", new DischargePatientRequest(), Json),
            HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        // At least the minimum day is charged at the room type's price list price; deposits reach the running bill.
        var stay = await WaitForStayItemAsync(admission.Id);
        Assert.Equal(500m, stay.UnitPrice);
        Assert.Equal(ChargePriceSources.PriceList, stay.PriceSource);
        Assert.Equal(ChargeSettlementStatuses.OnAccount, stay.SettlementStatus);
        await WaitForEntriesAsync(admission.Id, 2);
        var bill = await tenant.Reception.Client.GetFromJsonAsync<RunningBillResponse>($"/api/v1/billing/running-bills/Inpatient/{admission.Id}", Json);
        Assert.Equal(1200m, bill!.DepositsTotal);
        Assert.Equal(bill.OnAccountTotal - 1200m, bill.Balance);

        // Refunds: Reception is refused in the default TenantAdmin-only mode; never above the balance.
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/deposit-refunds",
            new RefundDepositRequest(100m, DepositMethod.Cash, "Balance"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/deposit-refunds",
            new RefundDepositRequest(5000m, DepositMethod.Cash, "Balance"), Json), HttpStatusCode.Conflict, "DEPOSIT_REFUND_EXCEEDS_BALANCE");
        // M-09: the unpaid on-account charges stay covered by the deposit unless the TenantAdmin overrides with a reason.
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/deposit-refunds",
            new RefundDepositRequest(1200m - bill.OnAccountTotal + 1m, DepositMethod.Cash, "Balance"), Json), HttpStatusCode.Conflict, "DEPOSIT_REFUND_UNPAID_CHARGES");
        Assert.Equal(HttpStatusCode.Created, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/deposit-refunds",
            new RefundDepositRequest(1200m - bill.OnAccountTotal, DepositMethod.Cash, "Unused deposit"), Json)).StatusCode);
        var deposits = await tenant.Reception.Client.GetFromJsonAsync<AdmissionDepositsResponse>($"/api/v1/inpatient/admissions/{admission.Id}/deposits", Json);
        Assert.Equal(bill.OnAccountTotal, deposits!.Balance);
        Assert.Equal(HttpStatusCode.Created, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission.Id}/deposit-refunds",
            new RefundDepositRequest(100m, DepositMethod.Cash, "Charges waived by the director", OverrideUnpaidCharges: true), Json)).StatusCode);
        deposits = await tenant.Reception.Client.GetFromJsonAsync<AdmissionDepositsResponse>($"/api/v1/inpatient/admissions/{admission.Id}/deposits", Json);
        Assert.Equal(bill.OnAccountTotal - 100m, deposits!.Balance);

        // The patient's app: the own admission with the discharge summary, never the bill.
        var mine = await patient.Client.GetFromJsonAsync<List<PatientAdmissionResponse>>("/api/v1/inpatient/patients/me/admissions", Json);
        var own = Assert.Single(mine!);
        Assert.False(own.StatusOnly);
        Assert.Equal("Pneumonia treated; stable.", own.DischargeSummary!.Summary);
        Assert.Single(own.DischargeSummary.DischargeMedications);

        // The discharge summary: the attending doctor reads it (audited); Reception never does.
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.GetAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge-summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync($"/api/v1/inpatient/admissions/{admission.Id}/discharge-summary")).StatusCode);

        var history = await tenant.Reception.Client.GetFromJsonAsync<List<AdmissionHistoryResponse>>($"/api/v1/inpatient/admissions/{admission.Id}/history", Json);
        Assert.Equal(["Admitted", "Transferred", "DischargeOrdered", "Discharged"], history!.Where(h => h.Action != "CareTeamChanged").Select(h => h.Action).ToArray());
        Assert.Equal(3, history!.Count(h => h.Action == "CareTeamChanged"));

        using var scope = _factory.Services.CreateScope();
        var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        foreach (var action in new[] { AuditActionType.AdmitPatient, AuditActionType.TransferPatient, AuditActionType.DischargePatient, AuditActionType.RecordAdmissionDeposit,
                     AuditActionType.RefundAdmissionDeposit, AuditActionType.ReadInpatientChart, AuditActionType.ChangeBedStatus })
            Assert.True(await core.AuditLogs.AnyAsync(a => a.TenantId == tenant.TenantId && a.ActionType == action), action.ToString());
        var overrideAudit = await core.AuditLogs.AsNoTracking().SingleAsync(a => a.TenantId == tenant.TenantId &&
            a.ActionType == AuditActionType.RefundAdmissionDeposit && a.Reason == "Charges waived by the director");
        Assert.Contains("\"OverrideUnpaidCharges\": true", overrideAudit.NewValuesJson);
        Assert.True(await core.PatientFileNumbers.AnyAsync(f => f.TenantId == tenant.TenantId && f.PatientId == patient.PatientId));
        Assert.True(await core.Notifications.AnyAsync(n => n.RecipientUserId == patient.UserId && n.Type == "PATIENT_DISCHARGED"));

        // Offline feeds of beds and admissions stay inside the tenant.
        var feed = await tenant.Nurse.Client.GetFromJsonAsync<SyncFeedResponse<AdmissionSyncDto>>("/api/v1/inpatient/sync/admissions", Json);
        Assert.Contains(feed!.Changes, c => c.Id == admission.Id);
        var foreignFeed = await other.Nurse.Client.GetFromJsonAsync<SyncFeedResponse<BedSyncDto>>("/api/v1/inpatient/sync/beds", Json);
        Assert.DoesNotContain(foreignFeed!.Changes, c => c.Id == setup.Beds[0]);
    }

    [Fact]
    public async Task TwoConcurrentAdmissions_IntoOneBed_AdmitExactlyOne()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var setup = await SetUpWardAsync(tenant, beds: 1);
        var first = await s.RegisterPatientAsync(tenant.TenantId);
        var second = await s.RegisterPatientAsync(tenant.TenantId);

        var responses = await Task.WhenAll(
            tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions", Direct(setup.Beds[0], first.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency), Json),
            tenant.Nurse.Client.PostAsJsonAsync("/api/v1/inpatient/admissions", Direct(setup.Beds[0], second.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency), Json));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.Created);
        await ScenarioHelper.AssertErrorAsync(loser, HttpStatusCode.Conflict, "BED_NOT_AVAILABLE");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
        Assert.Equal(1, await db.BedStays.CountAsync(st => st.BedId == setup.Beds[0] && st.EndedAtUtc == null));
    }

    [Fact]
    public async Task ElectiveDeposit_IsRequiredOnlyWhenTheTenantTurnsItOn_NeverForEmergencies_AndALapsedModuleFinishesOpenCare()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var setup = await SetUpWardAsync(tenant, beds: 4, depositAmount: 2000m);
        var elective = await s.RegisterPatientAsync(tenant.TenantId);
        var emergency = await s.RegisterPatientAsync(tenant.TenantId);
        var third = await s.RegisterPatientAsync(tenant.TenantId);

        // Without the tenant setting no deposit is needed, even for an elective admission into that room type.
        var free = await AdmitAsync(tenant.Reception.Client, Direct(setup.Beds[3], third.PatientId, tenant.Doctor.UserId, AdmissionType.Elective));

        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PutAsJsonAsync("/api/v1/inpatient/settings", new UpdateInpatientSettingsRequest("00:00", 1, true), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PutAsJsonAsync("/api/v1/inpatient/settings", new UpdateInpatientSettingsRequest("00:00", 1, true), Json)).StatusCode);

        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(setup.Beds[0], elective.PatientId, tenant.Doctor.UserId, AdmissionType.Elective), Json), HttpStatusCode.Conflict, "ELECTIVE_DEPOSIT_REQUIRED");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(setup.Beds[0], elective.PatientId, tenant.Doctor.UserId, AdmissionType.Elective) with { InitialDeposit = new InitialDepositRequest(1500m, DepositMethod.Cash) }, Json),
            HttpStatusCode.Conflict, "ELECTIVE_DEPOSIT_REQUIRED");
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(setup.Beds[0], elective.PatientId, tenant.Doctor.UserId, AdmissionType.Elective) with { InitialDeposit = new InitialDepositRequest(2000m, DepositMethod.Cash) }, Json)).StatusCode);
        var withDeposit = await AdmitAsync(tenant.Reception.Client,
            Direct(setup.Beds[0], elective.PatientId, tenant.Doctor.UserId, AdmissionType.Elective) with { InitialDeposit = new InitialDepositRequest(2000m, DepositMethod.Card, "DEV-7") });
        Assert.NotNull(withDeposit.InitialDeposit);
        Assert.Equal("DEV-7", withDeposit.InitialDeposit!.ProvisionalReceiptReference);

        // An emergency admission never needs a deposit; a nurse admits it.
        var urgent = await AdmitAsync(tenant.Nurse.Client, Direct(setup.Beds[1], emergency.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency));

        // Cancelled in error by the desk: the bed is free at once; a doctor cannot cancel.
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{free.Id}/cancel", new ReasonRequest("Wrong patient"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{free.Id}/cancel", new ReasonRequest("Wrong patient"), Json)).StatusCode);
        var board = await tenant.Reception.Client.GetFromJsonAsync<BedBoardResponse>($"/api/v1/inpatient/bed-board?branchId={tenant.CenterId}", Json);
        Assert.Equal(nameof(BedStatus.Available), board!.Wards.SelectMany(w => w.Beds).Single(b => b.BedId == setup.Beds[3]).Status);

        // The census records each local day the patient spent in a bed at the census time, once.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InpatientDbContext>();
            var earlier = DateTimeOffset.UtcNow.AddDays(-3);
            await db.Admissions.Where(a => a.Id == urgent.Id).ExecuteUpdateAsync(x => x.SetProperty(a => a.AdmittedAtUtc, earlier));
            await db.BedStays.Where(st => st.AdmissionId == urgent.Id).ExecuteUpdateAsync(x => x.SetProperty(st => st.StartedAtUtc, earlier));
            var runner = scope.ServiceProvider.GetRequiredService<StayCensusRunner>();
            await runner.RunAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            var days = await db.StayChargeDays.CountAsync(d => d.AdmissionId == urgent.Id);
            Assert.InRange(days, 3, 4);
            await runner.RunAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(days, await db.StayChargeDays.CountAsync(d => d.AdmissionId == urgent.Id));
        }

        // The Inpatient module lapses: setup and new admissions are refused; care of open admissions goes on.
        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"/api/v1/admin/tenants/{tenant.TenantId}/subscription/modules/Inpatient/remove", new { reason = "Not renewed" }, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/inpatient/room-types", new CreateRoomTypeRequest($"L{Suffix()}", "Late"), Json),
            HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            Direct(setup.Beds[2], third.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency), Json), HttpStatusCode.Forbidden, "SUBSCRIPTION_INACTIVE");
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync($"/api/v1/inpatient/bed-board?branchId={tenant.CenterId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{urgent.Id}/deposits", new RecordDepositRequest(300m, DepositMethod.Cash), Json)).StatusCode);
        var ama = await tenant.Nurse.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{urgent.Id}/discharge", new DischargePatientRequest(DischargeType: DischargeType.AgainstMedicalAdvice), Json);
        Assert.Equal(HttpStatusCode.OK, ama.StatusCode);
        Assert.True((await ama.Content.ReadFromJsonAsync<AdmissionResponse>(Json))!.SummaryPending);

        // A tenant that never subscribed is refused everywhere.
        var plain = await s.ProvisionTenantAsync();
        await ScenarioHelper.AssertErrorAsync(await plain.Reception.Client.GetAsync($"/api/v1/inpatient/bed-board?branchId={plain.CenterId}"), HttpStatusCode.Forbidden, "MODULE_NOT_ENABLED");
    }

    [Fact]
    public async Task AdmissionRequests_FromABookingOfTheTenant_AndGuardiansSeeOnlyAMinorsStatus()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var other = await s.ProvisionTenantAsync(WithInpatient);
        var setup = await SetUpWardAsync(tenant, beds: 3);
        var patient = await s.RegisterPatientAsync();
        var stranger = await s.RegisterPatientAsync();

        var me = await tenant.Reception.Client.GetFromJsonAsync<ProfileEndpoints.CurrentUserProfileResponse>("/api/v1/core/me", Json);
        Assert.Contains(me!.Modules!, m => m.Name == ModuleNames.Inpatient && m.Access == nameof(ModuleAccess.Enabled));

        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        var fromBooking = new CreateAdmissionRequestRequest(patient.PatientId, tenant.CenterId, tenant.Doctor.UserId, AdmissionType.Elective,
            SourceBookingId: booking.Id, ClinicalReason: "Community-acquired pneumonia, needs IV antibiotics", ProvisionalDiagnosisCode: "J18.9");

        // Not checked in yet; then other doctors, the desk with a clinical reason, another patient or tenant are refused.
        await ScenarioHelper.AssertErrorAsync(await tenant.Doctor.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests", fromBooking, Json), HttpStatusCode.Conflict, "ADMISSION_SOURCE_INVALID");
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests", fromBooking, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests", fromBooking, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests", fromBooking, Json)).StatusCode);
        // Since task 26 (M-01) a patient without a file or booking at the tenant reads as not found before the source check.
        await ScenarioHelper.AssertErrorAsync(await tenant.Doctor.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests", fromBooking with { PatientId = stranger.PatientId }, Json),
            HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        await s.OpenFileAsync(tenant.TenantId, stranger.PatientId);
        await ScenarioHelper.AssertErrorAsync(await tenant.Doctor.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests", fromBooking with { PatientId = stranger.PatientId }, Json),
            HttpStatusCode.Conflict, "ADMISSION_SOURCE_INVALID");
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests",
            fromBooking with { BranchId = other.CenterId, AttendingDoctorUserId = other.Doctor.UserId, ClinicalReason = null, ProvisionalDiagnosisCode = null }, Json),
            HttpStatusCode.NotFound, "PATIENT_NOT_FOUND");
        await s.OpenFileAsync(other.TenantId, patient.PatientId);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests",
            fromBooking with { BranchId = other.CenterId, AttendingDoctorUserId = other.Doctor.UserId, ClinicalReason = null, ProvisionalDiagnosisCode = null }, Json),
            HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");

        var created = await tenant.Doctor.Client.PostAsJsonAsync("/api/v1/inpatient/admission-requests", fromBooking, Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var request = (await created.Content.ReadFromJsonAsync<AdmissionRequestResponse>(Json))!;
        Assert.Equal(nameof(AdmissionRequestStatus.Pending), request.Status);
        Assert.NotNull((await tenant.Nurse.Client.GetFromJsonAsync<AdmissionRequestResponse>($"/api/v1/inpatient/admission-requests/{request.Id}", Json))!.ClinicalReason);
        Assert.NotNull((await tenant.Doctor.Client.GetFromJsonAsync<AdmissionRequestResponse>($"/api/v1/inpatient/admission-requests/{request.Id}", Json))!.ClinicalReason);
        // Task 26 (M-03): a doctor of the tenant who does not treat the patient does not read the clinical reason.
        Assert.Null((await tenant.SecondDoctor.Client.GetFromJsonAsync<AdmissionRequestResponse>($"/api/v1/inpatient/admission-requests/{request.Id}", Json))!.ClinicalReason);
        Assert.Null((await tenant.Reception.Client.GetFromJsonAsync<AdmissionRequestResponse>($"/api/v1/inpatient/admission-requests/{request.Id}", Json))!.ClinicalReason);
        var list = await tenant.Doctor.Client.GetFromJsonAsync<PagedResult<AdmissionRequestResponse>>("/api/v1/inpatient/admission-requests?pageSize=50", Json);
        Assert.All(list!.Items, r => Assert.Null(r.ClinicalReason));
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.GetAsync($"/api/v1/inpatient/admission-requests/{request.Id}"), HttpStatusCode.NotFound, "ADMISSION_REQUEST_NOT_FOUND");

        var admitted = await AdmitAsync(tenant.Reception.Client, new AdmitPatientRequest(setup.Beds[0], AdmissionRequestId: request.Id));
        Assert.Equal(request.Id, admitted.AdmissionRequestId);
        Assert.Equal(nameof(AdmissionType.Elective), admitted.AdmissionType);
        Assert.Equal(nameof(AdmissionRequestStatus.Admitted), (await tenant.Reception.Client.GetFromJsonAsync<AdmissionRequestResponse>($"/api/v1/inpatient/admission-requests/{request.Id}", Json))!.Status);

        // A consulting doctor becomes the attending one; the former attending doctor then has no say.
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admitted.Id}/care-team",
            new AddCareTeamMemberRequest(tenant.SecondDoctor.UserId, CareTeamRole.Consulting), Json)).StatusCode);
        Assert.NotNull((await tenant.SecondDoctor.Client.GetFromJsonAsync<AdmissionRequestResponse>($"/api/v1/inpatient/admission-requests/{request.Id}", Json))!.ClinicalReason);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PutAsJsonAsync($"/api/v1/inpatient/admissions/{admitted.Id}/attending-doctor",
            new ChangeAttendingDoctorRequest(other.Doctor.UserId), Json), HttpStatusCode.NotFound, "DOCTOR_NOT_FOUND");
        var changed = await tenant.Reception.Client.PutAsJsonAsync($"/api/v1/inpatient/admissions/{admitted.Id}/attending-doctor",
            new ChangeAttendingDoctorRequest(tenant.SecondDoctor.UserId, "Shift change"), Json);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var changedTeam = (await changed.Content.ReadFromJsonAsync<AdmissionResponse>(Json))!;
        Assert.Equal(tenant.SecondDoctor.UserId, changedTeam.AttendingDoctorUserId);
        Assert.Equal(nameof(CareTeamRole.Attending), Assert.Single(changedTeam.CareTeam).Role);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.PutAsJsonAsync($"/api/v1/inpatient/admissions/{admitted.Id}/attending-doctor",
            new ChangeAttendingDoctorRequest(tenant.Doctor.UserId), Json)).StatusCode);

        // Guardians: a minor's open admission is visible as status only; an adult relative's open admission is not.
        var guardian = await s.RegisterPatientAsync();
        var minor = await s.RegisterPatientAsync(tenant.TenantId);
        var adult = await s.RegisterPatientAsync(tenant.TenantId);
        var formerGuardian = await s.RegisterPatientAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var minorBirth = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-8);
            await core.Patients.Where(p => p.Id == minor.PatientId).ExecuteUpdateAsync(x => x.SetProperty(p => p.DateOfBirth, minorBirth));
            core.PatientGuardianships.Add(PatientGuardianship.LinkAtDesk(null, guardian.PatientId, minor.PatientId, GuardianRelationship.Parent, tenant.Reception.UserId, tenant.TenantId, DateTimeOffset.UtcNow));
            core.PatientGuardianships.Add(PatientGuardianship.LinkAtDesk(null, guardian.PatientId, adult.PatientId, GuardianRelationship.LegalGuardian, tenant.Reception.UserId, tenant.TenantId, DateTimeOffset.UtcNow));
            var ended = PatientGuardianship.LinkAtDesk(null, formerGuardian.PatientId, minor.PatientId, GuardianRelationship.LegalGuardian, tenant.Reception.UserId, tenant.TenantId, DateTimeOffset.UtcNow);
            ended.End(tenant.Reception.UserId, "Moved", DateTimeOffset.UtcNow);
            core.PatientGuardianships.Add(ended);
            await core.SaveChangesAsync();
        }

        await AdmitAsync(tenant.Reception.Client, Direct(setup.Beds[1], minor.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency));
        await AdmitAsync(tenant.Reception.Client, Direct(setup.Beds[2], adult.PatientId, tenant.Doctor.UserId, AdmissionType.Emergency));

        var minorView = await guardian.Client.GetFromJsonAsync<List<PatientAdmissionResponse>>($"/api/v1/inpatient/patients/me/admissions?dependentPatientId={minor.PatientId}", Json);
        var minorRow = Assert.Single(minorView!);
        Assert.True(minorRow.StatusOnly);
        Assert.Equal(nameof(AdmissionStatus.Admitted), minorRow.Status);
        Assert.NotNull(minorRow.WardName);
        Assert.Null(minorRow.AdmissionNumber);
        Assert.Null(minorRow.DischargeSummary);
        Assert.Empty((await guardian.Client.GetFromJsonAsync<List<PatientAdmissionResponse>>($"/api/v1/inpatient/patients/me/admissions?dependentPatientId={adult.PatientId}", Json))!);
        await ScenarioHelper.AssertErrorAsync(await formerGuardian.Client.GetAsync($"/api/v1/inpatient/patients/me/admissions?dependentPatientId={minor.PatientId}"), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.GetAsync($"/api/v1/inpatient/patients/me/admissions?dependentPatientId={minor.PatientId}"), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
        Assert.Empty((await stranger.Client.GetFromJsonAsync<List<PatientAdmissionResponse>>("/api/v1/inpatient/patients/me/admissions", Json))!);

        using var check = _factory.Services.CreateScope();
        var coreDb = check.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await coreDb.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.ReadDependentRecord && a.EntityId == minor.PatientId.ToString()));
        Assert.False(await coreDb.Notifications.AnyAsync(n => n.RecipientUserId == guardian.UserId && n.Type.StartsWith("PATIENT_")));
    }

    private sealed record WardSetup(Guid WardId, RoomTypeResponse RoomType, List<Guid> Beds);

    private static async Task<WardSetup> SetUpWardAsync(TenantScenario tenant, int beds, GenderPolicy policy = GenderPolicy.Mixed, RoomTypeResponse? roomType = null, decimal? depositAmount = null)
    {
        var admin = tenant.TenantAdmin.Client;
        if (roomType is null)
        {
            var typeResponse = await admin.PostAsJsonAsync("/api/v1/inpatient/room-types", new CreateRoomTypeRequest($"WARD{Suffix()}", "Ward bed", depositAmount), Json);
            Assert.Equal(HttpStatusCode.Created, typeResponse.StatusCode);
            roomType = (await typeResponse.Content.ReadFromJsonAsync<RoomTypeResponse>(Json))!;
        }

        var wardResponse = await admin.PostAsJsonAsync("/api/v1/inpatient/wards", new CreateWardRequest(tenant.CenterId, $"W{Suffix()}", "Medical ward", WardType.Medical, policy), Json);
        Assert.Equal(HttpStatusCode.Created, wardResponse.StatusCode);
        var ward = (await wardResponse.Content.ReadFromJsonAsync<WardResponse>(Json))!;
        var roomResponse = await admin.PostAsJsonAsync($"/api/v1/inpatient/wards/{ward.Id}/rooms", new CreateRoomRequest("R1", roomType.Id), Json);
        Assert.Equal(HttpStatusCode.Created, roomResponse.StatusCode);
        var room = (await roomResponse.Content.ReadFromJsonAsync<RoomResponse>(Json))!;

        var ids = new List<Guid>();
        for (var i = 0; i < beds; i++)
        {
            var bedResponse = await admin.PostAsJsonAsync($"/api/v1/inpatient/rooms/{room.Id}/beds", new CreateBedRequest($"B{i + 1}"), Json);
            Assert.Equal(HttpStatusCode.Created, bedResponse.StatusCode);
            ids.Add((await bedResponse.Content.ReadFromJsonAsync<BedResponse>(Json))!.Id);
        }

        return new WardSetup(ward.Id, roomType, ids);
    }

    private static async Task PriceStayAsync(TenantScenario tenant, string roomTypeCode, decimal price)
    {
        var admin = tenant.TenantAdmin.Client;
        var service = await admin.PostAsJsonAsync("/api/v1/billing/services", new { serviceType = ChargeableServiceTypes.InpatientStay, code = roomTypeCode, name = "Ward bed per day", unit = "PerDay" }, Json);
        Assert.Equal(HttpStatusCode.Created, service.StatusCode);
        var serviceId = (await service.Content.ReadFromJsonAsync<BillableServiceResponse>(Json))!.Id;
        var list = await admin.PostAsJsonAsync("/api/v1/billing/price-lists", new { name = "Self-pay", kind = "SelfPay", isDefault = true }, Json);
        Assert.Equal(HttpStatusCode.Created, list.StatusCode);
        var listId = (await list.Content.ReadFromJsonAsync<PriceListResponse>(Json))!.Id;
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/billing/price-lists/{listId}/items/{serviceId}", new { unitPrice = price }, Json)).StatusCode);
    }

    private static AdmitPatientRequest Direct(Guid bedId, Guid patientId, Guid doctorId, AdmissionType type)
        => new(bedId, PatientId: patientId, AttendingDoctorUserId: doctorId, AdmissionType: type);

    private static async Task<AdmissionResponse> AdmitAsync(HttpClient client, AdmitPatientRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/v1/inpatient/admissions", request, Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<AdmissionResponse>(raw, Json)!;
    }

    private static async Task<DepositResponse> DepositAsync(HttpClient client, Guid admissionId, decimal amount)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/deposits", new RecordDepositRequest(amount, DepositMethod.Cash), Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<DepositResponse>(raw, Json)!;
    }

    private async Task<ChargeItem> WaitForStayItemAsync(Guid admissionId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            var item = await db.ChargeItems.AsNoTracking().FirstOrDefaultAsync(c => c.EncounterId == admissionId && c.ServiceType == ChargeableServiceTypes.InpatientStay);
            if (item is not null)
                return item;
            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException("No stay charge item reached the charge items store.");
    }

    private async Task WaitForEntriesAsync(Guid admissionId, int count)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            if (await db.PatientAccountEntries.CountAsync(e => e.EncounterId == admissionId) >= count)
                return;
            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException("The deposits did not reach the patient account.");
    }

    private static string Suffix() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
}
