using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class RegisteredDeviceConfiguration : IEntityTypeConfiguration<RegisteredDevice>
{
    public void Configure(EntityTypeBuilder<RegisteredDevice> builder)
    {
        builder.ToTable("registered_devices", "core");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();

        builder.Property(d => d.TenantId).IsRequired();
        builder.Property(d => d.BranchId).IsRequired();
        builder.Property(d => d.Name).IsRequired().HasMaxLength(120);
        builder.Property(d => d.DeviceKeyHash).IsRequired().HasMaxLength(64);
        builder.Property(d => d.KeyPrefix).IsRequired().HasMaxLength(24);
        builder.Property(d => d.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(d => d.Kind).IsRequired().HasConversion<string>().HasMaxLength(16).HasDefaultValue(DeviceKind.Workstation);
        builder.Property(d => d.RegisteredByUserId).IsRequired();
        builder.Property(d => d.LastSeenAtUtc).HasColumnType("timestamptz");
        builder.Property(d => d.RevokedAtUtc).HasColumnType("timestamptz");
        builder.Property(d => d.RevokeReason).HasMaxLength(500);
        builder.Property(d => d.IsDeleted).IsRequired();

        builder.HasIndex(d => d.DeviceKeyHash).IsUnique();
        builder.HasIndex(d => new { d.TenantId, d.Status });
        builder.HasIndex(d => new { d.TenantId, d.BranchId });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(d => d.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class BranchSessionConfiguration : IEntityTypeConfiguration<BranchSession>
{
    public void Configure(EntityTypeBuilder<BranchSession> builder)
    {
        builder.ToTable("branch_sessions", "core");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.UserId).IsRequired();
        builder.Property(s => s.BranchSource).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(s => s.RefreshTokenFamilyId).IsRequired();
        builder.Property(s => s.SignedInAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(s => s.LastSeenAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(s => s.SignedOutAtUtc).HasColumnType("timestamptz");
        builder.Property(s => s.EndReason).HasConversion<string>().HasMaxLength(24);
        builder.Property(s => s.IsDeleted).IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<RegisteredDevice>()
            .WithMany()
            .HasForeignKey(s => s.DeviceId)
            .OnDelete(DeleteBehavior.Restrict);

        // One open session per refresh token family; a concurrent second start fails instead of duplicating.
        builder.HasIndex(s => s.RefreshTokenFamilyId)
            .IsUnique()
            .HasFilter("\"SignedOutAtUtc\" IS NULL")
            .HasDatabaseName("ux_branch_sessions_open_family");
        builder.HasIndex(s => s.RefreshTokenFamilyId);
        builder.HasIndex(s => new { s.UserId, s.SignedInAtUtc });
        // Branch activity report.
        builder.HasIndex(s => new { s.TenantId, s.BranchId, s.SignedInAtUtc });
        builder.HasIndex(s => s.DeviceId).HasFilter("\"DeviceId\" IS NOT NULL");
        // Idle sweeper.
        builder.HasIndex(s => s.LastSeenAtUtc)
            .HasFilter("\"SignedOutAtUtc\" IS NULL")
            .HasDatabaseName("ix_branch_sessions_open_last_seen");
    }
}

public class UserPushTokenConfiguration : IEntityTypeConfiguration<UserPushToken>
{
    public void Configure(EntityTypeBuilder<UserPushToken> builder)
    {
        builder.ToTable("user_push_tokens", "core");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.UserId).IsRequired();
        builder.Property(t => t.Platform).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(t => t.Token).IsRequired().HasMaxLength(1024);
        builder.Property(t => t.AppVersion).HasMaxLength(32);
        builder.Property(t => t.LastSeenAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(t => t.RevokedAtUtc).HasColumnType("timestamptz");
        builder.Property(t => t.IsDeleted).IsRequired();

        builder.HasIndex(t => t.Token).IsUnique();
        builder.HasIndex(t => t.UserId).HasFilter("\"RevokedAtUtc\" IS NULL");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences", "core");
        builder.HasKey(p => new { p.UserId, p.Category, p.Channel });

        builder.Property(p => p.Category).IsRequired().HasMaxLength(40);
        builder.Property(p => p.Channel).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.Enabled).IsRequired();
        builder.Property(p => p.UpdatedAtUtc).IsRequired().HasColumnType("timestamptz");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class NotificationDeliveryConfiguration : IEntityTypeConfiguration<NotificationDelivery>
{
    public void Configure(EntityTypeBuilder<NotificationDelivery> builder)
    {
        builder.ToTable("notification_deliveries", "core");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();

        builder.Property(d => d.NotificationId).IsRequired();
        builder.Property(d => d.Channel).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(d => d.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(d => d.NextAttemptAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(d => d.LockedUntilUtc).HasColumnType("timestamptz");
        builder.Property(d => d.ProviderMessageId).HasMaxLength(200);
        builder.Property(d => d.LastErrorCode).HasMaxLength(64);
        builder.Property(d => d.IsDeleted).IsRequired();

        builder.HasIndex(d => new { d.NotificationId, d.Channel }).IsUnique();
        // The worker's claim query and the platform owner counts.
        builder.HasIndex(d => new { d.Status, d.NextAttemptAtUtc })
            .HasFilter("\"Status\" IN ('Queued', 'Sending')")
            .HasDatabaseName("ix_notification_deliveries_pending");
        builder.HasIndex(d => new { d.Channel, d.Status });
        // The retention job deletes finished deliveries oldest first.
        builder.HasIndex(d => d.UpdatedAt)
            .HasFilter("\"Status\" IN ('Sent', 'Failed', 'Skipped')")
            .HasDatabaseName("ix_notification_deliveries_retention");

        builder.HasOne<Notification>()
            .WithMany()
            .HasForeignKey(d => d.NotificationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class NotificationTemplateConfiguration : IEntityTypeConfiguration<NotificationTemplate>
{
    public void Configure(EntityTypeBuilder<NotificationTemplate> builder)
    {
        builder.ToTable("notification_templates", "core");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.NotificationType).IsRequired().HasMaxLength(100);
        builder.Property(t => t.Channel).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(t => t.Locale).IsRequired().HasMaxLength(8);
        builder.Property(t => t.Subject).HasMaxLength(200);
        builder.Property(t => t.Body).IsRequired().HasMaxLength(2000);
        builder.Property(t => t.IsDeleted).IsRequired();

        builder.HasIndex(t => new { t.NotificationType, t.Channel, t.Locale, t.Version }).IsUnique();
        builder.HasIndex(t => new { t.NotificationType, t.Channel, t.Locale })
            .IsUnique()
            .HasFilter("\"IsActive\" = true")
            .HasDatabaseName("ux_notification_templates_active");
    }
}
