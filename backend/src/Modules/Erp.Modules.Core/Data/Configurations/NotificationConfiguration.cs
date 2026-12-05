using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", "core");

        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();

        builder.Property(n => n.RecipientUserId).IsRequired();

        builder.Property(n => n.Type)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(n => n.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(n => n.Message)
            .IsRequired()
            .HasMaxLength(1000);

        builder.Property(n => n.MetadataJson)
            .HasColumnType("jsonb");

        builder.Property(n => n.IsRead).IsRequired();
        builder.Property(n => n.ReadAtUtc).HasColumnType("timestamptz");
        builder.Property(n => n.CreatedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(n => n.IsDeleted).IsRequired();

        builder.HasIndex(n => new { n.RecipientUserId, n.IsRead, n.CreatedAtUtc })
            .IsDescending(false, false, true)
            .HasFilter("\"IsDeleted\" = false");

        builder.HasQueryFilter(n => !n.IsDeleted);
    }
}
