using Microsoft.EntityFrameworkCore;

namespace Erp.SharedKernel.Messaging;

public static class MessagingModelBuilderExtensions
{
    // Adds outbox_messages and inbox_messages to the module's default schema.
    public static ModelBuilder ApplyMessagingTables(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.ToTable("outbox_messages");
            builder.HasKey(m => m.Id);
            builder.Property(m => m.Id).ValueGeneratedNever();
            builder.Property(m => m.Sequence).UseIdentityAlwaysColumn();
            builder.Property(m => m.EventType).IsRequired().HasMaxLength(300);
            builder.Property(m => m.Payload).IsRequired().HasColumnType("jsonb");
            builder.Property(m => m.OccurredAtUtc).IsRequired().HasColumnType("timestamptz");
            builder.Property(m => m.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
            builder.Property(m => m.Attempts).IsRequired();
            builder.Property(m => m.NextAttemptAtUtc).IsRequired().HasColumnType("timestamptz");
            builder.Property(m => m.LockedUntilUtc).HasColumnType("timestamptz");
            builder.Property(m => m.ProcessedAtUtc).HasColumnType("timestamptz");
            builder.Property(m => m.DeadLetteredAtUtc).HasColumnType("timestamptz");
            builder.Property(m => m.LastError).HasMaxLength(2000);
            builder.HasIndex(m => new { m.Status, m.NextAttemptAtUtc });
            builder.HasIndex(m => new { m.Status, m.ProcessedAtUtc });
            builder.HasIndex(m => m.Sequence).IsUnique();
        });

        modelBuilder.Entity<InboxMessage>(builder =>
        {
            builder.ToTable("inbox_messages");
            builder.HasKey(m => new { m.EventId, m.Handler });
            builder.Property(m => m.Handler).HasMaxLength(200);
            builder.Property(m => m.ProcessedAtUtc).IsRequired().HasColumnType("timestamptz");
            builder.HasIndex(m => m.ProcessedAtUtc);
        });

        return modelBuilder;
    }
}
