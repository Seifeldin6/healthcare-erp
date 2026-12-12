using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlatformBillingAndModuleGating : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HiddenAtUtc",
                schema: "core",
                table: "stored_files",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PurgedAtUtc",
                schema: "core",
                table: "stored_files",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "module_prices",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ModuleName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BillingPeriod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EffectiveFromUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    EffectiveToUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    SetByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_module_prices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "subscription_payments",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountReceived = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReceivedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    Reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RecordedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    VoidReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    VoidedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    VoidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscription_payments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_subscription_payments_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_plans",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    StorageQuotaBytes = table.Column<long>(type: "bigint", nullable: true),
                    UploadsPerMinutePerTenant = table.Column<int>(type: "integer", nullable: true),
                    UploadsPerMinutePerUser = table.Column<int>(type: "integer", nullable: true),
                    MaxBranches = table.Column<int>(type: "integer", nullable: true),
                    MaxActiveStaff = table.Column<int>(type: "integer", nullable: true),
                    MaxBeds = table.Column<int>(type: "integer", nullable: true),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_plans", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "subscription_payment_lines",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubscriptionPaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ModuleName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BillingPeriod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PeriodsCount = table.Column<int>(type: "integer", nullable: false),
                    ListAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    AgreedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CoversFromUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CoversToUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscription_payment_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_subscription_payment_lines_subscription_payments_Subscripti~",
                        column: x => x.SubscriptionPaymentId,
                        principalSchema: "core",
                        principalTable: "subscription_payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_subscriptions",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsSuspended = table.Column<bool>(type: "boolean", nullable: false),
                    SuspendedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_subscriptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tenant_subscriptions_tenant_plans_PlanId",
                        column: x => x.PlanId,
                        principalSchema: "core",
                        principalTable: "tenant_plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_subscriptions_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_subscription_modules",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ModuleName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BillingPeriod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ListPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    AgreedPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PaidThroughUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    ManualPaidThroughUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    IsLegacyOpenEnded = table.Column<bool>(type: "boolean", nullable: false),
                    ActivatedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    RemovedAtUtc = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    LastReminderStage = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_subscription_modules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tenant_subscription_modules_tenant_subscriptions_TenantSubs~",
                        column: x => x.TenantSubscriptionId,
                        principalSchema: "core",
                        principalTable: "tenant_subscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stored_files_HiddenAtUtc",
                schema: "core",
                table: "stored_files",
                column: "HiddenAtUtc",
                filter: "\"HiddenAtUtc\" IS NOT NULL AND \"PurgedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_module_prices_ModuleName_BillingPeriod_EffectiveFromUtc",
                schema: "core",
                table: "module_prices",
                columns: new[] { "ModuleName", "BillingPeriod", "EffectiveFromUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_module_prices_current",
                schema: "core",
                table: "module_prices",
                columns: new[] { "ModuleName", "BillingPeriod" },
                unique: true,
                filter: "\"EffectiveToUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_payment_lines_SubscriptionPaymentId_ModuleName",
                schema: "core",
                table: "subscription_payment_lines",
                columns: new[] { "SubscriptionPaymentId", "ModuleName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_subscription_payments_Status_ReceivedAtUtc",
                schema: "core",
                table: "subscription_payments",
                columns: new[] { "Status", "ReceivedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_subscription_payments_TenantId_ReceivedAtUtc",
                schema: "core",
                table: "subscription_payments",
                columns: new[] { "TenantId", "ReceivedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_plans_Code",
                schema: "core",
                table: "tenant_plans",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_tenant_plans_one_default",
                schema: "core",
                table: "tenant_plans",
                column: "IsDefault",
                unique: true,
                filter: "\"IsDefault\" = true");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_subscription_modules_State_PaidThroughUtc",
                schema: "core",
                table: "tenant_subscription_modules",
                columns: new[] { "State", "PaidThroughUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_subscription_modules_TenantSubscriptionId_ModuleName",
                schema: "core",
                table: "tenant_subscription_modules",
                columns: new[] { "TenantSubscriptionId", "ModuleName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_subscriptions_PlanId",
                schema: "core",
                table: "tenant_subscriptions",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_subscriptions_TenantId",
                schema: "core",
                table: "tenant_subscriptions",
                column: "TenantId",
                unique: true);

            // The old SubscriptionPlan values become three plans whose empty limits mean the platform Media:* defaults.
            migrationBuilder.Sql("""
                INSERT INTO core.tenant_plans ("Id", "Code", "Name", "IsDefault", "CreatedAt", "UpdatedAt", "IsDeleted")
                VALUES ('7a1f0000-0000-4000-8000-000000000001', 'Basic', 'Basic', true, now(), now(), false),
                       ('7a1f0000-0000-4000-8000-000000000002', 'Pro', 'Pro', false, now(), now(), false),
                       ('7a1f0000-0000-4000-8000-000000000003', 'Enterprise', 'Enterprise', false, now(), now(), false);
                """);

            migrationBuilder.Sql("""
                INSERT INTO core.tenant_subscriptions ("Id", "TenantId", "PlanId", "IsSuspended", "SuspendedAtUtc", "CreatedAt", "UpdatedAt", "IsDeleted")
                SELECT gen_random_uuid(),
                       t."Id",
                       CASE t."SubscriptionPlan"
                           WHEN 'Pro' THEN '7a1f0000-0000-4000-8000-000000000002'::uuid
                           WHEN 'Enterprise' THEN '7a1f0000-0000-4000-8000-000000000003'::uuid
                           ELSE '7a1f0000-0000-4000-8000-000000000001'::uuid
                       END,
                       t."SubscriptionStatus" = 'Suspended',
                       CASE WHEN t."SubscriptionStatus" = 'Suspended' THEN now() END,
                       now(), now(), false
                FROM core.tenants t;
                """);

            // One row per module in EnabledModulesJson (Core is never a row). A tenant whose list names no sellable module
            // gets HospitalBookings, the default the API always applied. The old expiry becomes the paid-through date (a
            // missing expiry stays open-ended and is flagged as legacy); the old status keeps its name as the module state.
            migrationBuilder.Sql("""
                INSERT INTO core.tenant_subscription_modules (
                    "Id", "TenantSubscriptionId", "ModuleName", "State", "PaidThroughUtc", "ManualPaidThroughUtc",
                    "IsLegacyOpenEnded", "ActivatedAtUtc", "CreatedAt", "UpdatedAt", "IsDeleted")
                SELECT gen_random_uuid(),
                       s."Id",
                       m.name,
                       CASE WHEN t."SubscriptionStatus" IN ('Pending', 'Active', 'Suspended', 'Expired') THEN t."SubscriptionStatus" ELSE 'Pending' END,
                       t."SubscriptionExpiresAtUtc",
                       t."SubscriptionExpiresAtUtc",
                       t."SubscriptionExpiresAtUtc" IS NULL,
                       CASE WHEN t."SubscriptionStatus" = 'Pending' THEN NULL ELSE t."CreatedAtUtc" END,
                       now(), now(), false
                FROM core.tenants t
                JOIN core.tenant_subscriptions s ON s."TenantId" = t."Id"
                CROSS JOIN LATERAL (
                    SELECT DISTINCT e.value AS name
                    FROM jsonb_array_elements_text(CASE WHEN jsonb_typeof(t."EnabledModulesJson") = 'array' THEN t."EnabledModulesJson" ELSE '[]'::jsonb END) e
                    WHERE e.value IN ('HospitalBookings', 'Consultations')
                    UNION
                    SELECT 'HospitalBookings'
                    WHERE NOT EXISTS (
                        SELECT 1
                        FROM jsonb_array_elements_text(CASE WHEN jsonb_typeof(t."EnabledModulesJson") = 'array' THEN t."EnabledModulesJson" ELSE '[]'::jsonb END) e2
                        WHERE e2.value IN ('HospitalBookings', 'Consultations'))
                ) m;
                """);

            migrationBuilder.DropColumn(
                name: "EnabledModulesJson",
                schema: "core",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "SubscriptionExpiresAtUtc",
                schema: "core",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "SubscriptionPlan",
                schema: "core",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "SubscriptionStatus",
                schema: "core",
                table: "tenants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EnabledModulesJson",
                schema: "core",
                table: "tenants",
                type: "jsonb",
                nullable: false,
                defaultValue: "[\"Core\"]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SubscriptionExpiresAtUtc",
                schema: "core",
                table: "tenants",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubscriptionPlan",
                schema: "core",
                table: "tenants",
                type: "text",
                nullable: false,
                defaultValue: "Basic");

            migrationBuilder.AddColumn<string>(
                name: "SubscriptionStatus",
                schema: "core",
                table: "tenants",
                type: "text",
                nullable: false,
                defaultValue: "Pending");

            // Back to the old single status: the plan code (Basic, Pro or Enterprise), the modules not removed, the
            // earliest end of an active module, and Suspended / Active / Expired / Pending in that order.
            migrationBuilder.Sql("""
                UPDATE core.tenants t
                SET "SubscriptionPlan" = CASE WHEN p."Code" IN ('Basic', 'Pro', 'Enterprise') THEN p."Code" ELSE 'Basic' END,
                    "EnabledModulesJson" = (
                        SELECT jsonb_agg(x.name)
                        FROM (SELECT 'Core' AS name
                              UNION ALL
                              SELECT m."ModuleName" FROM core.tenant_subscription_modules m
                              WHERE m."TenantSubscriptionId" = s."Id" AND m."State" <> 'Removed' AND m."ModuleName" IN ('HospitalBookings', 'Consultations')) x),
                    "SubscriptionExpiresAtUtc" = (
                        SELECT min(m."PaidThroughUtc") FROM core.tenant_subscription_modules m
                        WHERE m."TenantSubscriptionId" = s."Id" AND m."State" IN ('Active', 'PastDue')),
                    "SubscriptionStatus" = CASE
                        WHEN s."IsSuspended" THEN 'Suspended'
                        WHEN EXISTS (SELECT 1 FROM core.tenant_subscription_modules m WHERE m."TenantSubscriptionId" = s."Id" AND m."State" IN ('Active', 'PastDue')) THEN 'Active'
                        WHEN EXISTS (SELECT 1 FROM core.tenant_subscription_modules m WHERE m."TenantSubscriptionId" = s."Id" AND m."State" = 'Expired') THEN 'Expired'
                        ELSE 'Pending'
                    END
                FROM core.tenant_subscriptions s
                JOIN core.tenant_plans p ON p."Id" = s."PlanId"
                WHERE s."TenantId" = t."Id";
                """);

            migrationBuilder.DropTable(
                name: "module_prices",
                schema: "core");

            migrationBuilder.DropTable(
                name: "subscription_payment_lines",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tenant_subscription_modules",
                schema: "core");

            migrationBuilder.DropTable(
                name: "subscription_payments",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tenant_subscriptions",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tenant_plans",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "IX_stored_files_HiddenAtUtc",
                schema: "core",
                table: "stored_files");

            migrationBuilder.DropColumn(
                name: "HiddenAtUtc",
                schema: "core",
                table: "stored_files");

            migrationBuilder.DropColumn(
                name: "PurgedAtUtc",
                schema: "core",
                table: "stored_files");
        }
    }
}
