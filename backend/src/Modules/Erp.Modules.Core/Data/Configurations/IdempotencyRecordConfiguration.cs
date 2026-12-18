using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records", "core");

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.UserId).IsRequired();
        builder.Property(r => r.Key).IsRequired().HasMaxLength(128);
        builder.Property(r => r.RequestFingerprint).IsRequired().HasMaxLength(64);
        builder.Property(r => r.Method).IsRequired().HasMaxLength(10);
        builder.Property(r => r.Path).IsRequired().HasMaxLength(2048);
        builder.Property(r => r.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.ResponseContentType).HasMaxLength(256);
        builder.Property(r => r.ResponseLocation).HasMaxLength(2048);
        builder.Property(r => r.ResponseBody).HasColumnType("bytea");
        builder.Property(r => r.CreatedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(r => r.LockedUntilUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(r => r.CompletedAtUtc).HasColumnType("timestamptz");
        builder.Property(r => r.ExpiresAtUtc).IsRequired().HasColumnType("timestamptz");

        builder.HasIndex(r => new { r.UserId, r.Key }).IsUnique();
        builder.HasIndex(r => r.ExpiresAtUtc);
    }
}
