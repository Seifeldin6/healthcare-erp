using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Api.Sync;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Reporting;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Printing;
using Erp.SharedKernel.Reporting;
using Erp.SharedKernel.Sync;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class FrontDeskAndPatientExperienceTests
{
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private static readonly TimeZoneInfo Cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
    private readonly ErpTestWebApplicationFactory _factory;

    public FrontDeskAndPatientExperienceTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CurrentUserProfile_ShowsNameRoleTenantAndTheSessionBranch_AndPhotosAreForStaffAndPatients()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var superAdmin = await s.LoginAsync("superadmin@erp.local");

        var before = await tenant.Reception.Client.GetFromJsonAsync<ProfileEndpoints.CurrentUserProfileResponse>("/api/v1/core/me", Json);
        Assert.Equal("Reception", before!.Role);
        Assert.Equal(tenant.TenantId, before.TenantId);
        Assert.NotNull(before.TenantName);
        Assert.Null(before.BranchId);
        Assert.True(before.BranchSelectionRequired);

        var selected = await tenant.Reception.Client.PostAsJsonAsync("/api/core/auth/select-branch", new AuthEndpoints.SelectBranchRequest(tenant.CenterId), Json);
        var token = (await selected.Content.ReadFromJsonAsync<AuthEndpoints.SelectBranchResponse>(Json))!.AccessToken;
        var inBranch = TestAuthHelper.CreateAuthenticatedClient(_factory, token);
        var after = await inBranch.GetFromJsonAsync<ProfileEndpoints.CurrentUserProfileResponse>("/api/v1/core/me", Json);
        Assert.Equal(tenant.CenterId, after!.BranchId);
        Assert.NotNull(after.BranchName);
        Assert.False(after.BranchSelectionRequired);
        Assert.NotNull(after.SessionId);

        var me = await patient.Client.GetFromJsonAsync<ProfileEndpoints.CurrentUserProfileResponse>("/api/v1/core/me", Json);
        Assert.Equal(patient.PatientId, me!.PatientId);
        Assert.Null(me.TenantId);
        Assert.False(me.BranchSelectionRequired);
        Assert.Equal("SuperAdmin", (await superAdmin.GetFromJsonAsync<ProfileEndpoints.CurrentUserProfileResponse>("/api/v1/core/me", Json))!.Role);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Root.GetAsync("/api/v1/core/me")).StatusCode);

        var photo = new ProfileEndpoints.ImageUploadRequest("me.png", "image/png", 2048);
        Assert.Equal(HttpStatusCode.Created, (await inBranch.PostAsJsonAsync("/api/v1/core/me/photo/uploads", photo, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await patient.Client.PostAsJsonAsync("/api/v1/core/me/photo/uploads", photo, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await superAdmin.PostAsJsonAsync("/api/v1/core/me/photo/uploads", photo, Json), HttpStatusCode.BadRequest, "PHOTO_NOT_SUPPORTED");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync("/api/v1/core/me/photo/uploads", photo with { ContentType = "application/pdf", FileName = "me.pdf" }, Json),
            HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Letterhead_IsSetByTheTenantAdmin_ReadByStaff_AndPrintedOnReceipts()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var update = new TenantBrandingEndpoints.UpdateTenantBrandingRequest("Nile Clinics", "Nile Clinics LLC", "12 Nile St, Cairo", "+20225550000", "info@nile.example", "123-456-789", "CR-9988", "Thank you for choosing Nile Clinics.");

        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PutAsJsonAsync("/api/v1/tenant/branding", update, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PutAsJsonAsync("/api/v1/tenant/branding", update, Json)).StatusCode);

        var read = await tenant.Doctor.Client.GetFromJsonAsync<TenantLetterhead>("/api/v1/tenant/branding", Json);
        Assert.Equal("Nile Clinics", read!.DisplayName);
        Assert.Equal("123-456-789", read.TaxRegistrationNumber);
        Assert.NotEqual("Nile Clinics", (await other.Reception.Client.GetFromJsonAsync<TenantLetterhead>("/api/v1/tenant/branding", Json))!.DisplayName);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await s.LoginAsync("superadmin@erp.local")).GetAsync("/api/v1/tenant/branding")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/tenant/branding/logo/uploads",
            new ProfileEndpoints.ImageUploadRequest("logo.png", "image/png", 1000), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/tenant/branding/logo/uploads",
            new ProfileEndpoints.ImageUploadRequest("logo.png", "image/png", 1000), Json)).StatusCode);

        var booking = await WalkInAsync(tenant.Reception.Client, tenant, patient.PatientId);
        var receipt = await tenant.Reception.Client.GetFromJsonAsync<PrintableDocument>($"/api/v1/hospital-bookings/bookings/{booking.Id}/receipt", Json);
        Assert.Equal("Nile Clinics", receipt!.OrganizationName);
        Assert.Equal("123-456-789", receipt.Letterhead!.TaxRegistrationNumber);
        Assert.Contains(receipt.ThermalLines, l => l.Text.Contains("Tax reg. no: 123-456-789"));
        Assert.Equal("Thank you for choosing Nile Clinics.", receipt.FooterText);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.TenantId == tenant.TenantId && a.ActionType == AuditActionType.UpdateTenantBranding));
    }

    [Fact]
    public async Task WorkingHoursAndVacations_BlockNewSlots_AndNeverCancelExistingBookings()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var day = DateOnly.FromDateTime(ScenarioHelper.FutureStart().UtcDateTime);
        DateTimeOffset Local(int hour, int minute = 0) => LocalToUtc(day, hour, minute);

        var hours = new SetWorkingHoursRequest(tenant.CenterId, [new WorkingHoursDay(day.DayOfWeek, new TimeOnly(9, 0), new TimeOnly(12, 0))]);
        var hoursPath = $"/api/v1/hospital-bookings/doctors/{tenant.Doctor.UserId}/working-hours";
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PutAsJsonAsync(hoursPath, hours, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PutAsJsonAsync(hoursPath, hours with { HospitalCenterId = other.CenterId }, Json), HttpStatusCode.NotFound, "DOCTOR_NOT_FOUND");
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PutAsJsonAsync(hoursPath, hours, Json)).StatusCode);
        var stored = await tenant.Reception.Client.GetFromJsonAsync<DoctorWorkingHoursResponse>($"{hoursPath}?hospitalCenterId={tenant.CenterId}", Json);
        Assert.Single(stored!.Days);

        await ScenarioHelper.AssertErrorAsync(await CreateSlotsRawAsync(tenant, tenant.Doctor.UserId, Local(13), 1), HttpStatusCode.Conflict, "SLOT_OUTSIDE_WORKING_HOURS");
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2, Local(10));
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);

        // A doctor adds only their own vacation; it withdraws the free slot and keeps the booked one
        var vacation = new CreateScheduleBlockRequest(ScheduleBlockKind.Vacation, Local(10), Local(11), "Conference", tenant.Doctor.UserId);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.SecondDoctor.Client.PostAsJsonAsync("/api/v1/hospital-bookings/schedule-blocks", vacation, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PostAsJsonAsync("/api/v1/hospital-bookings/schedule-blocks", vacation, Json), HttpStatusCode.NotFound, "DOCTOR_NOT_FOUND");
        var created = await tenant.Doctor.Client.PostAsJsonAsync("/api/v1/hospital-bookings/schedule-blocks", vacation, Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var block = (await created.Content.ReadFromJsonAsync<ScheduleBlockCreatedResponse>(Json))!;
        Assert.Equal(slots[1].Id, Assert.Single(block.WithdrawnSlotIds));
        Assert.Equal(booking.Id, Assert.Single(block.AffectedBookingIds));
        var kept = await tenant.Reception.Client.GetFromJsonAsync<BookingDetailResponse>($"/api/v1/hospital-bookings/bookings/{booking.Id}", Json);
        Assert.Equal("Confirmed", kept!.Booking.Status);
        Assert.Contains(await NotificationsAsync(tenant.Reception.Client), n => n.Type == "SCHEDULE_BLOCK_CONFLICT" && n.MetadataJson!.Contains(booking.Id.ToString()));

        await ScenarioHelper.AssertErrorAsync(await CreateSlotsRawAsync(tenant, tenant.Doctor.UserId, Local(10, 30), 1), HttpStatusCode.Conflict, "SLOT_BLOCKED");

        // A holiday of the branch blocks every doctor there
        var holiday = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/schedule-blocks",
            new CreateScheduleBlockRequest(ScheduleBlockKind.Holiday, Local(0), Local(23, 59), "National holiday", HospitalCenterId: tenant.CenterId), Json);
        Assert.Equal(HttpStatusCode.Created, holiday.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await CreateSlotsRawAsync(tenant, tenant.SecondDoctor.UserId, Local(15), 1), HttpStatusCode.Conflict, "SLOT_BLOCKED");
        var holidayId = (await holiday.Content.ReadFromJsonAsync<ScheduleBlockCreatedResponse>(Json))!.Block.Id;
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.DeleteAsync($"/api/v1/hospital-bookings/schedule-blocks/{holidayId}"), HttpStatusCode.NotFound, "SCHEDULE_BLOCK_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.DeleteAsync($"/api/v1/hospital-bookings/schedule-blocks/{holidayId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await tenant.TenantAdmin.Client.DeleteAsync($"/api/v1/hospital-bookings/schedule-blocks/{holidayId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await CreateSlotsRawAsync(tenant, tenant.SecondDoctor.UserId, Local(15), 1)).StatusCode);

        var listed = await tenant.Nurse.Client.GetFromJsonAsync<PagedResult<ScheduleBlockResponse>>("/api/v1/hospital-bookings/schedule-blocks", Json);
        Assert.Single(listed!.Items);
        Assert.Empty((await other.Reception.Client.GetFromJsonAsync<PagedResult<ScheduleBlockResponse>>("/api/v1/hospital-bookings/schedule-blocks", Json))!.Items);
    }

    [Fact]
    public async Task Receipts_AreNumberedGaplessPerBranch_AndTheCashDrawerCloses_WithServerTotalsAndAuditedVariance()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var shiftsPath = "/api/v1/hospital-bookings/cash-drawer/shifts";

        var open = new OpenCashDrawerShiftRequest(tenant.CenterId, 100m, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await superAdmin.PostAsJsonAsync(shiftsPath, open, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.PostAsJsonAsync(shiftsPath, open, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync(shiftsPath, open, Json), HttpStatusCode.NotFound, "HOSPITAL_NOT_FOUND");
        var opened = await tenant.Reception.Client.PostAsJsonAsync(shiftsPath, open, Json);
        Assert.Equal(HttpStatusCode.Created, opened.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(shiftsPath, open, Json), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(shiftsPath, open with { Id = null }, Json), HttpStatusCode.Conflict, "CASH_DRAWER_SHIFT_ALREADY_OPEN");

        // Desk payments join the open drawer and get the branch's next receipt numbers
        var cash = await WalkInAsync(tenant.Reception.Client, tenant, patient.PatientId, provisionalReference: "DEV1-0001");
        var card = await WalkInAsync(tenant.Reception.Client, tenant, patient.PatientId, BookingPaymentMethod.Card, fee: 80m);
        Assert.Equal("R-00000001", cash.ReceiptNumber);
        Assert.Equal("DEV1-0001", cash.ProvisionalReceiptReference);
        Assert.Equal("R-00000002", card.ReceiptNumber);
        Assert.Equal(open.Id, cash.CashDrawerShiftId);
        var receipt = await patient.Client.GetFromJsonAsync<PrintableDocument>($"/api/v1/hospital-bookings/bookings/{cash.Id}/receipt", Json);
        Assert.Equal("R-00000001", receipt!.DocumentNumber);
        Assert.Contains(receipt.Sections[0].Fields, f => f.Label == "Provisional ref" && f.Value == "DEV1-0001");

        // An online payment at the same branch takes the next number; another branch starts its own sequence
        var slot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1))[0];
        Assert.Equal("R-00000003", (await ScenarioHelper.BookOnlineAsync(patient.Client, slot.Id)).ReceiptNumber);
        Assert.Equal("R-00000001", (await WalkInAsync(other.Reception.Client, other, patient.PatientId)).ReceiptNumber);

        // A TenantAdmin drawer receives the desk refund the admin hands out
        var adminShift = new OpenCashDrawerShiftRequest(tenant.CenterId, 50m, Guid.NewGuid());
        var batch = await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/sync/batch", new SyncBatchRequest(
            [new SyncBatchOperation(Guid.NewGuid(), $"drawer-{Guid.NewGuid():N}", "POST", shiftsPath, JsonSerializer.SerializeToElement(adminShift, Json))]), Json);
        Assert.Equal(SyncBatchOperationStatus.Applied, Assert.Single((await batch.Content.ReadFromJsonAsync<SyncBatchResponse>(Json))!.Results).Status);
        var refunded = await WalkInAsync(tenant.TenantAdmin.Client, tenant, patient.PatientId);
        var cancel = await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{refunded.Id}/cancel", new CancelBookingRequest("Doctor unavailable"), Json);
        Assert.Equal("RefundedAtDesk", (await cancel.Content.ReadFromJsonAsync<BookingResponse>(Json))!.PaymentStatus);
        var adminReport = await tenant.TenantAdmin.Client.GetFromJsonAsync<CashDrawerShiftReport>($"{shiftsPath}/{adminShift.Id}", Json);
        Assert.Equal(120m, adminReport!.CashCollected);
        Assert.Equal(120m, adminReport.CashRefunded);
        Assert.Equal(50m, adminReport.ExpectedCash);

        // Reception sees only its own drawers; other tenants nothing; SuperAdmin reads
        var secondReception = await s.CreateStaffAsync(superAdmin, tenant.TenantId, UserRole.Reception, "rec2");
        await ScenarioHelper.AssertErrorAsync(await secondReception.Client.GetAsync($"{shiftsPath}/{open.Id}"), HttpStatusCode.NotFound, "CASH_DRAWER_SHIFT_NOT_FOUND");
        Assert.Empty((await secondReception.Client.GetFromJsonAsync<PagedResult<CashDrawerShiftResponse>>(shiftsPath, Json))!.Items);
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.GetAsync($"{shiftsPath}/{open.Id}"), HttpStatusCode.NotFound, "CASH_DRAWER_SHIFT_NOT_FOUND");
        Assert.Equal(HttpStatusCode.OK, (await superAdmin.GetAsync($"{shiftsPath}/{open.Id}")).StatusCode);
        Assert.Equal(2, (await tenant.TenantAdmin.Client.GetFromJsonAsync<PagedResult<CashDrawerShiftResponse>>(shiftsPath, Json))!.TotalCount);

        // The running report is computed on the server; closing with a difference needs a note and records the variance
        var running = await tenant.Reception.Client.GetFromJsonAsync<CashDrawerShiftReport>($"{shiftsPath}/current?hospitalCenterId={tenant.CenterId}", Json);
        Assert.Equal(120m, running!.CashCollected);
        Assert.Equal(80m, running.NonCashCollected);
        Assert.Equal(220m, running.ExpectedCash);
        await ScenarioHelper.AssertErrorAsync(await secondReception.Client.PostAsJsonAsync($"{shiftsPath}/{open.Id}/close", new CloseCashDrawerShiftRequest(215m), Json), HttpStatusCode.NotFound, "CASH_DRAWER_SHIFT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync($"{shiftsPath}/{open.Id}/close", new CloseCashDrawerShiftRequest(215m), Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var closed = await tenant.Reception.Client.PostAsJsonAsync($"{shiftsPath}/{open.Id}/close", new CloseCashDrawerShiftRequest(215m, "Gave 5 change twice"), Json);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        var report = (await closed.Content.ReadFromJsonAsync<CashDrawerShiftReport>(Json))!;
        Assert.Equal("Closed", report.Shift.Status);
        Assert.Equal(-5m, report.Shift.Variance);
        Assert.Equal(220m, report.Shift.ExpectedCash);
        Assert.Contains(report.Collections, c => c.PaymentMethod == "Card" && c.Amount == 80m);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync($"{shiftsPath}/{open.Id}/close", new CloseCashDrawerShiftRequest(220m), Json), HttpStatusCode.Conflict, "CASH_DRAWER_SHIFT_CLOSED");
        Assert.Equal("application/pdf", (await tenant.Reception.Client.GetAsync($"{shiftsPath}/{open.Id}/report.pdf")).Content.Headers.ContentType!.MediaType);

        // A payment after closing joins no drawer
        Assert.Null((await WalkInAsync(tenant.Reception.Client, tenant, patient.PatientId)).CashDrawerShiftId);

        // Offline devices receive the cashier's own shifts through the change feed
        var feed = await tenant.Reception.Client.GetFromJsonAsync<SyncFeedResponse<CashDrawerShiftSyncDto>>("/api/v1/hospital-bookings/sync/cash-drawer-shifts", Json);
        var change = Assert.Single(feed!.Changes);
        Assert.Equal(open.Id, change.Id);
        Assert.Equal(-5m, change.Data!.Variance);

        // The closing report is a reporting engine source for the TenantAdmin
        var now = DateTimeOffset.UtcNow;
        var run = await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/reports/hospital.cash-drawer/run",
            new ReportEndpoints.RunReportRequest(From: now.AddDays(-1), To: now.AddDays(1), GroupBy: []), Json);
        var result = (await run.Content.ReadFromJsonAsync<ReportRunResponse>(Json))!;
        Assert.Equal(-5m, result.Totals[result.Measures.ToList().FindIndex(m => m.Key == "variance")]);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == open.Id.ToString() && a.ActionType == AuditActionType.CloseCashDrawerShift && a.Reason == "Gave 5 change twice"));

        // A payment transaction that rolls back gives its receipt number back, so the sequence has no gaps
        var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        long first, second;
        await using (var tx = await hospitalDb.Database.BeginTransactionAsync())
        {
            first = await FrontDeskSequences.NextReceiptSequenceAsync(hospitalDb, tenant.CenterId, CancellationToken.None);
            await tx.RollbackAsync();
        }

        await using (var tx = await hospitalDb.Database.BeginTransactionAsync())
        {
            second = await FrontDeskSequences.NextReceiptSequenceAsync(hospitalDb, tenant.CenterId, CancellationToken.None);
            await tx.RollbackAsync();
        }

        Assert.Equal(first, second);
        Assert.Equal(6, first);
    }

    [Fact]
    public async Task QueueFlow_QrSelfCheckIn_CallIn_AndTheDisplayShowsNumbersOnly()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var stranger = await s.RegisterPatientAsync();
        var soon = DateTimeOffset.UtcNow.AddMinutes(40);
        soon = new DateTimeOffset(soon.Year, soon.Month, soon.Day, soon.Hour, soon.Minute, 0, TimeSpan.Zero);
        var slot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1, soon))[0];
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slot.Id);
        var later = await ScenarioHelper.BookOnlineAsync(patient.Client, (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1))[0].Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/check-in-token", null)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{later.Id}/check-in-token", null), HttpStatusCode.Conflict, "CHECK_IN_NOT_AVAILABLE");
        var issued = await patient.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/check-in-token", null);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var token = (await issued.Content.ReadFromJsonAsync<CheckInTokenResponse>(Json))!;
        Assert.True(token.ExpiresAtUtc <= DateTimeOffset.UtcNow.AddMinutes(11));

        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/check-in/qr", new QrCheckInRequest(token.Token + "x"), Json), HttpStatusCode.BadRequest, "ACTION_TOKEN_INVALID");
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/check-in/qr", new QrCheckInRequest(token.Token), Json), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PostAsJsonAsync("/api/v1/hospital-bookings/check-in/qr", new QrCheckInRequest(token.Token), Json)).StatusCode);
        var checkedIn = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/check-in/qr", new QrCheckInRequest(token.Token), Json);
        Assert.Equal("CheckedIn", (await checkedIn.Content.ReadFromJsonAsync<BookingResponse>(Json))!.Status);
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/check-in/qr", new QrCheckInRequest(token.Token), Json), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        // Only the booking's own doctor (or the desk and nurses of the tenant) call the patient in
        await ScenarioHelper.AssertErrorAsync(await tenant.SecondDoctor.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/call-in", null), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/call-in", null), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{later.Id}/call-in", null), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        var called = await tenant.Doctor.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{booking.Id}/call-in", null);
        var calledBooking = (await called.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
        Assert.NotNull(calledBooking.CalledInAtUtc);

        var display = await tenant.Nurse.Client.GetAsync($"/api/v1/hospital-bookings/queue-display?hospitalCenterId={tenant.CenterId}");
        var raw = await display.Content.ReadAsStringAsync();
        var screen = JsonSerializer.Deserialize<QueueDisplayResponse>(raw, Json)!;
        var department = Assert.Single(screen.Departments);
        Assert.Equal(booking.QueueNumber, Assert.Single(department.NowServing).QueueNumber);
        Assert.DoesNotContain(booking.PatientName!, raw);
        Assert.DoesNotContain(patient.PatientId.ToString(), raw);
        await ScenarioHelper.AssertErrorAsync(await other.Nurse.Client.GetAsync($"/api/v1/hospital-bookings/queue-display?hospitalCenterId={tenant.CenterId}"), HttpStatusCode.NotFound, "HOSPITAL_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await (await s.LoginAsync("superadmin@erp.local")).GetAsync($"/api/v1/hospital-bookings/queue-display?hospitalCenterId={tenant.CenterId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync($"/api/v1/hospital-bookings/queue-display?hospitalCenterId={tenant.CenterId}")).StatusCode);
    }

    [Fact]
    public async Task Reminders_CarrySignedLinks_ThatConfirmOrCancelOnlyTheirBooking_UnderTheRefundRules()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var start = DateTimeOffset.UtcNow.AddHours(3);
        start = new DateTimeOffset(start.Year, start.Month, start.Day, start.Hour, 0, 0, TimeSpan.Zero);
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2, start);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        var second = await ScenarioHelper.BookOnlineAsync(patient.Client, (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 1, start))[0].Id);

        await RunRemindersAsync();
        await RunRemindersAsync();
        var reminders = (await NotificationsAsync(patient.Client)).Where(n => n.Type == "BOOKING_REMINDER").ToList();
        Assert.Equal(2, reminders.Count);
        var metadata = JsonDocument.Parse(reminders.Single(r => r.MetadataJson!.Contains(booking.Id.ToString())).MetadataJson!).RootElement;
        var confirmToken = metadata.GetProperty("confirmToken").GetString()!;
        var cancelToken = metadata.GetProperty("cancelToken").GetString()!;
        var otherCancel = JsonDocument.Parse(reminders.Single(r => r.MetadataJson!.Contains(second.Id.ToString())).MetadataJson!).RootElement.GetProperty("cancelToken").GetString()!;
        Assert.DoesNotContain("Doctor", reminders[0].Message);

        var anonymous = _factory.CreateClient();
        await ScenarioHelper.AssertErrorAsync(await anonymous.PostAsJsonAsync("/api/v1/hospital-bookings/booking-links/cancel", new BookingLinkRequest(confirmToken), Json), HttpStatusCode.BadRequest, "ACTION_TOKEN_INVALID");
        await ScenarioHelper.AssertErrorAsync(await anonymous.PostAsJsonAsync("/api/v1/hospital-bookings/booking-links/confirm", new BookingLinkRequest(confirmToken[..^2] + "AA"), Json), HttpStatusCode.BadRequest, "ACTION_TOKEN_INVALID");
        var confirmed = await anonymous.PostAsJsonAsync("/api/v1/hospital-bookings/booking-links/confirm", new BookingLinkRequest(confirmToken), Json);
        var confirmResult = (await confirmed.Content.ReadFromJsonAsync<BookingLinkResult>(Json))!;
        Assert.True(confirmResult.AttendanceConfirmed);
        Assert.Equal(booking.BookingNumber, confirmResult.BookingNumber);

        // Less than 24 hours ahead: the patient's cancellation through the link is not refundable, and it touches only its booking
        var cancelled = await anonymous.PostAsJsonAsync("/api/v1/hospital-bookings/booking-links/cancel", new BookingLinkRequest(cancelToken), Json);
        var cancelResult = (await cancelled.Content.ReadFromJsonAsync<BookingLinkResult>(Json))!;
        Assert.Equal("Cancelled", cancelResult.Status);
        Assert.False(cancelResult.RefundEligible);
        await ScenarioHelper.AssertErrorAsync(await anonymous.PostAsJsonAsync("/api/v1/hospital-bookings/booking-links/cancel", new BookingLinkRequest(cancelToken), Json), HttpStatusCode.Conflict, "ALREADY_CANCELLED");
        Assert.Equal("Confirmed", (await patient.Client.GetFromJsonAsync<BookingDetailResponse>($"/api/v1/hospital-bookings/bookings/{second.Id}", Json))!.Booking.Status);
        Assert.Contains(await NotificationsAsync(patient.Client), n => n.Type == "BOOKING_CANCELLED" && n.MetadataJson!.Contains(booking.Id.ToString()));

        // In the app the patient confirms attendance on their own booking only
        var stranger = await s.RegisterPatientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{second.Id}/confirm-attendance", null)).StatusCode);
        var inApp = await patient.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{second.Id}/confirm-attendance", null);
        Assert.NotNull((await inApp.Content.ReadFromJsonAsync<BookingResponse>(Json))!.AttendanceConfirmedAtUtc);
        Assert.NotEqual(cancelToken, otherCancel);
    }

    [Fact]
    public async Task Waitlist_OffersAReleasedSlot_ToTheFirstEligiblePatient_WhoBooksItByPaying()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var holder = await s.RegisterPatientAsync();
        var busy = await s.RegisterPatientAsync();
        var waiting = await s.RegisterPatientAsync();
        var inTenDays = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(10);
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2, new DateTimeOffset(inTenDays.AddHours(9), TimeSpan.Zero));
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(slots[0].StartAtUtc, Cairo).DateTime);
        var held = await ScenarioHelper.BookOnlineAsync(holder.Client, slots[0].Id);
        await ScenarioHelper.BookOnlineAsync(busy.Client, slots[1].Id);

        // The first in line already has a slot with this doctor that day, so the offer skips them
        var join = new JoinWaitlistRequest(tenant.CenterId, tenant.Doctor.UserId, date);
        Assert.Equal(HttpStatusCode.Created, (await busy.Client.PostAsJsonAsync("/api/v1/hospital-bookings/waitlist", join, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await waiting.Client.PostAsJsonAsync("/api/v1/hospital-bookings/waitlist", join, Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await waiting.Client.PostAsJsonAsync("/api/v1/hospital-bookings/waitlist", join, Json), HttpStatusCode.Conflict, "WAITLIST_ALREADY_JOINED");
        await ScenarioHelper.AssertErrorAsync(await waiting.Client.PostAsJsonAsync("/api/v1/hospital-bookings/waitlist", join with { DoctorUserId = other.Doctor.UserId }, Json), HttpStatusCode.NotFound, "DOCTOR_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/waitlist", join, Json)).StatusCode);

        var staffList = await tenant.Reception.Client.GetFromJsonAsync<PagedResult<WaitlistEntryResponse>>($"/api/v1/hospital-bookings/waitlist?hospitalCenterId={tenant.CenterId}", Json);
        Assert.Equal(2, staffList!.TotalCount);
        Assert.All(staffList.Items, e => Assert.NotNull(e.PatientName));
        await ScenarioHelper.AssertErrorAsync(await other.Reception.Client.GetAsync($"/api/v1/hospital-bookings/waitlist?hospitalCenterId={tenant.CenterId}"), HttpStatusCode.NotFound, "HOSPITAL_NOT_FOUND");

        var cancel = await holder.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{held.Id}/cancel", new CancelBookingRequest("Plans changed"), Json);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var mine = await waiting.Client.GetFromJsonAsync<PagedResult<WaitlistEntryResponse>>("/api/v1/hospital-bookings/waitlist/me", Json);
        var offer = Assert.Single(mine!.Items);
        Assert.Equal("Offered", offer.Status);
        Assert.Equal(slots[0].Id, offer.OfferedSlotId);
        Assert.Equal("Waiting", Assert.Single((await busy.Client.GetFromJsonAsync<PagedResult<WaitlistEntryResponse>>("/api/v1/hospital-bookings/waitlist/me", Json))!.Items).Status);
        Assert.Contains(await NotificationsAsync(waiting.Client), n => n.Type == "WAITLIST_SLOT_OFFERED" && n.MetadataJson!.Contains(slots[0].Id.ToString()));

        // Nobody else can take the held slot; the offered patient books it by paying
        var someoneElse = await s.RegisterPatientAsync();
        await ScenarioHelper.AssertErrorAsync(await someoneElse.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/online", new CreateOnlineBookingRequest(slots[0].Id), Json), HttpStatusCode.Conflict, "SLOT_UNAVAILABLE");
        var booked = await ScenarioHelper.BookOnlineAsync(waiting.Client, slots[0].Id);
        Assert.Equal("Confirmed", booked.Status);
        Assert.Equal(offer.OfferedBookingId, booked.Id);
        Assert.Equal("Booked", Assert.Single((await waiting.Client.GetFromJsonAsync<PagedResult<WaitlistEntryResponse>>("/api/v1/hospital-bookings/waitlist/me", Json))!.Items).Status);

        // Leaving the waitlist
        var entryId = Assert.Single((await busy.Client.GetFromJsonAsync<PagedResult<WaitlistEntryResponse>>("/api/v1/hospital-bookings/waitlist/me", Json))!.Items).Id;
        await ScenarioHelper.AssertErrorAsync(await waiting.Client.DeleteAsync($"/api/v1/hospital-bookings/waitlist/{entryId}"), HttpStatusCode.NotFound, "WAITLIST_ENTRY_NOT_FOUND");
        Assert.Equal(HttpStatusCode.NoContent, (await busy.Client.DeleteAsync($"/api/v1/hospital-bookings/waitlist/{entryId}")).StatusCode);
    }

    [Fact]
    public async Task FreeFollowUp_IsWaivedOncePerVisit_InsideTheDoctorsWindow_AndFeedbackIsForTheTenantOnly()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var stranger = await s.RegisterPatientAsync();
        var policyPath = $"/api/v1/hospital-bookings/doctors/{tenant.Doctor.UserId}/follow-up-policy";

        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.PutAsJsonAsync(policyPath, new SetFollowUpPolicyRequest(14), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await other.TenantAdmin.Client.PutAsJsonAsync(policyPath, new SetFollowUpPolicyRequest(14), Json), HttpStatusCode.NotFound, "DOCTOR_NOT_FOUND");
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PutAsJsonAsync(policyPath, new SetFollowUpPolicyRequest(14), Json)).StatusCode);
        Assert.Equal(14, (await tenant.Doctor.Client.GetFromJsonAsync<FollowUpPolicyResponse>(policyPath, Json))!.FreeFollowUpDays);

        var now = DateTimeOffset.UtcNow;
        var visit = await UnscheduledWalkInAsync(tenant, tenant.Doctor.UserId, patient.PatientId, now.AddMinutes(5));
        await ScenarioHelper.AssertErrorAsync(await UnscheduledWalkInRawAsync(tenant, tenant.Doctor.UserId, patient.PatientId, now.AddHours(1), useFollowUp: true), HttpStatusCode.Conflict, "FOLLOW_UP_NOT_ELIGIBLE");
        var completed = await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{visit.Id}/visit",
            new CompleteVisitRequest("Upper respiratory infection", DiagnosisCode: "J06.9"), Json);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        var eligibility = await tenant.Reception.Client.GetFromJsonAsync<FollowUpEligibility>(
            $"/api/v1/hospital-bookings/patients/{patient.PatientId}/follow-up-eligibility?doctorUserId={tenant.Doctor.UserId}", Json);
        Assert.True(eligibility!.Eligible);
        Assert.Equal(visit.Id, eligibility.OriginalBookingId);

        var followUpResponse = await UnscheduledWalkInRawAsync(tenant, tenant.Doctor.UserId, patient.PatientId, now.AddHours(2), useFollowUp: true);
        Assert.Equal(HttpStatusCode.Created, followUpResponse.StatusCode);
        var followUp = (await followUpResponse.Content.ReadFromJsonAsync<BookingResponse>(Json))!;
        Assert.True(followUp.IsFreeFollowUp);
        Assert.Equal(0m, followUp.PaidAmount);
        Assert.Equal("FreeFollowUp", followUp.PaymentMethod);
        Assert.Equal(visit.Id, followUp.FollowUpOfBookingId);

        await ScenarioHelper.AssertErrorAsync(await UnscheduledWalkInRawAsync(tenant, tenant.Doctor.UserId, patient.PatientId, now.AddHours(3), useFollowUp: true), HttpStatusCode.Conflict, "FOLLOW_UP_NOT_ELIGIBLE");
        await ScenarioHelper.AssertErrorAsync(await UnscheduledWalkInRawAsync(tenant, tenant.SecondDoctor.UserId, patient.PatientId, now.AddHours(3), useFollowUp: true), HttpStatusCode.Conflict, "FOLLOW_UP_NOT_ELIGIBLE");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == followUp.Id.ToString() && a.ActionType == AuditActionType.FreeFollowUpFee));
        }

        // Feedback: own completed visit, once; the clinic reads it without the patient
        Assert.Contains(await NotificationsAsync(patient.Client), n => n.Type == "FEEDBACK_REQUESTED" && n.MetadataJson!.Contains(visit.Id.ToString()));
        var feedbackPath = $"/api/v1/hospital-bookings/bookings/{visit.Id}/feedback";
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.Client.PostAsJsonAsync(feedbackPath, new SubmitFeedbackRequest(5), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{followUp.Id}/feedback", new SubmitFeedbackRequest(5), Json), HttpStatusCode.Conflict, "FEEDBACK_NOT_ALLOWED");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync(feedbackPath, new SubmitFeedbackRequest(6), Json), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Equal(HttpStatusCode.Created, (await patient.Client.PostAsJsonAsync(feedbackPath, new SubmitFeedbackRequest(4, "Kind staff, long wait"), Json)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync(feedbackPath, new SubmitFeedbackRequest(5), Json), HttpStatusCode.Conflict, "FEEDBACK_ALREADY_SUBMITTED");

        var listResponse = await tenant.TenantAdmin.Client.GetAsync("/api/v1/hospital-bookings/feedback");
        var raw = await listResponse.Content.ReadAsStringAsync();
        var list = JsonSerializer.Deserialize<PagedResult<VisitFeedbackResponse>>(raw, Json)!;
        var item = Assert.Single(list.Items);
        Assert.Equal(4, item.Rating);
        Assert.Equal("Kind staff, long wait", item.Comment);
        Assert.DoesNotContain(patient.PatientId.ToString(), raw);
        Assert.DoesNotContain(visit.Id.ToString(), raw);
        Assert.Empty((await other.TenantAdmin.Client.GetFromJsonAsync<PagedResult<VisitFeedbackResponse>>("/api/v1/hospital-bookings/feedback", Json))!.Items);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync("/api/v1/hospital-bookings/feedback")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await s.LoginAsync("superadmin@erp.local")).GetAsync("/api/v1/hospital-bookings/feedback")).StatusCode);

        var report = await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/reports/hospital.feedback/run",
            new ReportEndpoints.RunReportRequest(From: now.AddDays(-1), To: now.AddDays(1), GroupBy: []), Json);
        var result = (await report.Content.ReadFromJsonAsync<ReportRunResponse>(Json))!;
        Assert.Equal(4m, result.Totals[result.Measures.ToList().FindIndex(m => m.Key == "averageRating")]);

        // The wait-time report now ends the wait at the call-in when there is one
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsync($"/api/v1/hospital-bookings/bookings/{followUp.Id}/call-in", null)).StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            Assert.NotNull((await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == followUp.Id)).CalledInAtUtc);
        }
    }

    private async Task RunRemindersAsync()
    {
        using var collector = IntegrationEventCollector.BeginScope();
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BookingReminderRunner>().RunOnceAsync(DateTimeOffset.UtcNow, CancellationToken.None);
    }

    private static DateTimeOffset LocalToUtc(DateOnly day, int hour, int minute)
    {
        var local = day.ToDateTime(new TimeOnly(hour, minute));
        return new DateTimeOffset(local, Cairo.GetUtcOffset(local)).ToUniversalTime();
    }

    private static Task<HttpResponseMessage> CreateSlotsRawAsync(TenantScenario tenant, Guid doctorUserId, DateTimeOffset start, int count)
        => tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(tenant.CenterId, tenant.DepartmentId, doctorUserId, "Doctor", "InternalMedicine", start, start.AddMinutes(30 * count), 120m, 30), Json);

    private static async Task<BookingResponse> WalkInAsync(
        HttpClient client, TenantScenario tenant, Guid patientId, BookingPaymentMethod method = BookingPaymentMethod.Cash, decimal? fee = null, string? provisionalReference = null)
    {
        var slot = (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1))[0];
        var response = await client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patientId, method, ScheduleSlotId: slot.Id, Fee: fee, ProvisionalReceiptReference: provisionalReference), Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<BookingResponse>(raw, Json)!;
    }

    private static Task<HttpResponseMessage> UnscheduledWalkInRawAsync(TenantScenario tenant, Guid doctorUserId, Guid patientId, DateTimeOffset start, bool useFollowUp = false)
        => tenant.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, HospitalCenterId: tenant.CenterId, DepartmentId: tenant.DepartmentId,
                DoctorUserId: doctorUserId, ScheduledStartUtc: start, ScheduledEndUtc: start.AddMinutes(20), Fee: 150m, UseFreeFollowUp: useFollowUp), Json);

    private static async Task<BookingResponse> UnscheduledWalkInAsync(TenantScenario tenant, Guid doctorUserId, Guid patientId, DateTimeOffset start)
    {
        var response = await UnscheduledWalkInRawAsync(tenant, doctorUserId, patientId, start);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<BookingResponse>(raw, Json)!;
    }

    private static async Task<IReadOnlyList<NotificationEndpoints.NotificationResponse>> NotificationsAsync(HttpClient client)
        => (await client.GetFromJsonAsync<PagedResult<NotificationEndpoints.NotificationResponse>>("/api/v1/core/notifications?pageNumber=1&pageSize=100", Json))!.Items;
}
