using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", "core");

        builder.HasKey(u => u.Id);

        builder.Property(u => u.Id)
            .ValueGeneratedNever();

        builder.Property(u => u.TenantId);

        builder.Property(u => u.Email)
            .IsRequired()
            .HasMaxLength(320);

        builder.Property(u => u.NormalizedEmail)
            .IsRequired()
            .HasMaxLength(320);

        builder.HasIndex(u => u.NormalizedEmail)
            .IsUnique();

        builder.Property(u => u.PhoneNumber)
            .IsRequired()
            .HasMaxLength(32);

        builder.HasIndex(u => u.PhoneNumber)
            .IsUnique();

        builder.Property(u => u.PasswordHash)
            .IsRequired()
            .HasMaxLength(512);

        builder.Property(u => u.FullName)
            .IsRequired()
            .HasMaxLength(256);

        builder.Property(u => u.Role)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(u => u.IsActive)
            .IsRequired();

        builder.Property(u => u.SecurityStamp)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(u => u.CanIssueRefundApprovalCodes)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(u => u.PreferredLocale)
            .IsRequired()
            .HasMaxLength(8)
            .HasDefaultValue(User.DefaultLocale);

        builder.Property(u => u.IsDeskRegistered)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(u => u.PhotoFileId);

        builder.Property(u => u.IsDeleted)
            .IsRequired();

        builder.Property(u => u.CreatedAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(u => u.LastSignInAtUtc)
            .HasColumnType("timestamptz");

        // Console: staff counts per tenant and the tenant's last activity.
        builder.HasIndex(u => new { u.TenantId, u.LastSignInAtUtc });

        builder.HasQueryFilter(u => !u.IsDeleted);
    }
}
