using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Endpoints;
using Erp.Modules.Accounting.Entities;
using Erp.Modules.Accounting.Handlers;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Reporting;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Sync;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class PriceListsAndChargesTests
{
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly ErpTestWebApplicationFactory _factory;

    public PriceListsAndChargesTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PriceLists_AreManagedByTheTenantAdmin_KeepHistory_AreAudited_AndStayInsideTheTenant()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var admin = tenant.TenantAdmin.Client;

        var exam = await CreateServiceAsync(admin, ChargeableServiceTypes.OutpatientExamination, $"exam-{Suffix()}", BillingUnit.PerVisit);
        Assert.Equal(exam.Code, exam.Code.ToUpperInvariant());
        var list = await CreateListAsync(admin, "Self-pay 2027", PriceListKind.SelfPay, isDefault: true);
        Assert.True(list.IsDefault);
        Assert.Equal("EGP", list.Currency);

        var first = await SetPriceAsync(admin, list.Id, exam.Id, 150m);
        var beforeChange = DateTimeOffset.UtcNow;
        await Task.Delay(20);
        var second = await SetPriceAsync(admin, list.Id, exam.Id, 180m, "Yearly update");
        Assert.NotEqual(first.Id, second.Id);

        // Setting the current price again changes nothing.
        var same = await SetPriceAsync(admin, list.Id, exam.Id, 180m);
        Assert.Equal(second.Id, same.Id);

        var history = await admin.GetFromJsonAsync<List<PriceListItemResponse>>($"/api/v1/billing/price-lists/{list.Id}/history?serviceId={exam.Id}", Json);
        Assert.Equal(2, history!.Count);
        Assert.Equal(180m, history[0].UnitPrice);
        Assert.Null(history[0].ValidToUtc);
        Assert.Equal(150m, history[1].UnitPrice);
        Assert.NotNull(history[1].ValidToUtc);

        var now = await admin.GetFromJsonAsync<PriceListDetailResponse>($"/api/v1/billing/price-lists/{list.Id}", Json);
        Assert.Equal(180m, Assert.Single(now!.Items).UnitPrice);
        var then = await admin.GetFromJsonAsync<PriceListDetailResponse>($"/api/v1/billing/price-lists/{list.Id}?at={Uri.EscapeDataString(beforeChange.ToString("O"))}", Json);
        Assert.Equal(150m, Assert.Single(then!.Items).UnitPrice);

        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var changes = await core.AuditLogs.AsNoTracking()
                .Where(a => a.TenantId == tenant.TenantId && a.ActionType == AuditActionType.ChangePrice)
                .ToListAsync();
            Assert.Equal(2, changes.Count);
            Assert.Contains(changes, a => a.OldValuesJson!.Contains("150") && a.NewValuesJson!.Contains("180") && a.Reason == "Yearly update");
            Assert.True(await core.AuditLogs.AnyAsync(a => a.TenantId == tenant.TenantId && a.ActionType == AuditActionType.CreatePriceList));
            Assert.True(await core.AuditLogs.AnyAsync(a => a.TenantId == tenant.TenantId && a.ActionType == AuditActionType.CreateBillableService));
        }

        // Codes are unique per tenant; a negative price is refused; the default list cannot be archived.
        await ScenarioHelper.AssertErrorAsync(await admin.PostAsJsonAsync("/api/v1/billing/services",
            new CreateBillableServiceRequest(ChargeableServiceTypes.OutpatientExamination, exam.Code.ToLowerInvariant(), "Again", BillingUnit.PerVisit), Json), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
        await ScenarioHelper.AssertErrorAsync(await admin.PutAsJsonAsync($"/api/v1/billing/price-lists/{list.Id}/items/{exam.Id}", new SetPriceRequest(-1m), Json), HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        await ScenarioHelper.AssertErrorAsync(await admin.PostAsJsonAsync($"/api/v1/billing/price-lists/{list.Id}/archive", new ArchivePriceListRequest("Old"), Json), HttpStatusCode.Conflict, "PRICE_LIST_IN_USE");
        await ScenarioHelper.AssertErrorAsync(await admin.PostAsJsonAsync("/api/v1/billing/services",
            new CreateBillableServiceRequest(ChargeableServiceTypes.InpatientStay, $"ward-{Suffix()}", "Ward bed", BillingUnit.PerDay, DoctorUserId: tenant.Doctor.UserId), Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        // A new default replaces the old one, which can then be archived.
        var next = await CreateListAsync(admin, "Self-pay 2028", PriceListKind.SelfPay, isDefault: true);
        var lists = await admin.GetFromJsonAsync<PagedResult<PriceListResponse>>("/api/v1/billing/price-lists?pageSize=50", Json);
        Assert.Single(lists!.Items, l => l.IsDefault);
        Assert.Equal(next.Id, lists.Items.Single(l => l.IsDefault).Id);
        var archived = await admin.PostAsJsonAsync($"/api/v1/billing/price-lists/{list.Id}/archive", new ArchivePriceListRequest("Replaced by 2028"), Json);
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await admin.PutAsJsonAsync($"/api/v1/billing/price-lists/{list.Id}/items/{exam.Id}", new SetPriceRequest(10m), Json), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        // Roles: staff read, only the TenantAdmin writes, SuperAdmin and patients have no access, other tenants see nothing.
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.GetAsync("/api/v1/billing/services")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.GetAsync($"/api/v1/billing/price-lists/{next.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/billing/services",
            new CreateBillableServiceRequest(ChargeableServiceTypes.Consumable, $"c-{Suffix()}", "Gauze", BillingUnit.PerUnit), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PutAsJsonAsync($"/api/v1/billing/price-lists/{next.Id}/items/{exam.Id}", new SetPriceRequest(1m), Json)).StatusCode);
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await superAdmin.GetAsync("/api/v1/billing/services")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await superAdmin.PutAsJsonAsync($"/api/v1/billing/price-lists/{next.Id}/items/{exam.Id}", new SetPriceRequest(1m), Json)).StatusCode);
        var patient = await s.RegisterPatientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync("/api/v1/billing/price-lists")).StatusCode);

        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.GetAsync($"/api/v1/billing/price-lists/{next.Id}"), HttpStatusCode.NotFound, "PRICE_LIST_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PutAsJsonAsync($"/api/v1/billing/price-lists/{next.Id}/items/{exam.Id}", new SetPriceRequest(1m), Json), HttpStatusCode.NotFound, "PRICE_LIST_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PutAsJsonAsync($"/api/v1/billing/services/{exam.Id}", new UpdateBillableServiceRequest("Mine", BillingUnit.PerVisit, true), Json), HttpStatusCode.NotFound, "BILLABLE_SERVICE_NOT_FOUND");
        var foreign = await other.TenantAdmin.Client.GetFromJsonAsync<PagedResult<BillableServiceResponse>>("/api/v1/billing/services?pageSize=100", Json);
        Assert.DoesNotContain(foreign!.Items, x => x.Id == exam.Id);
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PostAsJsonAsync("/api/v1/billing/price-lists",
            new CreatePriceListRequest("Foreign branch", PriceListKind.SelfPay, BranchId: tenant.CenterId), Json), HttpStatusCode.NotFound, "BRANCH_NOT_FOUND");
    }

    [Fact]
    public async Task PriceQuote_PrefersThePayerList_ThenTheBranchList_ThenTheMostSpecificItem()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var admin = tenant.TenantAdmin.Client;

        var generic = await CreateServiceAsync(admin, ChargeableServiceTypes.OutpatientExamination, $"exam-{Suffix()}", BillingUnit.PerVisit);
        var doctorExam = await CreateServiceAsync(admin, ChargeableServiceTypes.OutpatientExamination, $"exam-dr-{Suffix()}", BillingUnit.PerVisit, doctorUserId: tenant.Doctor.UserId);
        var stay = await CreateServiceAsync(admin, ChargeableServiceTypes.InpatientStay, $"private-{Suffix()}", BillingUnit.PerDay);

        var tenantList = await CreateListAsync(admin, "Tenant", PriceListKind.SelfPay, isDefault: true);
        await SetPriceAsync(admin, tenantList.Id, generic.Id, 100m);
        await SetPriceAsync(admin, tenantList.Id, doctorExam.Id, 250m);
        await SetPriceAsync(admin, tenantList.Id, stay.Id, 900m);

        var examQuote = $"/api/v1/billing/price-quote?serviceType={ChargeableServiceTypes.OutpatientExamination}&branchId={tenant.CenterId}";
        Assert.Equal(250m, (await QuoteAsync(admin, $"{examQuote}&doctorUserId={tenant.Doctor.UserId}")).UnitPrice);
        Assert.Equal(100m, (await QuoteAsync(admin, $"{examQuote}&doctorUserId={tenant.SecondDoctor.UserId}")).UnitPrice);
        var stayQuote = await QuoteAsync(tenant.Nurse.Client, $"/api/v1/billing/price-quote?serviceType={ChargeableServiceTypes.InpatientStay}&code={stay.Code.ToLowerInvariant()}");
        Assert.Equal(900m, stayQuote.UnitPrice);
        Assert.Equal("PerDay", stayQuote.Unit);

        // A branch list wins over the tenant-wide list, even with a less specific item.
        var branchList = await CreateListAsync(admin, "Branch", PriceListKind.SelfPay, isDefault: true, branchId: tenant.CenterId);
        await SetPriceAsync(admin, branchList.Id, generic.Id, 120m);
        Assert.Equal(120m, (await QuoteAsync(admin, $"{examQuote}&doctorUserId={tenant.Doctor.UserId}")).UnitPrice);
        Assert.Equal(900m, (await QuoteAsync(admin, $"/api/v1/billing/price-quote?serviceType={ChargeableServiceTypes.InpatientStay}&code={stay.Code}&branchId={tenant.CenterId}")).UnitPrice);

        // The payer's list wins when the payer is named.
        var payerRes = await admin.PostAsJsonAsync("/api/v1/billing/payers", new CreatePayerRequest("Misr Insurance", PayerType.Insurance), Json);
        Assert.Equal(HttpStatusCode.Created, payerRes.StatusCode);
        var payer = (await payerRes.Content.ReadFromJsonAsync<PayerResponse>(Json))!;
        var payerList = await CreateListAsync(admin, "Misr Insurance", PriceListKind.Payer, isDefault: true, payerId: payer.Id);
        await SetPriceAsync(admin, payerList.Id, stay.Id, 700m);
        var insured = await QuoteAsync(admin, $"/api/v1/billing/price-quote?serviceType={ChargeableServiceTypes.InpatientStay}&code={stay.Code}&payerId={payer.Id}");
        Assert.Equal(700m, insured.UnitPrice);
        Assert.True(insured.IsPayerPrice);
        Assert.Equal(900m, (await QuoteAsync(admin, $"/api/v1/billing/price-quote?serviceType={ChargeableServiceTypes.InpatientStay}&code={stay.Code}")).UnitPrice);

        await ScenarioHelper.AssertErrorAsync(await admin.GetAsync($"/api/v1/billing/price-quote?serviceType={ChargeableServiceTypes.Consumable}&code=NONE"), HttpStatusCode.NotFound, "PRICE_NOT_SET");
        await ScenarioHelper.AssertErrorAsync(await admin.GetAsync($"/api/v1/billing/price-quote?serviceType={ChargeableServiceTypes.InpatientStay}&payerId={Guid.NewGuid()}"), HttpStatusCode.NotFound, "PAYER_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await admin.GetAsync("/api/v1/billing/price-quote?serviceType=Massage"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await admin.PostAsJsonAsync("/api/v1/billing/price-lists",
            new CreatePriceListRequest("Unknown payer", PriceListKind.Payer, PayerId: Guid.NewGuid()), Json), HttpStatusCode.NotFound, "PAYER_NOT_FOUND");
    }

    [Fact]
    public async Task OutpatientFees_ComeFromThePriceList_AndEveryBookingBecomesAVersion2ChargeItem()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var admin = tenant.TenantAdmin.Client;
        var patient = await s.RegisterPatientAsync();
        var otherPatient = await s.RegisterPatientAsync();

        // No fee and no price: the slot is refused.
        var start = ScenarioHelper.FutureStart();
        await ScenarioHelper.AssertErrorAsync(await admin.PostAsJsonAsync("/api/v1/hospital-bookings/schedules/slots",
            SlotRequest(tenant, start, null), Json), HttpStatusCode.Conflict, "PRICE_NOT_SET");

        // Unscheduled walk-in without a fee and without a price is still seen, recorded as Unpriced at 0.
        // The day before: a confirmed booking with the same doctor that day would stop the patient's online booking below
        // (one slot per doctor per day, task 26).
        var unpriced = await WalkInAsync(tenant, patient.PatientId, start.AddDays(-1), fee: null);
        Assert.Equal(0m, unpriced.PaidAmount);

        var exam = await CreateServiceAsync(admin, ChargeableServiceTypes.OutpatientExamination, $"exam-{Suffix()}", BillingUnit.PerVisit, departmentId: tenant.DepartmentId);
        var list = await CreateListAsync(admin, "Self-pay", PriceListKind.SelfPay, isDefault: true);
        await SetPriceAsync(admin, list.Id, exam.Id, 200m);

        var slotRes = await admin.PostAsJsonAsync("/api/v1/hospital-bookings/schedules/slots", SlotRequest(tenant, start, null), Json);
        Assert.Equal(HttpStatusCode.Created, slotRes.StatusCode);
        var slots = (await slotRes.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(Json))!;
        Assert.All(slots, sl => Assert.Equal(200m, sl.ConsultationFee));

        // A later price change never alters a published slot.
        await SetPriceAsync(admin, list.Id, exam.Id, 260m);
        var online = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        Assert.Equal(200m, online.PaidAmount);

        var listed = await WalkInAsync(tenant, patient.PatientId, start.AddHours(-2), fee: null);
        Assert.Equal(260m, listed.PaidAmount);
        var overridden = await WalkInAsync(tenant, patient.PatientId, start.AddHours(-1), fee: 50m);
        var slotOverride = await WalkInOnSlotAsync(tenant, otherPatient.PatientId, slots[1].Id, fee: 90m);

        var onlineItem = await WaitForChargeAsync(online.Id);
        Assert.Equal(2, onlineItem.ContractVersion);
        Assert.Equal(EncounterTypes.Outpatient, onlineItem.EncounterType);
        Assert.Equal(online.Id, onlineItem.EncounterId);
        Assert.Equal(ChargePriceSources.PriceList, onlineItem.PriceSource);
        Assert.Equal(exam.Code, onlineItem.ServiceCode);
        Assert.Equal(200m, onlineItem.Amount);
        Assert.Equal(ServiceUnitTypes.Department, onlineItem.ServiceUnitType);
        Assert.Equal(tenant.DepartmentId, onlineItem.ServiceUnitId);
        Assert.Equal(ChargeSettlementStatuses.PaidAtPointOfService, onlineItem.SettlementStatus);

        Assert.Equal(ChargePriceSources.Unpriced, (await WaitForChargeAsync(unpriced.Id)).PriceSource);
        var listedItem = await WaitForChargeAsync(listed.Id);
        Assert.Equal(ChargePriceSources.PriceList, listedItem.PriceSource);
        Assert.NotNull(listedItem.PriceListItemId);
        var overrideItem = await WaitForChargeAsync(overridden.Id);
        Assert.Equal(ChargePriceSources.Override, overrideItem.PriceSource);
        Assert.Equal(260m, overrideItem.ListUnitPrice);
        Assert.Equal(50m, overrideItem.UnitPrice);
        var slotOverrideItem = await WaitForChargeAsync(slotOverride.Id);
        Assert.Equal(ChargePriceSources.Override, slotOverrideItem.PriceSource);
        Assert.Equal(200m, slotOverrideItem.ListUnitPrice);

        // Running bill: the desk and the TenantAdmin of the tenant, and the patient's own app; nobody else.
        var bill = await tenant.Reception.Client.GetFromJsonAsync<RunningBillResponse>($"/api/v1/billing/running-bills/Outpatient/{listed.Id}", Json);
        Assert.Equal(260m, bill!.ChargesTotal);
        Assert.Equal(260m, bill.PaidAtPointOfServiceTotal);
        Assert.Equal(0m, bill.Balance);
        Assert.Equal(ChargeableServiceTypes.OutpatientExamination, Assert.Single(bill.Groups).ServiceType);
        Assert.Equal(exam.Code, Assert.Single(bill.Groups[0].Lines!).ServiceCode);
        Assert.Equal(1, (await admin.GetFromJsonAsync<RunningBillResponse>($"/api/v1/billing/running-bills/Outpatient/{unpriced.Id}", Json))!.UnpricedCount);

        var mine = await patient.Client.GetFromJsonAsync<RunningBillResponse>($"/api/v1/billing/me/running-bills/Outpatient/{listed.Id}", Json);
        Assert.Equal(260m, mine!.ChargesTotal);
        await ScenarioHelper.AssertErrorAsync(await otherPatient.Client.GetAsync($"/api/v1/billing/me/running-bills/Outpatient/{listed.Id}"), HttpStatusCode.NotFound, "ENCOUNTER_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.GetAsync($"/api/v1/billing/running-bills/Outpatient/{listed.Id}"), HttpStatusCode.NotFound, "ENCOUNTER_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.GetAsync($"/api/v1/billing/running-bills/Outpatient/{listed.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await s.LoginAsync("superadmin@erp.local")).GetAsync($"/api/v1/billing/running-bills/Outpatient/{listed.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync($"/api/v1/billing/running-bills/Outpatient/{listed.Id}")).StatusCode);

        var charges = await tenant.Reception.Client.GetFromJsonAsync<PagedResult<ChargeLineResponse>>($"/api/v1/billing/patients/{patient.PatientId}/charges?pageSize=50", Json);
        Assert.Equal(4, charges!.TotalCount);
        var foreignCharges = await other.TenantAdmin.Client.GetFromJsonAsync<PagedResult<ChargeLineResponse>>($"/api/v1/billing/patients/{patient.PatientId}/charges", Json);
        Assert.Equal(0, foreignCharges!.TotalCount);

        // billing.charges report (TenantAdmin, accrual basis).
        var report = await admin.PostAsJsonAsync("/api/v1/reports/billing.charges/run",
            new ReportEndpoints.RunReportRequest(From: DateTimeOffset.UtcNow.AddDays(-1), To: DateTimeOffset.UtcNow.AddDays(1), GroupBy: ["priceSource"]), Json);
        var raw = await report.Content.ReadAsStringAsync();
        Assert.True(report.StatusCode == HttpStatusCode.OK, raw);
        var run = (await report.Content.ReadFromJsonAsync<ReportRunResponse>(Json))!;
        var charged = run.Measures.ToList().FindIndex(m => m.Key == "charges");
        Assert.Equal(5m, run.Totals[charged]);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/reports/billing.charges/run",
            new ReportEndpoints.RunReportRequest(From: DateTimeOffset.UtcNow.AddDays(-1), To: DateTimeOffset.UtcNow.AddDays(1)), Json)).StatusCode);
    }

    [Fact]
    public async Task RefundedBookings_VoidTheirChargeItem_AtTheDeskAndThroughTheGateway_AndLateCancellationsKeepIt()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var start = ScenarioHelper.FutureStart();

        // TenantAdmin cancels a cash walk-in: refunded at the desk at once.
        var direct = await WalkInAsync(tenant, patient.PatientId, start.AddHours(-3), fee: 100m);
        await WaitForChargeAsync(direct.Id);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{direct.Id}/cancel", new CancelBookingRequest("Doctor unavailable"), Json)).StatusCode);
        var directItem = await WaitForChargeAsync(direct.Id, ChargeItemStatus.Voided);
        Assert.Equal(ChargeVoidReasons.Refunded, directItem.VoidReasonCode);

        // Reception cancels in AdminOnly mode: the refund waits, the item stays until the TenantAdmin hands the money back.
        var pending = await WalkInAsync(tenant, patient.PatientId, start.AddHours(-2), fee: 100m);
        await WaitForChargeAsync(pending.Id);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{pending.Id}/cancel", new CancelBookingRequest("Patient left"), Json)).StatusCode);
        Assert.Equal(ChargeItemStatus.Active, (await WaitForChargeAsync(pending.Id)).Status);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{pending.Id}/desk-refund", null)).StatusCode);
        await WaitForChargeAsync(pending.Id, ChargeItemStatus.Voided);

        // Online payment refunded through the gateway after the TenantAdmin approves it.
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2, start.AddDays(3));
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);
        Guid onlineBookingId;
        using (var scope = _factory.Services.CreateScope())
        {
            onlineBookingId = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Payments.AsNoTracking()
                .Where(p => p.Id == paymentId).Select(p => p.ReferenceEntityId).SingleAsync();
        }

        Assert.Equal(ChargeItemStatus.Active, (await WaitForChargeAsync(onlineBookingId)).Status);
        var approve = await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/tenant/payments/{paymentId}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Cancelled ahead of time", null), Json);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        await WaitForChargeAsync(onlineBookingId, ChargeItemStatus.Voided);

        var bill = await tenant.Reception.Client.GetFromJsonAsync<RunningBillResponse>($"/api/v1/billing/running-bills/Outpatient/{onlineBookingId}", Json);
        Assert.Equal(0m, bill!.ChargesTotal);
        Assert.Equal(1, bill.VoidedCount);
        Assert.Equal("Voided", Assert.Single(bill.Groups[0].Lines!).Status);

        using (var scope = _factory.Services.CreateScope())
        {
            var hospital = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            Assert.Equal(BookingPaymentStatus.Refunded, (await hospital.Bookings.AsNoTracking().SingleAsync(b => b.Id == onlineBookingId)).PaymentStatus);
        }

        // A patient cancelling less than 24 hours ahead gets no refund, so the paid item stays.
        var soon = new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime.Date, TimeSpan.Zero).AddHours(DateTimeOffset.UtcNow.Hour + 3);
        var soonSlots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1, soon);
        var late = await ScenarioHelper.BookOnlineAsync(patient.Client, soonSlots[0].Id);
        await WaitForChargeAsync(late.Id);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{late.Id}/cancel", new CancelBookingRequest("Cannot come"), Json)).StatusCode);
        await Task.Delay(300);
        Assert.Equal(ChargeItemStatus.Active, (await WaitForChargeAsync(late.Id)).Status);
    }

    [Fact]
    public async Task ChargeItemsStore_IsIdempotent_AcceptsVoidBeforeRender_AndReadsVersion1Messages()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();

        // Redelivery: the same event twice, and a second event for the same item id, store one item.
        var itemId = Guid.NewGuid();
        var rendered = Rendered(tenant, patient.PatientId, itemId, ChargeableServiceTypes.Consumable, 3m, 15m);
        await PublishAsync(rendered);
        await PublishAsync(rendered);
        await PublishAsync(rendered with { EventId = Guid.NewGuid(), Price = 999m });
        var stored = await WaitForChargeAsync(itemId);
        Assert.Equal(45m, stored.Amount);
        Assert.Equal(3m, stored.Quantity);

        // Void twice: one voided item, never a negative one; another tenant's void never touches it.
        var foreignVoid = new ChargeableServiceVoidedIntegrationEvent(itemId, ModuleNames.HospitalBookings, other.TenantId, ChargeVoidReasons.Corrected, null, DateTimeOffset.UtcNow);
        await PublishAsync(foreignVoid);
        Assert.Equal(ChargeItemStatus.Active, (await WaitForChargeAsync(itemId)).Status);
        var voided = new ChargeableServiceVoidedIntegrationEvent(itemId, ModuleNames.HospitalBookings, tenant.TenantId, ChargeVoidReasons.Corrected, tenant.Nurse.UserId, DateTimeOffset.UtcNow);
        await PublishAsync(voided);
        await PublishAsync(voided with { EventId = Guid.NewGuid() });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            var rows = await db.ChargeItems.AsNoTracking().Where(c => c.Id == itemId).ToListAsync();
            Assert.Equal(ChargeItemStatus.Voided, Assert.Single(rows).Status);
            Assert.True(rows[0].Amount > 0);
        }

        // Out of order: the void arrives first and is applied when the item arrives.
        var lateItemId = Guid.NewGuid();
        await PublishAsync(new ChargeableServiceVoidedIntegrationEvent(lateItemId, ModuleNames.HospitalBookings, tenant.TenantId, ChargeVoidReasons.Cancelled, null, DateTimeOffset.UtcNow));
        await PublishAsync(Rendered(tenant, patient.PatientId, lateItemId, ChargeableServiceTypes.Consumable, 1m, 20m));
        var late = await WaitForChargeAsync(lateItemId, ChargeItemStatus.Voided);
        Assert.Equal(ChargeVoidReasons.Cancelled, late.VoidReasonCode);

        // A version 1 message still in an outbox is stored with the version 1 defaults.
        var v1BookingId = Guid.NewGuid();
        var v1Payload = JsonSerializer.Serialize(new
        {
            EventId = Guid.NewGuid(),
            ServiceType = ChargeableServiceTypes.OutpatientExamination,
            SourceModule = ModuleNames.HospitalBookings,
            SourceEntityId = v1BookingId,
            PatientId = patient.PatientId,
            TenantId = tenant.TenantId,
            BranchId = tenant.CenterId,
            PerformedByUserId = tenant.Doctor.UserId,
            Price = 120m,
            Currency = "EGP",
            PaymentMethod = "Cash",
            RenderedAtUtc = DateTimeOffset.UtcNow
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var hospital = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            var type = typeof(ChargeableServiceRenderedIntegrationEvent);
            await hospital.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hospital_bookings.outbox_messages ("Id", "EventType", "Payload", "OccurredAtUtc", "Status", "Attempts", "NextAttemptAtUtc")
                VALUES ({Guid.NewGuid()}, {$"{type.FullName}, {type.Assembly.GetName().Name}"}, {v1Payload}::jsonb, {DateTimeOffset.UtcNow}, 'Pending', 0, {DateTimeOffset.UtcNow.AddSeconds(-1)})
                """);
        }

        var v1 = await WaitForChargeAsync(v1BookingId);
        Assert.Equal(1, v1.ContractVersion);
        Assert.Equal(EncounterTypes.Outpatient, v1.EncounterType);
        Assert.Equal(v1BookingId, v1.EncounterId);
        Assert.Equal(1m, v1.Quantity);
        Assert.Equal(120m, v1.UnitPrice);
        Assert.Null(v1.PriceSource);
        Assert.Equal(ChargeSettlementStatuses.PaidAtPointOfService, v1.SettlementStatus);
    }

    [Fact]
    public async Task RunningBill_ShowsProceduresAndMedicinesToTheDeskAsUnnamedSubtotals_AndNeverAnInpatientBillInTheApp()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var admissionId = Guid.NewGuid();

        await PublishAsync(Rendered(tenant, patient.PatientId, Guid.NewGuid(), ChargeableServiceTypes.InpatientStay, 2m, 500m, admissionId, "PRIVATE", "Private room"));
        await PublishAsync(Rendered(tenant, patient.PatientId, Guid.NewGuid(), ChargeableServiceTypes.InpatientProcedure, 1m, 800m, admissionId, "LP", "Lumbar puncture"));
        await PublishAsync(Rendered(tenant, patient.PatientId, Guid.NewGuid(), ChargeableServiceTypes.InpatientMedication, 3m, 40m, admissionId, "CEFTRIAXONE", "Ceftriaxone 1 g"));
        var last = Guid.NewGuid();
        await PublishAsync(Rendered(tenant, patient.PatientId, last, ChargeableServiceTypes.Consumable, 4m, 5m, admissionId, "GAUZE", "Gauze"));
        await WaitForChargeAsync(last);

        var raw = await tenant.Reception.Client.GetStringAsync($"/api/v1/billing/running-bills/Inpatient/{admissionId}");
        Assert.DoesNotContain("Lumbar", raw);
        Assert.DoesNotContain("Ceftriaxone", raw);
        Assert.Contains("Private room", raw);
        var bill = JsonSerializer.Deserialize<RunningBillResponse>(raw, Json)!;
        Assert.Equal(1000m + 800m + 120m + 20m, bill.ChargesTotal);
        Assert.Equal(bill.ChargesTotal, bill.OnAccountTotal);
        Assert.Equal(bill.ChargesTotal, bill.Balance);
        var procedures = bill.Groups.Single(g => g.ServiceType == ChargeableServiceTypes.InpatientProcedure);
        Assert.False(procedures.Itemized);
        Assert.Null(procedures.Lines);
        Assert.Equal(800m, procedures.Total);
        Assert.Equal(1, procedures.Count);
        Assert.True(bill.Groups.Single(g => g.ServiceType == ChargeableServiceTypes.InpatientStay).Itemized);

        var chargesResponse = await tenant.TenantAdmin.Client.GetAsync($"/api/v1/billing/patients/{patient.PatientId}/charges?pageSize=50");
        var charges = await chargesResponse.Content.ReadAsStringAsync();
        Assert.True(chargesResponse.StatusCode == HttpStatusCode.OK, charges);
        Assert.DoesNotContain("Lumbar", charges);
        Assert.Contains("\"totalCount\":4", charges);

        await ScenarioHelper.AssertErrorAsync(await patient.Client.GetAsync($"/api/v1/billing/me/running-bills/Inpatient/{admissionId}"), HttpStatusCode.NotFound, "ENCOUNTER_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.GetAsync($"/api/v1/billing/me/running-bills/Outpatient/{admissionId}?dependentPatientId={Guid.NewGuid()}"), HttpStatusCode.Forbidden, "DEPENDENT_NOT_LINKED");
    }

    [Fact]
    public async Task ConcurrentPriceEdits_OfOneList_Conflict_AndTheCurrentPriceStaysUnique()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var admin = tenant.TenantAdmin.Client;
        var service = await CreateServiceAsync(admin, ChargeableServiceTypes.Consumable, $"cons-{Suffix()}", BillingUnit.PerUnit);
        var list = await CreateListAsync(admin, "Self-pay", PriceListKind.SelfPay, isDefault: true);
        await SetPriceAsync(admin, list.Id, service.Id, 10m);

        using var scopeA = _factory.Services.CreateScope();
        using var scopeB = _factory.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<AccountingDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<AccountingDbContext>();

        async Task<(PriceList List, PriceListItem Next)> PrepareAsync(AccountingDbContext db, decimal price)
        {
            var l = await db.PriceLists.SingleAsync(x => x.Id == list.Id);
            var sv = await db.BillableServices.SingleAsync(x => x.Id == service.Id);
            var current = await db.PriceListItems.SingleAsync(i => i.PriceListId == list.Id && i.BillableServiceId == service.Id && i.ValidToUtc == null);
            var next = l.SetPrice(current, sv, price, tenant.TenantAdmin.UserId, null, DateTimeOffset.UtcNow)!;
            db.PriceListItems.Add(next);
            return (l, next);
        }

        await PrepareAsync(dbA, 11m);
        await PrepareAsync(dbB, 12m);
        await dbA.SaveChangesAsync();
        // The list's xmin token (or, failing that, the one-current-price index) refuses the second edit; the API answers 409.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => dbB.SaveChangesAsync());

        var detail = await admin.GetFromJsonAsync<PriceListDetailResponse>($"/api/v1/billing/price-lists/{list.Id}", Json);
        Assert.Equal(11m, Assert.Single(detail!.Items).UnitPrice);
    }

    [Fact]
    public async Task PriceFeeds_LetAnOfflineDeskPriceWalkIns()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var admin = tenant.TenantAdmin.Client;
        var exam = await CreateServiceAsync(admin, ChargeableServiceTypes.OutpatientExamination, $"exam-{Suffix()}", BillingUnit.PerVisit);
        var list = await CreateListAsync(admin, "Self-pay", PriceListKind.SelfPay, isDefault: true);
        await SetPriceAsync(admin, list.Id, exam.Id, 75m);
        await SetPriceAsync(admin, list.Id, exam.Id, 80m);

        var items = await tenant.Reception.Client.GetFromJsonAsync<SyncFeedResponse<PriceListItemSyncDto>>("/api/v1/billing/sync/price-list-items", Json);
        Assert.Equal(2, items!.Changes.Count);
        Assert.Contains(items.Changes, c => c.Data!.UnitPrice == 80m && c.Data.ValidToUtc is null);
        Assert.Contains(items.Changes, c => c.Data!.UnitPrice == 75m && c.Data.ValidToUtc is not null);

        var next = await tenant.Reception.Client.GetFromJsonAsync<SyncFeedResponse<PriceListItemSyncDto>>($"/api/v1/billing/sync/price-list-items?cursor={items.NextCursor}", Json);
        Assert.Empty(next!.Changes);

        var services = await tenant.Reception.Client.GetFromJsonAsync<SyncFeedResponse<BillableServiceSyncDto>>("/api/v1/billing/sync/billable-services", Json);
        Assert.Contains(services!.Changes, c => c.Id == exam.Id);
        var lists = await tenant.Doctor.Client.GetFromJsonAsync<SyncFeedResponse<PriceListSyncDto>>("/api/v1/billing/sync/price-lists", Json);
        Assert.Contains(lists!.Changes, c => c.Id == list.Id && c.Data!.IsDefault);

        var foreign = await other.Reception.Client.GetFromJsonAsync<SyncFeedResponse<PriceListItemSyncDto>>("/api/v1/billing/sync/price-list-items", Json);
        Assert.Empty(foreign!.Changes);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.GetAsync($"/api/v1/billing/sync/price-list-items?cursor={items.NextCursor}"), HttpStatusCode.BadRequest, "SYNC_CURSOR_INVALID");
        Assert.Equal(HttpStatusCode.Forbidden, (await (await s.LoginAsync("superadmin@erp.local")).GetAsync("/api/v1/billing/sync/price-list-items")).StatusCode);
    }

    private static string Suffix() => Guid.NewGuid().ToString("N")[..8];

    private static CreateScheduleSlotsRequest SlotRequest(TenantScenario tenant, DateTimeOffset start, decimal? fee)
        => new(tenant.CenterId, tenant.DepartmentId, tenant.Doctor.UserId, "Batch3 Doctor", "InternalMedicine", start, start.AddMinutes(60), fee, 30);

    private static async Task<BillableServiceResponse> CreateServiceAsync(HttpClient client, string type, string code, BillingUnit unit, Guid? doctorUserId = null, Guid? departmentId = null)
    {
        var res = await client.PostAsJsonAsync("/api/v1/billing/services", new CreateBillableServiceRequest(type, code, $"Service {code}", unit, DoctorUserId: doctorUserId, DepartmentId: departmentId), Json);
        Assert.True(res.StatusCode == HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<BillableServiceResponse>(Json))!;
    }

    private static async Task<PriceListResponse> CreateListAsync(HttpClient client, string name, PriceListKind kind, bool isDefault, Guid? branchId = null, Guid? payerId = null)
    {
        var res = await client.PostAsJsonAsync("/api/v1/billing/price-lists", new CreatePriceListRequest(name, kind, payerId, branchId, isDefault), Json);
        Assert.True(res.StatusCode == HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<PriceListResponse>(Json))!;
    }

    private static async Task<PriceListItemResponse> SetPriceAsync(HttpClient client, Guid listId, Guid serviceId, decimal price, string? reason = null)
    {
        var res = await client.PutAsJsonAsync($"/api/v1/billing/price-lists/{listId}/items/{serviceId}", new SetPriceRequest(price, reason), Json);
        Assert.True(res.StatusCode == HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<PriceListItemResponse>(Json))!;
    }

    private static async Task<PriceQuote> QuoteAsync(HttpClient client, string url)
    {
        var res = await client.GetAsync(url);
        Assert.True(res.StatusCode == HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<PriceQuote>(Json))!;
    }

    private static async Task<BookingResponse> WalkInAsync(TenantScenario tenant, Guid patientId, DateTimeOffset start, decimal? fee)
    {
        var res = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, null, tenant.CenterId, tenant.DepartmentId, tenant.Doctor.UserId,
                ScheduledStartUtc: start, ScheduledEndUtc: start.AddMinutes(20), Fee: fee), Json);
        Assert.True(res.StatusCode == HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
    }

    private static async Task<BookingResponse> WalkInOnSlotAsync(TenantScenario tenant, Guid patientId, Guid slotId, decimal? fee)
    {
        var res = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, slotId, Fee: fee), Json);
        Assert.True(res.StatusCode == HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
    }

    private static ChargeableServiceRenderedIntegrationEvent Rendered(
        TenantScenario tenant, Guid patientId, Guid itemId, string type, decimal quantity, decimal unitPrice,
        Guid? admissionId = null, string? code = null, string? description = null)
        => new(type, "Inpatient", itemId, patientId, tenant.TenantId, tenant.CenterId, tenant.Nurse.UserId, quantity * unitPrice, "EGP", "None", DateTimeOffset.UtcNow,
            ContractVersion: 2,
            ChargeItemId: itemId,
            ServiceCode: code,
            Description: description,
            EncounterType: EncounterTypes.Inpatient,
            EncounterId: admissionId ?? Guid.NewGuid(),
            Quantity: quantity,
            UnitPrice: unitPrice,
            PriceSource: ChargePriceSources.PriceList,
            SettlementStatus: ChargeSettlementStatuses.OnAccount);

    // Runs the Accounting handlers the way the dispatcher does (each in its own scope).
    private async Task PublishAsync(IntegrationEvent integrationEvent)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        switch (integrationEvent)
        {
            case ChargeableServiceRenderedIntegrationEvent rendered:
                await new ChargeableServiceRenderedHandler(db).Handle(rendered, CancellationToken.None);
                break;
            case ChargeableServiceVoidedIntegrationEvent voided:
                await new ChargeableServiceVoidedHandler(db).Handle(voided, CancellationToken.None);
                break;
            default:
                throw new ArgumentException("Only charge item events are published here.", nameof(integrationEvent));
        }
    }

    // Events are delivered right after the request commits; the outbox dispatcher is driven here in case one is late.
    private async Task<ChargeItem> WaitForChargeAsync(Guid chargeItemId, ChargeItemStatus? status = null)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
                var item = await db.ChargeItems.AsNoTracking().FirstOrDefaultAsync(c => c.Id == chargeItemId);
                if (item is not null && (status is null || item.Status == status))
                    return item;
                if (attempt % 5 == 4)
                    await scope.ServiceProvider.GetRequiredService<IIntegrationEventDispatcher>().DispatchDueAsync(CancellationToken.None);
            }

            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException($"Charge item {chargeItemId} was not stored{(status is null ? string.Empty : $" as {status}")}.");
    }
}
