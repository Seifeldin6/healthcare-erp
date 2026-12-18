using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens", "core");

        builder.HasKey(rt => rt.Id);

        builder.Property(rt => rt.Id)
            .ValueGeneratedNever();

        builder.Property(rt => rt.UserId)
            .IsRequired();

        builder.HasIndex(rt => rt.UserId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(rt => rt.TokenHash)
            .IsRequired()
            .HasMaxLength(128);

        builder.HasIndex(rt => rt.TokenHash)
            .IsUnique();

        builder.Property(rt => rt.ExpiresAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(rt => rt.RevokedAtUtc)
            .HasColumnType("timestamptz");

        builder.Property(rt => rt.FamilyId)
            .IsRequired();

        builder.HasIndex(rt => rt.FamilyId);

        builder.Property(rt => rt.ReplacedByTokenId);

        builder.Property(rt => rt.CreatedAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        // Daily tenant usage snapshot (sign-ins and active staff per day).
        builder.HasIndex(rt => rt.CreatedAtUtc);

        builder.Property(rt => rt.IsDeleted)
            .IsRequired();

        builder.HasQueryFilter(rt => !rt.IsDeleted);
    }
}
