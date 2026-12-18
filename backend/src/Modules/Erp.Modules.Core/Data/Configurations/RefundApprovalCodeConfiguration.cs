using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class RefundApprovalCodeConfiguration : IEntityTypeConfiguration<RefundApprovalCode>
{
    public void Configure(EntityTypeBuilder<RefundApprovalCode> builder)
    {
        builder.ToTable("refund_approval_codes", "core");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.TenantId).IsRequired();
        builder.Property(c => c.TargetType).IsRequired().HasMaxLength(40);
        builder.Property(c => c.TargetId).IsRequired();
        builder.Property(c => c.Amount).HasPrecision(18, 2);
        builder.Property(c => c.CodeHash).IsRequired().HasMaxLength(256);
        builder.Property(c => c.IssuedByUserId).IsRequired();
        builder.Property(c => c.ExpiresAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(c => c.UsedAtUtc).HasColumnType("timestamptz");
        builder.Property(c => c.RevokedAtUtc).HasColumnType("timestamptz");
        builder.Property(c => c.FailedAttempts).IsRequired();
        builder.Property(c => c.IsDeleted).IsRequired();

        builder.HasIndex(c => new { c.TargetType, c.TargetId, c.ExpiresAtUtc });
        builder.HasIndex(c => c.TenantId);
    }
}
