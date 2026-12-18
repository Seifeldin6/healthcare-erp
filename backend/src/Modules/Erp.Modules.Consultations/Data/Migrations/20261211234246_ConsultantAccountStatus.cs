using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <summary>
    /// Owner decision DD-09: consultants pay no subscription. The subscription status becomes an account status:
    /// - a current subscription (Active and not expired) or a verified (Approved) consultant: Active;
    /// - Pending: Active (no payment is needed any more; verification still gates new work);
    /// - otherwise Suspended or Expired (including Active with a past expiry): Suspended, with a reason for review.
    /// The subscription columns are dropped after the copy.
    /// </summary>
    public partial class ConsultantAccountStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccountStatus",
                schema: "consultations",
                table: "consultant_profiles",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                schema: "consultations",
                table: "consultant_profiles",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StatusChangedAtUtc",
                schema: "consultations",
                table: "consultant_profiles",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StatusChangedByUserId",
                schema: "consultations",
                table: "consultant_profiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE consultations.consultant_profiles
                SET "AccountStatus" = CASE
                        WHEN "VerificationStatus" = 'Approved' THEN 'Active'
                        WHEN "SubscriptionStatus" = 'Active' AND ("SubscriptionExpiresAtUtc" IS NULL OR "SubscriptionExpiresAtUtc" > now()) THEN 'Active'
                        WHEN "SubscriptionStatus" = 'Pending' THEN 'Active'
                        ELSE 'Suspended'
                    END,
                    "StatusReason" = CASE
                        WHEN "VerificationStatus" = 'Approved' THEN NULL
                        WHEN "SubscriptionStatus" = 'Active' AND ("SubscriptionExpiresAtUtc" IS NULL OR "SubscriptionExpiresAtUtc" > now()) THEN NULL
                        WHEN "SubscriptionStatus" = 'Pending' THEN NULL
                        WHEN "SubscriptionStatus" = 'Suspended' THEN 'Legacy subscription suspended; review'
                        ELSE 'Legacy subscription expired; review'
                    END,
                    "StatusChangedAtUtc" = now();
                """);

            migrationBuilder.DropColumn(
                name: "SubscriptionStatus",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.DropColumn(
                name: "SubscriptionExpiresAtUtc",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.AlterColumn<string>(
                name: "AccountStatus",
                schema: "consultations",
                table: "consultant_profiles",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldDefaultValue: "Active");

            migrationBuilder.CreateIndex(
                name: "IX_consultant_profiles_AccountStatus",
                schema: "consultations",
                table: "consultant_profiles",
                column: "AccountStatus");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_consultant_profiles_AccountStatus",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.AddColumn<string>(
                name: "SubscriptionStatus",
                schema: "consultations",
                table: "consultant_profiles",
                type: "text",
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SubscriptionExpiresAtUtc",
                schema: "consultations",
                table: "consultant_profiles",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE consultations.consultant_profiles
                SET "SubscriptionStatus" = CASE WHEN "AccountStatus" = 'Active' THEN 'Active' ELSE 'Suspended' END;
                """);

            migrationBuilder.DropColumn(
                name: "AccountStatus",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.DropColumn(
                name: "StatusChangedByUserId",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                schema: "consultations",
                table: "consultant_profiles");

            migrationBuilder.DropColumn(
                name: "StatusChangedAtUtc",
                schema: "consultations",
                table: "consultant_profiles");
        }
    }
}
