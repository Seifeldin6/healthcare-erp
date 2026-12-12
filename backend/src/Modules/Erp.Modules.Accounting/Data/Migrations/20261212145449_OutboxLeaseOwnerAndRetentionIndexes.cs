using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Accounting.Data.Migrations
{
    /// <inheritdoc />
    public partial class OutboxLeaseOwnerAndRetentionIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LockedBy",
                schema: "accounting",
                table: "outbox_messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_Status_ProcessedAtUtc",
                schema: "accounting",
                table: "outbox_messages",
                columns: new[] { "Status", "ProcessedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_inbox_messages_ProcessedAtUtc",
                schema: "accounting",
                table: "inbox_messages",
                column: "ProcessedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_outbox_messages_Status_ProcessedAtUtc",
                schema: "accounting",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "IX_inbox_messages_ProcessedAtUtc",
                schema: "accounting",
                table: "inbox_messages");

            migrationBuilder.DropColumn(
                name: "LockedBy",
                schema: "accounting",
                table: "outbox_messages");
        }
    }
}
