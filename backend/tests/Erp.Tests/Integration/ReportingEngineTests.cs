using System.Net;
using System.Net.Http.Json;
using System.Text;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Reporting;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Reporting;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class ReportingEngineTests
{
    private static readonly TimeZoneInfo Cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");

    private readonly ErpTestWebApplicationFactory _factory;

    public ReportingEngineTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Catalog_IsFilteredByRole_AndNursesHaveNoReports()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var superAdmin = await s.LoginAsync("superadmin@erp.local");

        var admin = await CatalogKeysAsync(tenant.TenantAdmin.Client);
        Assert.Contains(HospitalReportKeys.Revenue, admin);
        Assert.Contains(HospitalReportKeys.TopDiagnoses, admin);
        Assert.Contains(CoreReportSource.BranchActivity, admin);
        Assert.DoesNotContain(CoreReportSource.Churn, admin);
        Assert.DoesNotContain(HospitalReportKeys.MyPatients, admin);

        var reception = await CatalogKeysAsync(tenant.Reception.Client);
        Assert.Contains(HospitalReportKeys.Bookings, reception);
        Assert.Contains(HospitalReportKeys.Refunds, reception);
        Assert.DoesNotContain(HospitalReportKeys.Revenue, reception);
        Assert.DoesNotContain(HospitalReportKeys.TopDiagnoses, reception);

        var doctor = await CatalogKeysAsync(tenant.Doctor.Client);
        Assert.Contains(HospitalReportKeys.MyPatients, doctor);
        Assert.Contains(HospitalReportKeys.SlotUtilization, doctor);
        Assert.Contains(HospitalReportKeys.TopDiagnoses, doctor);
        Assert.DoesNotContain(HospitalReportKeys.Bookings, doctor);

        var platform = await CatalogKeysAsync(superAdmin);
        Assert.Contains(CoreReportSource.SubscriptionRevenue, platform);
        Assert.Contains(CoreReportSource.Churn, platform);
        Assert.Contains(HospitalReportKeys.Research, platform);
        Assert.DoesNotContain(HospitalReportKeys.Revenue, platform);
        Assert.DoesNotContain(HospitalReportKeys.TopDiagnoses, platform);

        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.GetAsync("/api/v1/reports/catalog")).StatusCode);
    }

    [Fact]
    public async Task BookingsAndRevenue_AggregateInTheDatabase_PerTenant_AndReceptionCannotSeeRevenue()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var day = ScenarioHelper.FutureStart();

        await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day, BookingType.WalkIn, fee: 100m);
        await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMinutes(30), BookingType.WalkIn, fee: 150m, mutate: b => b.MarkCompleted());
        await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMinutes(60), BookingType.Online, fee: 200m, mutate: b => b.MarkNoShow());
        await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMinutes(90), BookingType.WalkIn, fee: 80m, mutate: b =>
        {
            b.MarkCancelled("Desk cancellation");
            b.MarkRefundedAtDesk();
        });
        await SeedBookingAsync(other, other.Doctor.UserId, Guid.NewGuid(), day, BookingType.WalkIn, fee: 999m);

        var range = new ReportEndpoints.RunReportRequest(
            From: day.AddHours(-1), To: day.AddHours(3), GroupBy: ["status"], Measures: ["bookings", "noShows", "noShowRatePercent"]);
        var bookings = await RunAsync(tenant.Reception.Client, HospitalReportKeys.Bookings, range);
        Assert.Equal(4m, bookings.Totals[Measure(bookings, "bookings")]);
        Assert.Equal(1m, bookings.Totals[Measure(bookings, "noShows")]);
        Assert.Equal(1m, Value(bookings, "Completed", "bookings"));
        Assert.Equal(50.0m, bookings.Totals[Measure(bookings, "noShowRatePercent")]);
        Assert.Equal(new[] { "status" }, bookings.Dimensions.Select(d => d.Key));

        var walkIns = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.WalkIns, range with { GroupBy = [] });
        Assert.Equal(3m, walkIns.Totals[Measure(walkIns, "bookings")]);

        var otherTenant = await RunAsync(other.TenantAdmin.Client, HospitalReportKeys.Bookings, range);
        Assert.Equal(1m, otherTenant.Totals[Measure(otherTenant, "bookings")]);

        // Revenue is cash basis on payment and refund times (now), so the range is around now.
        var now = DateTimeOffset.UtcNow;
        var revenueQuery = new ReportEndpoints.RunReportRequest(From: now.AddDays(-1), To: now.AddDays(1), GroupBy: ["paymentMethod"]);
        var revenue = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.Revenue, revenueQuery);
        Assert.Equal(530m, revenue.Totals[Measure(revenue, "gross")]);
        Assert.Equal(80m, revenue.Totals[Measure(revenue, "refunds")]);
        Assert.Equal(450m, revenue.Totals[Measure(revenue, "net")]);
        Assert.Equal(0m, revenue.Totals[Measure(revenue, "discount")]);
        Assert.Equal(0m, revenue.Totals[Measure(revenue, "tax")]);
        Assert.Equal("EGP", revenue.Currency);

        var refunds = await RunAsync(tenant.Reception.Client, HospitalReportKeys.Refunds, revenueQuery with { GroupBy = ["refundChannel"] });
        Assert.Equal(80m, Value(refunds, "Desk", "refundedAmount"));

        var denied = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.Revenue}/run", revenueQuery, TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(denied, HttpStatusCode.Forbidden, "FORBIDDEN");

        var platform = await (await s.LoginAsync("superadmin@erp.local")).PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.Revenue}/run", revenueQuery, TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(platform, HttpStatusCode.Forbidden, "FORBIDDEN");

        // A filter on another tenant's branch finds nothing: scope always wins.
        var foreignBranch = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.Bookings,
            range with { Filters = new Dictionary<string, string> { ["branchId"] = other.CenterId.ToString() } });
        Assert.Equal(0m, foreignBranch.Totals[Measure(foreignBranch, "bookings")]);
    }

    [Fact]
    public async Task Queries_AreValidated_AndPeriodComparisonMergesByGroup()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var day = ScenarioHelper.FutureStart();
        await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day, BookingType.WalkIn);
        await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddDays(-7), BookingType.WalkIn);
        await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddDays(-7).AddHours(1), BookingType.WalkIn);
        var client = tenant.TenantAdmin.Client;
        var path = $"/api/v1/reports/{HospitalReportKeys.Bookings}/run";

        var compared = await RunAsync(client, HospitalReportKeys.Bookings,
            new ReportEndpoints.RunReportRequest(From: day.AddHours(-1), To: day.AddDays(7).AddHours(-1), GroupBy: ["bookingType"], CompareTo: ReportCompareTo.PreviousPeriod));
        Assert.Equal(1m, Value(compared, "WalkIn", "bookings"));
        Assert.Equal(2m, compared.Rows.Items.Single().PreviousValues![Measure(compared, "bookings")]);
        Assert.Equal(2m, compared.PreviousTotals![Measure(compared, "bookings")]);

        await ScenarioHelper.AssertErrorAsync(
            await client.PostAsJsonAsync(path, new ReportEndpoints.RunReportRequest(From: day, To: day.AddDays(400)), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
        await ScenarioHelper.AssertErrorAsync(
            await client.PostAsJsonAsync(path, new ReportEndpoints.RunReportRequest(From: day, To: day.AddDays(1), GroupBy: ["patient"]), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "REPORT_QUERY_INVALID");
        await ScenarioHelper.AssertErrorAsync(
            await client.PostAsJsonAsync(path, new ReportEndpoints.RunReportRequest(From: day, To: day.AddDays(1), GroupBy: ["day"], CompareTo: ReportCompareTo.PreviousPeriod), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "REPORT_QUERY_INVALID");
        await ScenarioHelper.AssertErrorAsync(
            await client.PostAsJsonAsync(path, new ReportEndpoints.RunReportRequest(From: day, To: day.AddDays(1), Filters: new() { ["status"] = "Lost" }), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "REPORT_QUERY_INVALID");
        await ScenarioHelper.AssertErrorAsync(
            await client.PostAsJsonAsync(path, new ReportEndpoints.RunReportRequest(From: day, To: day.AddDays(1), RelativePeriod: RelativePeriod.Today), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(
            await client.PostAsJsonAsync("/api/v1/reports/hospital.unknown/run", new ReportEndpoints.RunReportRequest(RelativePeriod: RelativePeriod.Today), TestAuthHelper.JsonOptions),
            HttpStatusCode.NotFound, "REPORT_NOT_FOUND");

        var today = await RunAsync(client, HospitalReportKeys.Bookings, new ReportEndpoints.RunReportRequest(RelativePeriod: RelativePeriod.Today, GroupBy: ["day"]));
        var cairoToday = ReportPeriods.LocalDate(DateTimeOffset.UtcNow, Cairo);
        Assert.Equal(ReportPeriods.StartOfDay(cairoToday, Cairo), today.FromUtc);
        Assert.Equal("Africa/Cairo", today.TimeZone);
    }

    [Fact]
    public async Task DoctorReports_ShowOnlyTheDoctorsOwnData_AndDrillDownCarriesNoPatientFields()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var mine = Guid.NewGuid();
        await SeedVisitAsync(tenant, tenant.Doctor.UserId, mine, "J20.9");
        await SeedVisitAsync(tenant, tenant.Doctor.UserId, mine, "J20.9");
        await SeedVisitAsync(tenant, tenant.SecondDoctor.UserId, Guid.NewGuid(), "J20.9");

        var now = DateTimeOffset.UtcNow;
        var query = new ReportEndpoints.RunReportRequest(From: now.AddDays(-1), To: now.AddDays(1), GroupBy: []);
        var myPatients = await RunAsync(tenant.Doctor.Client, HospitalReportKeys.MyPatients, query);
        Assert.Equal(2m, myPatients.Totals[Measure(myPatients, "visits")]);
        Assert.Equal(1m, myPatients.Totals[Measure(myPatients, "patients")]);

        var second = await RunAsync(tenant.SecondDoctor.Client, HospitalReportKeys.MyPatients, query);
        Assert.Equal(1m, second.Totals[Measure(second, "visits")]);

        // A doctor filter naming a colleague cannot widen the doctor's own scope.
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.SecondDoctor.UserId, 2);
        var utilization = await RunAsync(tenant.Doctor.Client, HospitalReportKeys.SlotUtilization,
            new ReportEndpoints.RunReportRequest(From: slots[0].StartAtUtc.AddHours(-1), To: slots[0].StartAtUtc.AddHours(2), GroupBy: [],
                Filters: new() { ["doctorUserId"] = tenant.SecondDoctor.UserId.ToString() }));
        Assert.Equal(0m, utilization.Totals[Measure(utilization, "slots")]);
        var adminUtilization = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.SlotUtilization,
            new ReportEndpoints.RunReportRequest(From: slots[0].StartAtUtc.AddHours(-1), To: slots[0].StartAtUtc.AddHours(2), GroupBy: ["doctor"]));
        Assert.Equal(2m, adminUtilization.Totals[Measure(adminUtilization, "slots")]);
        Assert.Equal(0.0m, adminUtilization.Totals[Measure(adminUtilization, "fillRatePercent")]);

        var drill = await tenant.Doctor.Client.PostAsJsonAsync(
            $"/api/v1/reports/{HospitalReportKeys.MyPatients}/drill-down",
            new ReportEndpoints.DrillDownRequest(From: now.AddDays(-1), To: now.AddDays(1), GroupBy: []),
            TestAuthHelper.JsonOptions);
        var raw = await drill.Content.ReadAsStringAsync();
        Assert.True(drill.IsSuccessStatusCode, raw);
        var page = (await drill.Content.ReadFromJsonAsync<ReportDrillDownResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(2, page.Rows.TotalCount);
        Assert.DoesNotContain(page.Columns, c => c.Key.Contains("patient", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(mine.ToString(), raw);
        Assert.DoesNotContain("Diagnosis text", raw);

        var reception = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.MyPatients}/run", query, TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(reception, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task TopDiagnoses_ForTheTenantAdmin_SuppressSmallGroupsAcrossMonthsAndTotals_AndAreAudited()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var now = DateTimeOffset.UtcNow;
        var monthStart = ReportPeriods.StartOfDay(new DateOnly(ReportPeriods.LocalDate(now, Cairo).Year, ReportPeriods.LocalDate(now, Cairo).Month, 1), Cairo);
        var lastMonth = monthStart.AddDays(-5);

        // A00: 6 patients this month. B00: 3 patients (hidden). C00: 5 patients (shown alone). D00: 5 patients this month and 2
        // last month: shown for this month, hidden for both months together (a hidden month would be derivable).
        for (var i = 0; i < 6; i++)
            await SeedVisitAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), "A00");
        for (var i = 0; i < 3; i++)
            await SeedVisitAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), "B00");
        for (var i = 0; i < 5; i++)
            await SeedVisitAsync(tenant, tenant.SecondDoctor.UserId, Guid.NewGuid(), "C00");
        for (var i = 0; i < 5; i++)
            await SeedVisitAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), "D00");
        for (var i = 0; i < 2; i++)
            await SeedVisitAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), "D00", completedAt: lastMonth);
        for (var i = 0; i < 6; i++)
            await SeedVisitAsync(other, other.Doctor.UserId, Guid.NewGuid(), "Z99");

        var thisMonth = new ReportEndpoints.RunReportRequest(From: now, To: now.AddMinutes(1));
        var shown = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.TopDiagnoses, thisMonth);
        Assert.Equal(monthStart, shown.FromUtc);
        Assert.Equal(new[] { "A00", "C00", "D00" }, shown.Rows.Items.Select(r => r.Keys[0]).OrderBy(k => k));
        Assert.True(shown.TotalsCoverShownGroupsOnly);
        Assert.Equal(16m, shown.Totals[Measure(shown, "visits")]);
        Assert.Null(shown.Totals[Measure(shown, "patients")]);
        Assert.Equal(1, shown.SuppressedGroups);
        Assert.Equal(5, shown.MinimumGroupSize);

        var twoMonths = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.TopDiagnoses, thisMonth with { From = lastMonth });
        Assert.Equal(new[] { "A00", "C00" }, twoMonths.Rows.Items.Select(r => r.Keys[0]).OrderBy(k => k));
        Assert.Equal(11m, twoMonths.Totals[Measure(twoMonths, "visits")]);

        // The month split hides D00's small month, and the comparison hides it in the previous period too.
        var byMonth = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.TopDiagnoses, thisMonth with { From = lastMonth, GroupBy = ["diagnosisCode", "month"] });
        Assert.DoesNotContain(byMonth.Rows.Items, r => r.Keys[0] == "D00" && r.Values[Measure(byMonth, "visits")] == 2m);
        var compared = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.TopDiagnoses, thisMonth with { CompareTo = ReportCompareTo.PreviousPeriod });
        var d00 = compared.Rows.Items.Single(r => r.Keys[0] == "D00");
        Assert.Null(d00.PreviousValues![Measure(compared, "visits")]);
        Assert.Equal(0m, compared.PreviousTotals![Measure(compared, "visits")]);

        // The doctor sees only their own patients' codes; the other tenant sees only its own.
        var doctor = await RunAsync(tenant.Doctor.Client, HospitalReportKeys.TopDiagnoses, thisMonth);
        Assert.DoesNotContain(doctor.Rows.Items, r => r.Keys[0] == "C00");
        var otherAdmin = await RunAsync(other.TenantAdmin.Client, HospitalReportKeys.TopDiagnoses, thisMonth);
        Assert.Equal(new[] { "Z99" }, otherAdmin.Rows.Items.Select(r => r.Keys[0]));

        var drill = await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.TopDiagnoses}/drill-down",
            new ReportEndpoints.DrillDownRequest(From: now, To: now.AddMinutes(1), GroupBy: ["diagnosisCode"], GroupKeys: ["A00"]), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(drill, HttpStatusCode.BadRequest, "REPORT_QUERY_INVALID");
        var reception = await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.TopDiagnoses}/run", thisMonth, TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(reception, HttpStatusCode.Forbidden, "FORBIDDEN");
        var filtered = await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.TopDiagnoses}/run",
            thisMonth with { Filters = new() { ["doctorUserId"] = tenant.Doctor.UserId.ToString() } }, TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(filtered, HttpStatusCode.BadRequest, "REPORT_QUERY_INVALID");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audits = await db.AuditLogs.AsNoTracking()
            .Where(a => a.UserId == tenant.TenantAdmin.UserId && a.ActionType == AuditActionType.ReadClinicalAggregateReport)
            .ToListAsync();
        Assert.True(audits.Count >= 4);
        Assert.All(audits, a => Assert.Equal(tenant.TenantId, a.TenantId));
    }

    [Fact]
    public async Task Research_AppliesComplementarySuppression_SoAHiddenGroupCannotBeDerivedFromTheTotal()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var day = ScenarioHelper.FutureStart();

        // Online: 6 patients; walk-in: 3 patients. The walk-in cell is small, and showing online beside the total of 9
        // would reveal it, so both are hidden while the total stays visible.
        for (var i = 0; i < 6; i++)
            await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMinutes(i), BookingType.Online, specialty: "Cardiology");
        for (var i = 0; i < 3; i++)
            await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMinutes(10 + i), BookingType.WalkIn, specialty: "Dermatology");
        for (var i = 0; i < 7; i++)
            await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMinutes(20 + i), BookingType.Online, specialty: "Neurology");

        var query = new ReportEndpoints.RunReportRequest(From: day.AddMinutes(-5), To: day.AddMinutes(40), GroupBy: ["bookingType"]);
        var byType = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.Research, query);
        Assert.Equal(16m, byType.Totals[Measure(byType, "bookings")]);
        Assert.Equal(2, byType.SuppressedGroups);
        Assert.Empty(byType.Rows.Items);

        // Specialties: Dermatology (3) is hidden and Cardiology (6, the smallest visible) is hidden with it.
        var bySpecialty = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.Research, query with { GroupBy = ["specialty"] });
        Assert.Equal(new[] { "Neurology" }, bySpecialty.Rows.Items.Select(r => r.Keys[0]));
        Assert.Equal(2, bySpecialty.SuppressedGroups);

        // The range is widened to whole local months (task 26, M-04).
        var localStart = ReportPeriods.LocalDate(day.AddMinutes(-5), Cairo);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(localStart.Year, localStart.Month, 1), Cairo), bySpecialty.FromUtc);

        // Differencing (M-04): Neurology has 7 patients in this month and 2 in the next. A two-month range would show 9
        // and, minus the one-month figure, reveal the small month; so the group is hidden, and the total with it.
        for (var i = 0; i < 2; i++)
            await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMonths(1).AddMinutes(i), BookingType.Online, specialty: "Neurology");
        var twoMonths = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.Research,
            query with { To = day.AddMonths(1).AddMinutes(40), GroupBy = ["specialty"] });
        Assert.DoesNotContain(twoMonths.Rows.Items, r => r.Keys[0] == "Neurology");
        Assert.Null(twoMonths.Totals[Measure(twoMonths, "bookings")]);
        var dayGrain = await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.Research}/run",
            query with { GroupBy = ["day"] }, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, dayGrain.StatusCode);

        // A two-dimensional split hides complements in rows and columns as well.
        var split = await RunAsync(tenant.TenantAdmin.Client, HospitalReportKeys.Research, query with { GroupBy = ["specialty", "bookingType"] });
        Assert.DoesNotContain(split.Rows.Items, r => r.Keys[0] == "Dermatology");

        var drill = await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.Research}/drill-down",
            new ReportEndpoints.DrillDownRequest(From: day, To: day.AddHours(1), GroupBy: ["specialty"], GroupKeys: ["Neurology"]), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(drill, HttpStatusCode.BadRequest, "REPORT_QUERY_INVALID");

        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var platform = await superAdmin.PostAsJsonAsync($"/api/v1/reports/{HospitalReportKeys.Research}/run", query with { GroupBy = ["specialty"] }, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, platform.StatusCode);
    }

    [Fact]
    public async Task LegacyResearchAnalytics_SnapToWholeDays_AndHideTheComplementOfASmallGroup()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var day = ScenarioHelper.FutureStart();
        for (var i = 0; i < 6; i++)
            await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMinutes(i), BookingType.Online);
        for (var i = 0; i < 3; i++)
            await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddMinutes(10 + i), BookingType.WalkIn);

        var from = Uri.EscapeDataString(day.AddMinutes(-3).ToString("O"));
        var to = Uri.EscapeDataString(day.AddMinutes(30).ToString("O"));
        var response = await tenant.TenantAdmin.Client.GetAsync($"/api/v1/hospital-bookings/analytics/research?from={from}&to={to}");
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, raw);
        var analytics = (await response.Content.ReadFromJsonAsync<ResearchAnalyticsResponse>(TestAuthHelper.JsonOptions))!;

        Assert.Equal(new DateTimeOffset(day.UtcDateTime.Date, TimeSpan.Zero), analytics.FromUtc);
        Assert.Equal(new DateTimeOffset(day.UtcDateTime.Date.AddDays(1), TimeSpan.Zero), analytics.ToUtc);
        // Task 26 (M-04): the day holds a small walk-in group, so range figures are hidden (a range one day shorter would
        // otherwise reveal it by subtraction); the day row hides the complement of the small cell as before.
        Assert.Null(analytics.TotalBookings);
        Assert.Null(analytics.WalkInBookingsCount);
        Assert.Null(analytics.OnlineBookingsCount);
        Assert.Empty(analytics.BySpecialty);
        var dayRow = Assert.Single(analytics.DailyTrends);
        Assert.Equal(9, dayRow.BookingsCount);
        Assert.Null(dayRow.WalkInCount);
        Assert.Null(dayRow.OnlineCount);

        // A range without the small day publishes its figures again.
        for (var i = 0; i < 6; i++)
            await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day.AddDays(1).AddMinutes(i), BookingType.Online);
        var nextDayOnly = (await tenant.TenantAdmin.Client.GetFromJsonAsync<ResearchAnalyticsResponse>(
            $"/api/v1/hospital-bookings/analytics/research?from={Uri.EscapeDataString(day.AddDays(1).AddMinutes(-3).ToString("O"))}&to={Uri.EscapeDataString(day.AddDays(1).AddMinutes(30).ToString("O"))}",
            TestAuthHelper.JsonOptions))!;
        Assert.Equal(6, nextDayOnly.TotalBookings);
    }

    [Fact]
    public async Task LegacyResearchAnalytics_RefuseTheRemovedFilters_AndProtectDiagnosesWithComplementarySuppression()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var day = ScenarioHelper.FutureStart();
        var minute = 0;
        foreach (var (code, patients) in new[] { ("J20.9", 6), ("I10", 7), ("K29.7", 3) })
        {
            for (var i = 0; i < patients; i++)
            {
                var patientId = Guid.NewGuid();
                var booking = await SeedBookingAsync(tenant, tenant.Doctor.UserId, patientId, day.AddMinutes(minute++), BookingType.WalkIn, mutate: b => b.MarkCompleted());
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
                db.ClinicalVisits.Add(ClinicalVisit.Create(
                    booking.Id, tenant.CenterId, tenant.DepartmentId, patientId, tenant.Doctor.UserId, "Report Doctor", "InternalMedicine", null, "Diagnosis text", code, null, null));
                await db.SaveChangesAsync();
            }
        }

        var range = $"from={Uri.EscapeDataString(day.AddMinutes(-5).ToString("O"))}&to={Uri.EscapeDataString(day.AddHours(1).ToString("O"))}";
        foreach (var removed in new[] { $"hospitalCenterId={tenant.CenterId}", "specialty=InternalMedicine", "bookingType=WalkIn" })
        {
            await ScenarioHelper.AssertErrorAsync(await tenant.Doctor.Client.GetAsync($"/api/v1/hospital-bookings/analytics/research?{range}&{removed}"),
                HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }

        // K29.7 covers 3 patients on one day. Since task 26 (M-04) a diagnosis with a small day hides the whole diagnosis
        // list: a range one day shorter would otherwise reveal it by subtraction. The completed total stays (the day is large).
        var analytics = (await tenant.Doctor.Client.GetFromJsonAsync<ResearchAnalyticsResponse>($"/api/v1/hospital-bookings/analytics/research?{range}", TestAuthHelper.JsonOptions))!;
        Assert.Equal(16, analytics.CompletedVisitsCount);
        Assert.Empty(analytics.ByDiagnosis);
        Assert.True(analytics.SuppressedGroupsCount >= 3);
    }

    [Fact]
    public async Task Exports_RunAsynchronously_AreAuditedFormulaSafe_AndOnlyTheRequesterDownloads()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var day = ScenarioHelper.FutureStart();
        await SeedBookingAsync(tenant, tenant.Doctor.UserId, Guid.NewGuid(), day, BookingType.WalkIn, doctorName: "=HYPERLINK(\"x\")");

        var query = new ReportQueryInput { From = day.AddHours(-1), To = day.AddHours(1), GroupBy = ["doctor"] };
        var created = await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/v1/reports/{HospitalReportKeys.Bookings}/exports", new ReportEndpoints.CreateReportExportRequest(query, ReportFormat.Csv), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        var export = (await created.Content.ReadFromJsonAsync<ReportEndpoints.ReportExportResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Queued", export.Status);

        var early = await tenant.TenantAdmin.Client.GetAsync($"/api/v1/reports/exports/{export.Id}/download");
        await ScenarioHelper.AssertErrorAsync(early, HttpStatusCode.Conflict, "REPORT_EXPORT_NOT_READY");

        await ProcessExportsAsync();

        var ready = (await tenant.TenantAdmin.Client.GetFromJsonAsync<ReportEndpoints.ReportExportResponse>($"/api/v1/reports/exports/{export.Id}", TestAuthHelper.JsonOptions))!;
        Assert.Equal("Ready", ready.Status);
        Assert.Equal(1, ready.RowCount);

        var link = (await tenant.TenantAdmin.Client.GetFromJsonAsync<ReportEndpoints.ReportDownloadResponse>($"/api/v1/reports/exports/{export.Id}/download", TestAuthHelper.JsonOptions))!;
        var file = await _factory.CreateClient().GetAsync(link.Url);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        var csv = Encoding.UTF8.GetString(await file.Content.ReadAsByteArrayAsync());
        Assert.Contains("Doctor,Bookings", csv);
        Assert.Contains("'=HYPERLINK", csv);
        Assert.Contains("Total", csv);

        await ScenarioHelper.AssertErrorAsync(
            await other.TenantAdmin.Client.GetAsync($"/api/v1/reports/exports/{export.Id}"), HttpStatusCode.NotFound, "REPORT_EXPORT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(
            await tenant.Reception.Client.GetAsync($"/api/v1/reports/exports/{export.Id}/download"), HttpStatusCode.NotFound, "REPORT_EXPORT_NOT_FOUND");

        var pdfCreated = await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/v1/reports/{HospitalReportKeys.Bookings}/exports", new ReportEndpoints.CreateReportExportRequest(query, ReportFormat.Pdf), TestAuthHelper.JsonOptions);
        var pdfExport = (await pdfCreated.Content.ReadFromJsonAsync<ReportEndpoints.ReportExportResponse>(TestAuthHelper.JsonOptions))!;
        await ProcessExportsAsync();
        var pdfLink = (await tenant.TenantAdmin.Client.GetFromJsonAsync<ReportEndpoints.ReportDownloadResponse>($"/api/v1/reports/exports/{pdfExport.Id}/download", TestAuthHelper.JsonOptions))!;
        var pdf = await (await _factory.CreateClient().GetAsync(pdfLink.Url)).Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == export.Id.ToString() && a.ActionType == AuditActionType.ExportReport));

        // After the retention period the file is deleted and the link refused.
        var runner = scope.ServiceProvider.GetRequiredService<ReportJobRunner>();
        await runner.PurgeExpiredAsync(DateTimeOffset.UtcNow.AddDays(8), CancellationToken.None);
        var expired = await tenant.TenantAdmin.Client.GetAsync($"/api/v1/reports/exports/{export.Id}/download");
        await ScenarioHelper.AssertErrorAsync(expired, HttpStatusCode.Conflict, "REPORT_EXPORT_NOT_READY");
    }

    [Fact]
    public async Task SavedReportsAndSchedules_AreOwnedShareableAndDeliverLinksOnlyToAllowedRecipients()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();

        var save = await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/reports/saved", new ReportEndpoints.SaveReportRequest(
            HospitalReportKeys.Bookings, "Today's bookings", new ReportQueryInput { RelativePeriod = RelativePeriod.Today, GroupBy = ["status"] }, [Roles.Reception]),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, save.StatusCode);
        var saved = (await save.Content.ReadFromJsonAsync<ReportEndpoints.SavedReportResponse>(TestAuthHelper.JsonOptions))!;

        var receptionList = await tenant.Reception.Client.GetStringAsync("/api/v1/reports/saved");
        Assert.Contains(saved.Id.ToString(), receptionList);
        Assert.DoesNotContain(saved.Id.ToString(), await tenant.Doctor.Client.GetStringAsync("/api/v1/reports/saved"));
        Assert.DoesNotContain(saved.Id.ToString(), await other.Reception.Client.GetStringAsync("/api/v1/reports/saved"));
        await ScenarioHelper.AssertErrorAsync(
            await tenant.Reception.Client.PutAsJsonAsync($"/api/v1/reports/saved/{saved.Id}", new ReportEndpoints.SaveReportRequest(
                HospitalReportKeys.Bookings, "Taken over", new ReportQueryInput { RelativePeriod = RelativePeriod.Today }), TestAuthHelper.JsonOptions),
            HttpStatusCode.NotFound, "SAVED_REPORT_NOT_FOUND");

        var doctorSave = await tenant.Doctor.Client.PostAsJsonAsync("/api/v1/reports/saved", new ReportEndpoints.SaveReportRequest(
            HospitalReportKeys.Bookings, "Not mine to run", new ReportQueryInput { RelativePeriod = RelativePeriod.Today }), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(doctorSave, HttpStatusCode.Forbidden, "FORBIDDEN");

        var schedulePath = "/api/v1/reports/schedules";
        var doctorRecipient = await tenant.TenantAdmin.Client.PostAsJsonAsync(schedulePath, new ReportEndpoints.ReportScheduleRequest(
            saved.Id, ReportFrequency.Daily, "07:00", ReportFormat.Xlsx, [tenant.Reception.UserId, tenant.Doctor.UserId]), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(doctorRecipient, HttpStatusCode.BadRequest, "REPORT_RECIPIENT_NOT_ALLOWED");
        var foreignRecipient = await tenant.TenantAdmin.Client.PostAsJsonAsync(schedulePath, new ReportEndpoints.ReportScheduleRequest(
            saved.Id, ReportFrequency.Daily, "07:00", ReportFormat.Xlsx, [other.Reception.UserId]), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(foreignRecipient, HttpStatusCode.BadRequest, "REPORT_RECIPIENT_NOT_ALLOWED");
        var badWeekly = await tenant.TenantAdmin.Client.PostAsJsonAsync(schedulePath, new ReportEndpoints.ReportScheduleRequest(
            saved.Id, ReportFrequency.Weekly, "07:00", ReportFormat.Xlsx, [tenant.Reception.UserId]), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(badWeekly, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        var absolute = await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/reports/saved", new ReportEndpoints.SaveReportRequest(
            HospitalReportKeys.Bookings, "Fixed range", new ReportQueryInput { From = DateTimeOffset.UtcNow.AddDays(-2), To = DateTimeOffset.UtcNow }), TestAuthHelper.JsonOptions);
        var absoluteSaved = (await absolute.Content.ReadFromJsonAsync<ReportEndpoints.SavedReportResponse>(TestAuthHelper.JsonOptions))!;
        var fixedSchedule = await tenant.TenantAdmin.Client.PostAsJsonAsync(schedulePath, new ReportEndpoints.ReportScheduleRequest(
            absoluteSaved.Id, ReportFrequency.Daily, "07:00", ReportFormat.Csv, [tenant.Reception.UserId]), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(fixedSchedule, HttpStatusCode.BadRequest, "REPORT_QUERY_INVALID");

        var created = await tenant.TenantAdmin.Client.PostAsJsonAsync(schedulePath, new ReportEndpoints.ReportScheduleRequest(
            saved.Id, ReportFrequency.Daily, "07:00", ReportFormat.Xlsx, [tenant.Reception.UserId]), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var schedule = (await created.Content.ReadFromJsonAsync<ReportEndpoints.ReportScheduleResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Africa/Cairo", schedule.TimeZone);
        Assert.Equal(new TimeOnly(7, 0), TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(schedule.NextRunAtUtc, Cairo).DateTime));

        await ScenarioHelper.AssertErrorAsync(
            await other.TenantAdmin.Client.DeleteAsync($"{schedulePath}/{schedule.Id}"), HttpStatusCode.NotFound, "REPORT_SCHEDULE_NOT_FOUND");

        using (var scope = _factory.Services.CreateScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<ReportJobRunner>();
            await runner.RunDueSchedulesAsync(schedule.NextRunAtUtc.AddMinutes(1), CancellationToken.None);
        }

        await ProcessExportsAsync();

        var exports = await tenant.Reception.Client.GetFromJsonAsync<PagedList<ReportEndpoints.ReportExportResponse>>("/api/v1/reports/exports", TestAuthHelper.JsonOptions);
        var delivered = Assert.Single(exports!.Items, e => e.ScheduleId == schedule.Id);
        Assert.Equal("Ready", delivered.Status);
        Assert.Equal("Xlsx", delivered.Format);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var notification = await db.Notifications.AsNoTracking()
                .SingleAsync(n => n.RecipientUserId == tenant.Reception.UserId && n.Type == ReportJobRunner.ReportReadyType);
            Assert.Contains(delivered.Id.ToString(), notification.MetadataJson!);
            Assert.DoesNotContain("Confirmed", notification.Message);
            var stored = await db.ReportSchedules.AsNoTracking().SingleAsync(x => x.Id == schedule.Id);
            Assert.NotNull(stored.LastRunAtUtc);
            Assert.True(stored.NextRunAtUtc > schedule.NextRunAtUtc);
        }

        var deleted = await tenant.TenantAdmin.Client.DeleteAsync($"/api/v1/reports/saved/{saved.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.DoesNotContain(schedule.Id.ToString(), await tenant.TenantAdmin.Client.GetStringAsync(schedulePath));
    }

    [Fact]
    public async Task PlatformReports_AreForTheOwnerOnly_AndCarryNoPatientData()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        await SeedBookingAsync(tenant, tenant.Doctor.UserId, patient.PatientId, ScenarioHelper.FutureStart(), BookingType.Online);
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var now = DateTimeOffset.UtcNow;
        var query = new ReportEndpoints.RunReportRequest(From: now.AddDays(-60), To: now.AddDays(1));

        foreach (var key in new[] { CoreReportSource.SubscriptionRevenue, CoreReportSource.TenantUsage, CoreReportSource.Churn, CoreReportSource.Commission, CoreReportSource.Payouts })
        {
            var response = await superAdmin.PostAsJsonAsync($"/api/v1/reports/{key}/run", query, TestAuthHelper.JsonOptions);
            var raw = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{key}: {raw}");
            Assert.DoesNotContain(patient.PatientId.ToString(), raw);
            Assert.DoesNotContain(patient.UserId.ToString(), raw);
            Assert.DoesNotContain("Batch3 Patient", raw);
            Assert.DoesNotContain("@erp.local", raw);

            var denied = await tenant.TenantAdmin.Client.PostAsJsonAsync($"/api/v1/reports/{key}/run", query, TestAuthHelper.JsonOptions);
            await ScenarioHelper.AssertErrorAsync(denied, HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        var activity = await RunAsync(tenant.TenantAdmin.Client, CoreReportSource.BranchActivity, query with { From = now.AddDays(-1) });
        Assert.True(activity.Totals[Measure(activity, "sessions")] >= 1m);
        var foreign = await superAdmin.PostAsJsonAsync($"/api/v1/reports/{CoreReportSource.BranchActivity}/run", query, TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(foreign, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    private sealed class PagedList<T>
    {
        public List<T> Items { get; set; } = [];
        public int TotalCount { get; set; }
    }

    private static class HospitalReportKeys
    {
        public const string Bookings = "hospital.bookings";
        public const string WalkIns = "hospital.walk-ins";
        public const string Refunds = "hospital.refunds";
        public const string Revenue = "hospital.revenue";
        public const string TopDiagnoses = "hospital.top-diagnoses";
        public const string SlotUtilization = "hospital.slot-utilization";
        public const string MyPatients = "hospital.my-patients";
        public const string Research = "hospital.research";
    }

    private async Task ProcessExportsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var runner = scope.ServiceProvider.GetRequiredService<ReportJobRunner>();
        await runner.ProcessExportsAsync(50, DateTimeOffset.UtcNow, CancellationToken.None);
    }

    private static async Task<List<string>> CatalogKeysAsync(HttpClient client)
    {
        var catalog = await client.GetFromJsonAsync<ReportEndpoints.ReportCatalogResponse>("/api/v1/reports/catalog", TestAuthHelper.JsonOptions);
        return catalog!.Reports.Select(r => r.Key).ToList();
    }

    private static async Task<ReportRunResponse> RunAsync(HttpClient client, string key, ReportEndpoints.RunReportRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/reports/{key}/run", request, TestAuthHelper.JsonOptions);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{key}: {(int)response.StatusCode} {raw}");
        return (await response.Content.ReadFromJsonAsync<ReportRunResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static int Measure(ReportRunResponse report, string key) => report.Measures.ToList().FindIndex(m => m.Key == key);

    private static decimal? Value(ReportRunResponse report, string groupKey, string measure)
        => report.Rows.Items.Single(r => r.Keys[0] == groupKey).Values[Measure(report, measure)];

    private async Task<HospitalBooking> SeedBookingAsync(
        TenantScenario tenant,
        Guid doctorUserId,
        Guid patientId,
        DateTimeOffset start,
        BookingType type,
        string specialty = "InternalMedicine",
        decimal fee = 100m,
        string doctorName = "Report Doctor",
        Action<HospitalBooking>? mutate = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var booking = HospitalBooking.Create(
            $"RPT-{Guid.NewGuid():N}",
            tenant.CenterId,
            tenant.DepartmentId,
            null,
            patientId,
            doctorUserId,
            doctorName,
            specialty,
            type,
            BookingPriority.Normal,
            type == BookingType.Online ? BookingPaymentMethod.OnlineGateway : BookingPaymentMethod.Cash,
            fee,
            "EGP",
            start,
            start.AddMinutes(30),
            1);
        mutate?.Invoke(booking);
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return booking;
    }

    private async Task SeedVisitAsync(TenantScenario tenant, Guid doctorUserId, Guid patientId, string? diagnosisCode, DateTimeOffset? completedAt = null)
    {
        var booking = await SeedBookingAsync(tenant, doctorUserId, patientId, ScenarioHelper.FutureStart(), BookingType.WalkIn, mutate: b => b.MarkCompleted());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var visit = ClinicalVisit.Create(
            booking.Id, tenant.CenterId, tenant.DepartmentId, patientId, doctorUserId, "Report Doctor", "InternalMedicine", null, "Diagnosis text", diagnosisCode, null, null);
        db.ClinicalVisits.Add(visit);
        await db.SaveChangesAsync();
        if (completedAt is { } at)
        {
            await db.ClinicalVisits.Where(v => v.Id == visit.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(v => v.CompletedAtUtc, at).SetProperty(v => v.VisitedAtUtc, at));
        }
    }
}
