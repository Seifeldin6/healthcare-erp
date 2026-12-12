using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> builder)
    {
        builder.ToTable("stored_files", "core");

        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();

        builder.Property(f => f.PartitionKind).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.ScopeType).IsRequired().HasMaxLength(40);
        builder.Property(f => f.Kind).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.OriginalFileName).IsRequired().HasMaxLength(255);
        builder.Property(f => f.DeclaredContentType).IsRequired().HasMaxLength(100);
        builder.Property(f => f.ContentType).IsRequired().HasMaxLength(100);
        builder.Property(f => f.QuarantineKey).IsRequired().HasMaxLength(300);
        builder.Property(f => f.ObjectKey).HasMaxLength(300);
        builder.Property(f => f.ThumbnailKey).HasMaxLength(300);
        builder.Property(f => f.PreviewKey).HasMaxLength(300);
        builder.Property(f => f.Sha256).HasMaxLength(64);
        builder.Property(f => f.RejectionCode).HasMaxLength(50);
        builder.Property(f => f.LastError).HasMaxLength(1000);

        builder.Property(f => f.UploadExpiresAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(f => f.ConfirmedAtUtc).HasColumnType("timestamptz");
        builder.Property(f => f.QueuedAtUtc).HasColumnType("timestamptz");
        builder.Property(f => f.NextAttemptAtUtc).HasColumnType("timestamptz");
        builder.Property(f => f.LeaseUntilUtc).HasColumnType("timestamptz");
        builder.Property(f => f.ReadyAtUtc).HasColumnType("timestamptz");
        builder.Property(f => f.CompletedAtUtc).HasColumnType("timestamptz");
        builder.Property(f => f.HiddenAtUtc).HasColumnType("timestamptz");
        builder.Property(f => f.PurgedAtUtc).HasColumnType("timestamptz");

        builder.Property(f => f.RowVersion).IsRowVersion();

        builder.HasIndex(f => new { f.ScopeType, f.ScopeId, f.CreatedAt });
        // Media worker queue: due work per partition, oldest first (fair claim in MediaJobQueue).
        builder.HasIndex(f => new { f.Status, f.PartitionId, f.QueuedAtUtc });
        // Upload rate and quota checks per partition and per uploader.
        builder.HasIndex(f => new { f.PartitionId, f.CreatedAt });
        builder.HasIndex(f => new { f.UploadedByUserId, f.CreatedAt });
        // Purge job: hidden patient documents not purged yet.
        builder.HasIndex(f => f.HiddenAtUtc).HasFilter("\"HiddenAtUtc\" IS NOT NULL AND \"PurgedAtUtc\" IS NULL");

        builder.HasQueryFilter(f => !f.IsDeleted);
    }
}
