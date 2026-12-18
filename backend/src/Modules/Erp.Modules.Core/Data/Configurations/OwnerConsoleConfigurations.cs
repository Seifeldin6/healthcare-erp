using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class TenantContactConfiguration : IEntityTypeConfiguration<TenantContact>
{
    public void Configure(EntityTypeBuilder<TenantContact> builder)
    {
        builder.ToTable("tenant_contacts", "core");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(c => c.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(c => c.Name).IsRequired().HasMaxLength(TenantContact.MaxNameLength);
        builder.Property(c => c.Title).HasMaxLength(TenantContact.MaxTitleLength);
        builder.Property(c => c.Phone).HasMaxLength(32);
        builder.Property(c => c.Email).HasMaxLength(320);

        builder.HasIndex(c => c.TenantId);
        // At most one primary contact per tenant; setting a new one clears the previous one in the same transaction.
        builder.HasIndex(c => c.TenantId, "UX_tenant_contacts_one_primary")
            .IsUnique()
            .HasFilter("\"IsPrimary\" AND NOT \"IsDeleted\"");

        builder.HasQueryFilter(c => !c.IsDeleted);
    }
}

public class SubscriberNoteConfiguration : IEntityTypeConfiguration<SubscriberNote>
{
    public void Configure(EntityTypeBuilder<SubscriberNote> builder)
    {
        builder.ToTable("subscriber_notes", "core");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.SubscriberType).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(n => n.Body).IsRequired().HasMaxLength(SubscriberNote.MaxBodyLength);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(n => n.AuthorUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(n => new { n.SubscriberType, n.SubscriberId, n.CreatedAt });
    }
}

public class TenantUsageDailyConfiguration : IEntityTypeConfiguration<TenantUsageDaily>
{
    public void Configure(EntityTypeBuilder<TenantUsageDaily> builder)
    {
        builder.ToTable("tenant_usage_daily", "core");
        builder.HasKey(u => new { u.TenantId, u.UsageDate });
        builder.Property(u => u.UsageDate).HasColumnType("date");
        builder.Property(u => u.ComputedAtUtc).HasColumnType("timestamptz");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(u => u.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        // The snapshot job finds the last computed day; health indicators read date windows across tenants.
        builder.HasIndex(u => u.UsageDate);
    }
}
