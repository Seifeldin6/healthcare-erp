using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Data.Migrations;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Handlers;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Data.Migrations;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Erp.Tests.Integration;

// A file at a tenant (walk-in or desk registration) no longer grants cross-tenant history: Grandfathered approvals are
// retired, while approvals from an online booking (SelfBooked) or from the app (App) stay, and a tenant the patient booked
// online before the approvals existed is approved again as SelfBooked, unless the patient revoked it in the app.
[Collection("IntegrationTests")]
public class GrandfatheredHistoryAccessTests
{
    private const string MigrationBefore = "20261212102143_PatientSummaryMergeEntries";
    private const string BackfillEventType = "Erp.SharedKernel.Events.SelfBookedApprovalBackfillIntegrationEvent, Erp.SharedKernel";
    private readonly ErpTestWebApplicationFactory _factory;

    public GrandfatheredHistoryAccessTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Migration_RetiresGrandfatheredRows_KeepsAppAndSelfBooked_AndTheBackfillRespectsThePatientsRevocation()
    {
        var server = new NpgsqlConnectionStringBuilder(_factory.ConnectionString) { Database = "postgres", Pooling = false };
        var databaseName = $"HealthcareErp_test_migration_{Guid.NewGuid():N}";
        await ExecuteAsync(server.ConnectionString, $"CREATE DATABASE \"{databaseName}\" TEMPLATE template0");
        try
        {
            var target = new NpgsqlConnectionStringBuilder(_factory.ConnectionString) { Database = databaseName, Pooling = false };
            var options = new DbContextOptionsBuilder<CoreDbContext>()
                .UseNpgsql(target.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "core"))
                .Options;
            await using (var db = new CoreDbContext(options))
                await db.GetService<IMigrator>().MigrateAsync(MigrationBefore);

            var walkInOnly = Pair();
            var walkInBookedOnline = Pair();
            var bookedBeforeMigrationRan = Pair();
            var revokedByPatient = Pair();
            var app = Pair();
            var selfBooked = Pair();
            var patientUser = Guid.NewGuid();
            var revokedAt = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
            await ExecuteAsync(target.ConnectionString, $"""
                INSERT INTO core.patient_tenant_history_approvals
                    ("Id", "PatientId", "TenantId", "Source", "GrantedAtUtc", "GrantedByUserId", "RevokedAtUtc", "RevokedByUserId", "CreatedAt", "UpdatedAt", "CreatedBy", "IsDeleted")
                VALUES
                  ('{walkInOnly.Id}', '{walkInOnly.PatientId}', '{walkInOnly.TenantId}', 'Grandfathered', now(), NULL, NULL, NULL, now(), now(), 'migration', false),
                  ('{walkInBookedOnline.Id}', '{walkInBookedOnline.PatientId}', '{walkInBookedOnline.TenantId}', 'Grandfathered', now(), NULL, NULL, NULL, now(), now(), 'migration', false),
                  ('{bookedBeforeMigrationRan.Id}', '{bookedBeforeMigrationRan.PatientId}', '{bookedBeforeMigrationRan.TenantId}', 'Grandfathered', now(), NULL, NULL, NULL, now(), now(), 'migration', false),
                  ('{revokedByPatient.Id}', '{revokedByPatient.PatientId}', '{revokedByPatient.TenantId}', 'Grandfathered', now(), NULL, '{revokedAt:O}', '{patientUser}', now(), now(), 'migration', false),
                  ('{app.Id}', '{app.PatientId}', '{app.TenantId}', 'App', now(), '{patientUser}', NULL, NULL, now(), now(), NULL, false),
                  ('{selfBooked.Id}', '{selfBooked.PatientId}', '{selfBooked.TenantId}', 'SelfBooked', now(), '{patientUser}', NULL, NULL, now(), now(), NULL, false);
                """);

            // The backfill event of a tenant booked online may be delivered before the Core migration runs
            await BackfillAsync(options, bookedBeforeMigrationRan);

            await using (var db = new CoreDbContext(options))
                await db.Database.MigrateAsync();

            await using (var db = new CoreDbContext(options))
            {
                var rows = await db.PatientTenantHistoryApprovals.AsNoTracking().ToListAsync();

                var retired = rows.Single(r => r.Id == walkInOnly.Id);
                Assert.NotNull(retired.RevokedAtUtc);
                Assert.Null(retired.RevokedByUserId);
                Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == walkInOnly.Id.ToString() && a.ActionType == AuditActionType.RevokeTenantHistoryAccess && a.UserId == null));
                Assert.NotNull(rows.Single(r => r.Id == walkInBookedOnline.Id).RevokedAtUtc);

                var byPatient = rows.Single(r => r.Id == revokedByPatient.Id);
                Assert.Equal(revokedAt, byPatient.RevokedAtUtc);
                Assert.Equal(patientUser, byPatient.RevokedByUserId);
                Assert.False(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == revokedByPatient.Id.ToString()));

                Assert.True(rows.Single(r => r.Id == app.Id).IsActive);
                Assert.True(rows.Single(r => r.Id == selfBooked.Id).IsActive);

                var early = rows.Where(r => r.PatientId == bookedBeforeMigrationRan.PatientId && r.TenantId == bookedBeforeMigrationRan.TenantId).ToList();
                Assert.Equal(PatientTenantHistoryApproval.SourceSelfBooked, Assert.Single(early, r => r.IsActive).Source);
                var earlyGrandfathered = early.Single(r => r.Source == PatientTenantHistoryApproval.SourceGrandfathered);
                Assert.False(earlyGrandfathered.IsActive);

                // The row the handler closed before the migration ran is audited like the rows the migration closes
                var earlyRevocation = await db.AuditLogs.AsNoTracking().SingleAsync(a =>
                    a.EntityId == earlyGrandfathered.Id.ToString() && a.ActionType == AuditActionType.RevokeTenantHistoryAccess);
                Assert.Null(earlyRevocation.UserId);
                Assert.Equal(bookedBeforeMigrationRan.TenantId, earlyRevocation.TenantId);
                Assert.StartsWith("Grandfathered access retired", earlyRevocation.Reason);
            }

            // After the migration the backfill approves the tenant booked online, never the one the patient revoked, and
            // leaves an existing approval alone; a redelivered event changes nothing
            var again = new SelfBookedApprovalBackfillIntegrationEvent(walkInBookedOnline.PatientId, walkInBookedOnline.TenantId);
            await BackfillAsync(options, again);
            await BackfillAsync(options, again);
            await BackfillAsync(options, revokedByPatient);
            await BackfillAsync(options, app);
            await BackfillAsync(options, selfBooked);

            await using (var db = new CoreDbContext(options))
            {
                var rows = await db.PatientTenantHistoryApprovals.AsNoTracking().ToListAsync();
                var restored = Assert.Single(rows, r => r.PatientId == walkInBookedOnline.PatientId && r.IsActive);
                Assert.Equal(PatientTenantHistoryApproval.SourceSelfBooked, restored.Source);
                Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == restored.Id.ToString() && a.ActionType == AuditActionType.GrantTenantHistoryAccess));
                Assert.DoesNotContain(rows, r => r.PatientId == revokedByPatient.PatientId && r.IsActive);
                Assert.Equal(PatientTenantHistoryApproval.SourceApp, Assert.Single(rows, r => r.PatientId == app.PatientId).Source);
                Assert.Single(rows, r => r.PatientId == selfBooked.PatientId);
                Assert.DoesNotContain(rows, r => r.PatientId == walkInOnly.PatientId && r.IsActive);
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteAsync(server.ConnectionString, $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)");
        }
    }

    [Fact]
    public async Task BookingsBackfill_ApprovesOnlyTenantsBookedOnline_NotWalkInsOrUnpaidHolds()
    {
        var s = new ScenarioHelper(_factory);
        var online = await s.ProvisionTenantAsync();
        var paidThenCancelled = await s.ProvisionTenantAsync();
        var walkIn = await s.ProvisionTenantAsync();
        var unpaidHold = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var revoker = await s.RegisterPatientAsync();

        await ScenarioHelper.BookOnlineAsync(patient.Client, await SlotAsync(online));
        await s.CreateRefundPendingPaymentAsync(patient.Client, await SlotAsync(paidThenCancelled));
        Assert.Equal(HttpStatusCode.Created, (await walkIn.Reception.Client.PostAsJsonAsync("/api/v1/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, await SlotAsync(walkIn)), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsync($"/api/v1/hospital-bookings/schedules/slots/{await SlotAsync(unpaidHold)}/hold", null)).StatusCode);
        await s.OpenFileAsync(walkIn.TenantId, patient.PatientId);
        await s.OpenFileAsync(unpaidHold.TenantId, patient.PatientId);

        await ScenarioHelper.BookOnlineAsync(revoker.Client, await SlotAsync(online));
        Assert.Equal(HttpStatusCode.OK, (await revoker.Client.PostAsync($"/api/v1/core/patients/me/history-access/{online.TenantId}/revoke", null)).StatusCode);

        // The state before approvals existed: every tenant with a file had a Grandfathered row, the online ones included
        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await core.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE core.patient_tenant_history_approvals SET "Source" = 'Grandfathered', "GrantedByUserId" = NULL WHERE "PatientId" = {patient.PatientId}
                """);
            foreach (var tenantId in new[] { walkIn.TenantId, unpaidHold.TenantId })
                await core.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO core.patient_tenant_history_approvals ("Id", "PatientId", "TenantId", "Source", "GrantedAtUtc", "CreatedAt", "UpdatedAt", "CreatedBy", "IsDeleted")
                    VALUES ({Guid.NewGuid()}, {patient.PatientId}, {tenantId}, 'Grandfathered', now(), now(), now(), 'migration', false)
                    """);
            Assert.Equal(4, await core.PatientTenantHistoryApprovals.CountAsync(a => a.PatientId == patient.PatientId && a.RevokedAtUtc == null));

            await core.Database.ExecuteSqlRawAsync(RetireGrandfatheredHistoryApprovals.Sql);
            Assert.False(await core.PatientTenantHistoryApprovals.AnyAsync(a => a.PatientId == patient.PatientId && a.RevokedAtUtc == null));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var bookings = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            await bookings.Database.ExecuteSqlRawAsync(BackfillSelfBookedApprovalsFromOnlineBookings.Sql);
            var queued = await bookings.Database.SqlQuery<BackfillRow>($"""
                SELECT ("Payload"::jsonb ->> 'PatientId')::uuid AS "PatientId", ("Payload"::jsonb ->> 'TenantId')::uuid AS "TenantId"
                FROM hospital_bookings.outbox_messages
                WHERE "EventType" = {BackfillEventType} AND "Status" = 'Pending'
                """).ToListAsync();
            var mine = queued.Where(q => q.PatientId == patient.PatientId).Select(q => q.TenantId).OrderBy(t => t).ToList();
            Assert.Equal(new[] { online.TenantId, paidThenCancelled.TenantId }.OrderBy(t => t).ToList(), mine);
            Assert.Equal([online.TenantId], queued.Where(q => q.PatientId == revoker.PatientId).Select(q => q.TenantId).ToList());

            // Other tests' patients are not this test's business
            await bookings.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hospital_bookings.outbox_messages
                WHERE "EventType" = {BackfillEventType} AND "Status" = 'Pending'
                  AND ("Payload"::jsonb ->> 'PatientId')::uuid NOT IN ({patient.PatientId}, {revoker.PatientId})
                """);
        }

        for (var round = 0; round < 20; round++)
        {
            using var scope = _factory.Services.CreateScope();
            if (await scope.ServiceProvider.GetRequiredService<IIntegrationEventDispatcher>().DispatchDueAsync(CancellationToken.None) == 0)
                break;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var active = await core.PatientTenantHistoryApprovals.AsNoTracking()
                .Where(a => (a.PatientId == patient.PatientId || a.PatientId == revoker.PatientId) && a.RevokedAtUtc == null)
                .ToListAsync();
            Assert.Equal(new[] { online.TenantId, paidThenCancelled.TenantId }.OrderBy(t => t).ToList(),
                active.Where(a => a.PatientId == patient.PatientId).Select(a => a.TenantId).OrderBy(t => t).ToList());
            Assert.All(active, a => Assert.Equal(PatientTenantHistoryApproval.SourceSelfBooked, a.Source));
            Assert.DoesNotContain(active, a => a.PatientId == revoker.PatientId);

            var gate = scope.ServiceProvider.GetRequiredService<ICrossTenantHistoryGate>();
            Assert.True((await gate.EvaluateAsync(patient.PatientId, online.TenantId)).TenantApproved);
            Assert.False((await gate.EvaluateAsync(patient.PatientId, walkIn.TenantId)).TenantApproved);
            Assert.False((await gate.EvaluateAsync(patient.PatientId, unpaidHold.TenantId)).TenantApproved);
            Assert.False((await gate.EvaluateAsync(revoker.PatientId, online.TenantId)).TenantApproved);
        }

        var listed = await patient.Client.GetFromJsonAsync<List<Erp.Modules.Core.Endpoints.HistoryAccessEndpoints.HistoryAccessApprovalResponse>>(
            "/api/v1/core/patients/me/history-access", TestAuthHelper.JsonOptions);
        Assert.Contains(listed!, a => a.TenantId == walkIn.TenantId && a.Source == "Grandfathered" && !a.IsActive);
        Assert.Contains(listed!, a => a.TenantId == online.TenantId && a.Source == "SelfBooked" && a.IsActive);
    }

    private sealed record BackfillRow(Guid PatientId, Guid TenantId);

    private sealed record ApprovalPair(Guid Id, Guid PatientId, Guid TenantId)
    {
        public static implicit operator SelfBookedApprovalBackfillIntegrationEvent(ApprovalPair pair) => new(pair.PatientId, pair.TenantId);
    }

    private static ApprovalPair Pair() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static async Task BackfillAsync(DbContextOptions<CoreDbContext> options, SelfBookedApprovalBackfillIntegrationEvent backfill)
    {
        await using var db = new CoreDbContext(options);
        await new SelfBookedApprovalBackfillHandler(db).Handle(backfill, CancellationToken.None);
    }

    private static async Task<Guid> SlotAsync(TenantScenario tenant)
        => (await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1))[0].Id;

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
