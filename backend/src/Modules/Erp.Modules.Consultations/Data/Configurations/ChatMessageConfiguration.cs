using Erp.Modules.Consultations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Consultations.Data.Configurations;

public class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("chat_messages", "consultations");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.Id)
            .ValueGeneratedNever();

        builder.Property(m => m.ChatRoomId)
            .IsRequired();

        builder.HasIndex(m => m.ChatRoomId);

        builder.Property(m => m.SenderUserId)
            .IsRequired();

        builder.HasIndex(m => m.SenderUserId);

        builder.Property(m => m.SenderRole)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(m => m.MessageType)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(m => m.MessageContent);

        builder.Property(m => m.AttachmentUrl)
            .HasMaxLength(2048);

        builder.Property(m => m.IsRead)
            .IsRequired();

        builder.Property(m => m.SentAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(m => m.DeliveredAtUtc).HasColumnType("timestamptz");
        builder.Property(m => m.ReadAtUtc).HasColumnType("timestamptz");

        builder.Ignore(m => m.Status);

        // History paging walks (SentAtUtc, Id) backwards within one room.
        builder.HasIndex(m => new { m.ChatRoomId, m.SentAtUtc, m.Id });

        // A stored file is attached to at most one message.
        builder.HasIndex(m => m.AttachmentFileId)
            .IsUnique()
            .HasFilter("\"AttachmentFileId\" IS NOT NULL");
    }
}
