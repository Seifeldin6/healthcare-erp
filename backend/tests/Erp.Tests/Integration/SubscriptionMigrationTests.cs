using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace Erp.Tests.Integration;

// Runs the Core migrations on a database of its own: legacy tenants are written with the old subscription columns at
// the migration before billing, then the billing migration copies them into the subscription aggregate.
[Collection("IntegrationTests")]
public class SubscriptionMigrationTests
{
    private const string MigrationBeforeBilling = "20261211212656_LegalDocumentsAndPatientConsents";

    private readonly ErpTestWebApplicationFactory _factory;

    public SubscriptionMigrationTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task BillingMigration_CopiesTheOldTenantSubscriptionFields_AndDropsThem()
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
                await db.GetService<IMigrator>().MigrateAsync(MigrationBeforeBilling);

            var active = Guid.NewGuid();
            var openEnded = Guid.NewGuid();
            var suspended = Guid.NewGuid();
            var pending = Guid.NewGuid();
            var noModules = Guid.NewGuid();
            var expiry = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);
            await ExecuteAsync(target.ConnectionString, $"""
                INSERT INTO core.tenants ("Id", "Name", "TenantType", "SubscriptionPlan", "SubscriptionStatus", "EnabledModulesJson", "IsActive", "RefundApprovalMode", "SubscriptionExpiresAtUtc", "CreatedAtUtc", "CreatedAt", "UpdatedAt", "IsDeleted")
                VALUES
                  ('{active}', 'Active', 'Hospital', 'Pro', 'Active', '["Core","HospitalBookings","Consultations"]', true, 'AdminOnly', '{expiry:O}', now(), now(), now(), false),
                  ('{openEnded}', 'Open', 'Clinic', 'Enterprise', 'Active', '["Core","HospitalBookings"]', true, 'AdminOnly', NULL, now(), now(), now(), false),
                  ('{suspended}', 'Suspended', 'Hospital', 'Basic', 'Suspended', '["Core","Consultations"]', true, 'AdminOnly', '{expiry:O}', now(), now(), now(), false),
                  ('{pending}', 'Pending', 'Clinic', 'Basic', 'Pending', '["Core","HospitalBookings"]', true, 'AdminOnly', NULL, now(), now(), now(), false),
                  ('{noModules}', 'Empty', 'Clinic', 'Basic', 'Active', '[]', true, 'AdminOnly', '{expiry:O}', now(), now(), now(), false);
                """);

            await using (var db = new CoreDbContext(options))
            {
                await db.Database.MigrateAsync();

                var plans = await db.TenantPlans.AsNoTracking().OrderBy(p => p.Code).Select(p => p.Code).ToListAsync();
                Assert.Equal(["Basic", "Enterprise", "Pro"], plans);

                var subscriptions = await db.TenantSubscriptions.AsNoTracking().Include(s => s.Modules).ToDictionaryAsync(s => s.TenantId);
                Assert.Equal(5, subscriptions.Count);

                var activeSub = subscriptions[active];
                Assert.Equal(TenantPlan.ProPlanId, activeSub.PlanId);
                Assert.Equal(["Consultations", "HospitalBookings"], activeSub.Modules.Select(m => m.ModuleName).OrderBy(m => m).ToList());
                Assert.All(activeSub.Modules, m =>
                {
                    Assert.Equal(SubscriptionModuleState.Active, m.State);
                    Assert.Equal(expiry, m.PaidThroughUtc);
                    Assert.Equal(expiry, m.ManualPaidThroughUtc);
                    Assert.False(m.IsLegacyOpenEnded);
                    Assert.Null(m.AgreedPrice);
                    Assert.NotNull(m.ActivatedAtUtc);
                });

                var openSub = subscriptions[openEnded];
                Assert.Equal(TenantPlan.EnterprisePlanId, openSub.PlanId);
                var openModule = Assert.Single(openSub.Modules);
                Assert.True(openModule.IsLegacyOpenEnded);
                Assert.Null(openModule.PaidThroughUtc);

                var suspendedSub = subscriptions[suspended];
                Assert.True(suspendedSub.IsSuspended);
                Assert.Equal(SubscriptionModuleState.Suspended, Assert.Single(suspendedSub.Modules).State);

                var pendingModule = Assert.Single(subscriptions[pending].Modules);
                Assert.Equal(SubscriptionModuleState.Pending, pendingModule.State);
                Assert.Null(pendingModule.ActivatedAtUtc);

                Assert.Equal("HospitalBookings", Assert.Single(subscriptions[noModules].Modules).ModuleName);
            }

            await using var connection = new NpgsqlConnection(target.ConnectionString);
            await connection.OpenAsync();
            await using var columns = new NpgsqlCommand(
                "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'core' AND table_name = 'tenants' AND column_name IN ('SubscriptionPlan', 'SubscriptionStatus', 'SubscriptionExpiresAtUtc', 'EnabledModulesJson')",
                connection);
            Assert.Equal(0L, (long)(await columns.ExecuteScalarAsync())!);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteAsync(server.ConnectionString, $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)");
        }
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
