using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Consultations.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChatMessageReceiptsAndAttachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AttachmentFileId",
                schema: "consultations",
                table: "chat_messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliveredAtUtc",
                schema: "consultations",
                table: "chat_messages",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReadAtUtc",
                schema: "consultations",
                table: "chat_messages",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_AttachmentFileId",
                schema: "consultations",
                table: "chat_messages",
                column: "AttachmentFileId",
                unique: true,
                filter: "\"AttachmentFileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_ChatRoomId_SentAtUtc_Id",
                schema: "consultations",
                table: "chat_messages",
                columns: new[] { "ChatRoomId", "SentAtUtc", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_chat_messages_AttachmentFileId",
                schema: "consultations",
                table: "chat_messages");

            migrationBuilder.DropIndex(
                name: "IX_chat_messages_ChatRoomId_SentAtUtc_Id",
                schema: "consultations",
                table: "chat_messages");

            migrationBuilder.DropColumn(
                name: "AttachmentFileId",
                schema: "consultations",
                table: "chat_messages");

            migrationBuilder.DropColumn(
                name: "DeliveredAtUtc",
                schema: "consultations",
                table: "chat_messages");

            migrationBuilder.DropColumn(
                name: "ReadAtUtc",
                schema: "consultations",
                table: "chat_messages");
        }
    }
}
