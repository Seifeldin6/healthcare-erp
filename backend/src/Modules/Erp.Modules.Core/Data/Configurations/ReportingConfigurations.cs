using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class SavedReportConfiguration : IEntityTypeConfiguration<SavedReport>
{
    public void Configure(EntityTypeBuilder<SavedReport> builder)
    {
        builder.ToTable("saved_reports", "core");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.OwnerUserId).IsRequired();
        builder.Property(r => r.ReportKey).IsRequired().HasMaxLength(100);
        builder.Property(r => r.Name).IsRequired().HasMaxLength(120);
        builder.Property(r => r.QueryJson).IsRequired().HasColumnType("jsonb");
        builder.Property(r => r.SharedWithRoles).IsRequired().HasColumnType("text[]");
        builder.Property(r => r.IsDeleted).IsRequired();

        builder.HasIndex(r => r.OwnerUserId);
        builder.HasIndex(r => r.TenantId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(r => r.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class ReportScheduleConfiguration : IEntityTypeConfiguration<ReportSchedule>
{
    public void Configure(EntityTypeBuilder<ReportSchedule> builder)
    {
        builder.ToTable("report_schedules", "core");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.SavedReportId).IsRequired();
        builder.Property(s => s.OwnerUserId).IsRequired();
        builder.Property(s => s.Frequency).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.LocalTime).IsRequired().HasColumnType("time");
        builder.Property(s => s.Format).IsRequired().HasConversion<string>().HasMaxLength(8);
        builder.Property(s => s.RecipientUserIds).IsRequired().HasColumnType("uuid[]");
        builder.Property(s => s.NextRunAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(s => s.LastRunAtUtc).HasColumnType("timestamptz");
        builder.Property(s => s.DeactivationReason).HasMaxLength(64);
        builder.Property(s => s.IsDeleted).IsRequired();

        // The scheduler's claim query.
        builder.HasIndex(s => s.NextRunAtUtc)
            .HasFilter("\"IsActive\" AND NOT \"IsDeleted\"")
            .HasDatabaseName("ix_report_schedules_due");
        builder.HasIndex(s => s.SavedReportId);
        builder.HasIndex(s => s.OwnerUserId);

        builder.HasOne<SavedReport>()
            .WithMany()
            .HasForeignKey(s => s.SavedReportId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class ReportExportConfiguration : IEntityTypeConfiguration<ReportExport>
{
    public void Configure(EntityTypeBuilder<ReportExport> builder)
    {
        builder.ToTable("report_exports", "core");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.RequestedByUserId).IsRequired();
        builder.Property(e => e.ReportKey).IsRequired().HasMaxLength(100);
        builder.Property(e => e.QueryJson).IsRequired().HasColumnType("jsonb");
        builder.Property(e => e.Format).IsRequired().HasConversion<string>().HasMaxLength(8);
        builder.Property(e => e.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.ObjectKey).HasMaxLength(400);
        builder.Property(e => e.FileName).HasMaxLength(200);
        builder.Property(e => e.ContentType).HasMaxLength(100);
        builder.Property(e => e.FailureCode).HasMaxLength(64);
        builder.Property(e => e.LockedUntilUtc).HasColumnType("timestamptz");
        builder.Property(e => e.StartedAtUtc).HasColumnType("timestamptz");
        builder.Property(e => e.CompletedAtUtc).HasColumnType("timestamptz");
        builder.Property(e => e.ExpiresAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(e => e.IsDeleted).IsRequired();

        // The worker's fair claim and the purge job.
        builder.HasIndex(e => new { e.Status, e.CreatedAt })
            .HasFilter("\"Status\" IN ('Queued', 'Running')")
            .HasDatabaseName("ix_report_exports_pending");
        builder.HasIndex(e => new { e.RequestedByUserId, e.CreatedAt });
        builder.HasIndex(e => e.ExpiresAtUtc)
            .HasFilter("\"Status\" <> 'Expired'")
            .HasDatabaseName("ix_report_exports_expiry");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.RequestedByUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
