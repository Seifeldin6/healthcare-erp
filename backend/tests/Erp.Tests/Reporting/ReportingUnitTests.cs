using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Reporting;
using Erp.Modules.HospitalBookings.Data;
using Erp.SharedKernel.Reporting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Erp.Tests.Reporting;

public class ReportingUnitTests
{
    private static readonly TimeZoneInfo Cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");

    [Fact]
    public void OneDimension_HidesASmallCellTogetherWithTheSmallestVisibleCell()
    {
        var hidden = SmallCellSuppression.OneDimension(new Dictionary<string, int> { ["a"] = 3, ["b"] = 6, ["c"] = 9 }, 18, 5);

        Assert.Equal(new[] { "a", "b" }, hidden.Where(h => h != SmallCellSuppression.Total).OrderBy(h => h));
    }

    [Fact]
    public void OneDimension_LeavesEverythingVisibleWhenNoCellIsSmall_AndHidesAllWhenTheTotalIsSmall()
    {
        Assert.Empty(SmallCellSuppression.OneDimension(new Dictionary<string, int> { ["a"] = 5, ["b"] = 6 }, 11, 5));

        var all = SmallCellSuppression.OneDimension(new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }, 3, 5);
        Assert.Contains("a", all);
        Assert.Contains("b", all);
        Assert.Contains(SmallCellSuppression.Total, all);
    }

    [Fact]
    public void TwoDimensions_NeverLeaveExactlyOneHiddenCellInARowOrColumn()
    {
        var cells = new Dictionary<(string Row, string Column), int>
        {
            [("x", "online")] = 8,
            [("x", "walkin")] = 2,
            [("y", "online")] = 7,
            [("y", "walkin")] = 6,
            [("z", "online")] = 9
        };
        var rows = new Dictionary<string, int> { ["x"] = 10, ["y"] = 13, ["z"] = 9 };
        var columns = new Dictionary<string, int> { ["online"] = 24, ["walkin"] = 8 };

        var hidden = SmallCellSuppression.TwoDimensions(cells, rows, columns, 32, 5);

        Assert.Contains(("x", "walkin"), hidden);
        foreach (var row in rows.Keys)
            Assert.NotEqual(1, cells.Keys.Count(c => c.Row == row && hidden.Contains(c)));
        foreach (var column in columns.Keys)
            Assert.NotEqual(1, cells.Keys.Count(c => c.Column == column && hidden.Contains(c)));
    }

    [Fact]
    public void TwoDimensions_HideACellWhenItsRowTotalIsHiddenByTheCoarserTable()
    {
        // Row "b" is hidden as the complement of row "a" in the one-dimensional table; showing all of b's cells would
        // reveal it, so one of them is hidden too.
        var cells = new Dictionary<(string Row, string Column), int> { [("a", "p")] = 3, [("b", "p")] = 6, [("c", "p")] = 20 };
        var rows = new Dictionary<string, int> { ["a"] = 3, ["b"] = 6, ["c"] = 20 };
        var columns = new Dictionary<string, int> { ["p"] = 29 };

        var hidden = SmallCellSuppression.TwoDimensions(cells, rows, columns, 29, 5);

        Assert.Contains(("a", "p"), hidden);
        Assert.Contains(("b", "p"), hidden);
        Assert.DoesNotContain(("c", "p"), hidden);
    }

    [Fact]
    public void Align_WidensToWholeLocalDaysAndMonths()
    {
        var from = new DateTimeOffset(2026, 3, 10, 13, 15, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 3, 12, 9, 0, 0, TimeSpan.Zero);

        var (dayFrom, dayTo) = ReportPeriods.Align(from, to, ReportPeriodAlignment.Day, Cairo);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 3, 10), Cairo), dayFrom);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 3, 13), Cairo), dayTo);

        var (monthFrom, monthTo) = ReportPeriods.Align(from, to, ReportPeriodAlignment.Month, Cairo);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 3, 1), Cairo), monthFrom);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 4, 1), Cairo), monthTo);

        var (previousFrom, previousTo) = ReportPeriods.Shift(monthFrom, monthTo, ReportCompareTo.PreviousPeriod, ReportPeriodAlignment.Month, Cairo);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 2, 1), Cairo), previousFrom);
        Assert.Equal(monthFrom, previousTo);

        var (lastYearFrom, _) = ReportPeriods.Shift(monthFrom, monthTo, ReportCompareTo.SamePeriodLastYear, ReportPeriodAlignment.Month, Cairo);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2025, 3, 1), Cairo), lastYearFrom);
    }

    [Fact]
    public void RelativePeriods_FollowTheLocalCalendar()
    {
        // 23:30 UTC on 31 January is already 1 February in Cairo.
        var now = new DateTimeOffset(2026, 1, 31, 23, 30, 0, TimeSpan.Zero);

        var (todayFrom, todayTo) = ReportPeriods.Resolve(RelativePeriod.Today, now, Cairo);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 2, 1), Cairo), todayFrom);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 2, 2), Cairo), todayTo);

        var (lastMonthFrom, lastMonthTo) = ReportPeriods.Resolve(RelativePeriod.LastMonth, now, Cairo);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 1, 1), Cairo), lastMonthFrom);
        Assert.Equal(ReportPeriods.StartOfDay(new DateOnly(2026, 2, 1), Cairo), lastMonthTo);

        var (weekFrom, _) = ReportPeriods.Resolve(RelativePeriod.ThisWeek, now, Cairo);
        Assert.Equal(DayOfWeek.Monday, TimeZoneInfo.ConvertTime(weekFrom, Cairo).DayOfWeek);
    }

    [Fact]
    public void ScheduleCalendar_FindsTheNextLocalOccurrence()
    {
        var after = new DateTimeOffset(2026, 5, 6, 10, 0, 0, TimeSpan.Zero);

        var daily = ReportScheduleCalendar.Next(ReportFrequency.Daily, new TimeOnly(7, 0), null, null, after, Cairo);
        Assert.Equal(ReportPeriods.AtLocalTime(new DateOnly(2026, 5, 7), new TimeOnly(7, 0), Cairo), daily);

        var weekly = ReportScheduleCalendar.Next(ReportFrequency.Weekly, new TimeOnly(7, 0), (int)DayOfWeek.Sunday, null, after, Cairo);
        Assert.Equal(DayOfWeek.Sunday, TimeZoneInfo.ConvertTime(weekly, Cairo).DayOfWeek);
        Assert.True(weekly > after);

        var monthly = ReportScheduleCalendar.Next(ReportFrequency.Monthly, new TimeOnly(6, 30), null, 1, after, Cairo);
        Assert.Equal(ReportPeriods.AtLocalTime(new DateOnly(2026, 6, 1), new TimeOnly(6, 30), Cairo), monthly);
    }

    [Fact]
    public void ReportingContexts_UseTheReplicaConnectionWhenConfigured()
    {
        static IReportingDbContextFactory<HospitalBookingsDbContext> Factory(string? replica)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = "Host=primary.example;Database=erp",
                    ["ConnectionStrings:ReportingReplica"] = replica
                })
                .Build();
            var services = new ServiceCollection().BuildServiceProvider();
            return new ReportingDbContextFactory<HospitalBookingsDbContext>(services, configuration, Options.Create(new ReportingOptions { CommandTimeoutSeconds = 45 }));
        }

        var withReplica = Factory("Host=replica.example;Database=erp");
        using (var db = withReplica.CreateDbContext())
        {
            Assert.True(withReplica.UsesReplica);
            Assert.Contains("replica.example", db.Database.GetConnectionString());
            Assert.Equal(45, db.Database.GetCommandTimeout());
        }

        var primaryOnly = Factory(null);
        using var primary = primaryOnly.CreateDbContext();
        Assert.False(primaryOnly.UsesReplica);
        Assert.Contains("primary.example", primary.Database.GetConnectionString());
    }

    [Fact]
    public void ExportTable_HasDimensionAndMeasureColumns_AndATotalRow()
    {
        var report = new ReportRunResponse(
            "hospital.bookings", "Bookings", "Operational", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1), "Africa/Cairo",
            "PreviousPeriod", DateTimeOffset.UnixEpoch.AddDays(-1), DateTimeOffset.UnixEpoch,
            [new ReportColumn("status", "Booking status", "dimension", null)],
            [new ReportColumn("bookings", "Bookings", "Count", null)],
            [3m], [2m], false, null, 0, "EGP", DateTimeOffset.UnixEpoch,
            Erp.SharedKernel.Pagination.PagedResult<ReportRow>.Create([new ReportRow(["Completed"], ["Completed"], [3m], [2m])], 1, 1, 1));

        var table = ReportFileRenderer.BuildTable(report);

        Assert.Equal(new[] { "Booking status", "Bookings", "Bookings (previous period)" }, table.Columns);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("Total", table.Rows[^1][0]);
        Assert.Equal(3m, table.Rows[^1][1]);
    }
}
