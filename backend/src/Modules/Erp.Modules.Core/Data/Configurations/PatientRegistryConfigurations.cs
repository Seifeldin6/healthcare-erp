using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class PatientTenantHistoryApprovalConfiguration : IEntityTypeConfiguration<PatientTenantHistoryApproval>
{
    public void Configure(EntityTypeBuilder<PatientTenantHistoryApproval> builder)
    {
        builder.ToTable("patient_tenant_history_approvals", "core");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.PatientId).IsRequired();
        builder.Property(a => a.TenantId).IsRequired();
        builder.Property(a => a.Source).IsRequired().HasMaxLength(32);
        builder.Property(a => a.GrantedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(a => a.RevokedAtUtc).HasColumnType("timestamptz");
        builder.Ignore(a => a.IsActive);

        // One open approval per patient and tenant; revoked rows stay as history.
        builder.HasIndex(a => new { a.PatientId, a.TenantId })
            .IsUnique()
            .HasFilter("\"RevokedAtUtc\" IS NULL")
            .HasDatabaseName("UX_patient_tenant_history_approvals_active");
        builder.HasIndex(a => a.TenantId);
    }
}

public class PatientFileNumberConfiguration : IEntityTypeConfiguration<PatientFileNumber>
{
    public void Configure(EntityTypeBuilder<PatientFileNumber> builder)
    {
        builder.ToTable("patient_file_numbers", "core");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.TenantId).IsRequired();
        builder.Property(f => f.PatientId).IsRequired();
        builder.Property(f => f.Number).IsRequired();
        builder.Property(f => f.OpenedAtUtc).IsRequired().HasColumnType("timestamptz");

        builder.HasIndex(f => new { f.TenantId, f.PatientId }).IsUnique();
        builder.HasIndex(f => new { f.TenantId, f.Number }).IsUnique();
        builder.HasIndex(f => f.PatientId);
    }
}

public class PatientFileCounterConfiguration : IEntityTypeConfiguration<PatientFileCounter>
{
    public void Configure(EntityTypeBuilder<PatientFileCounter> builder)
    {
        builder.ToTable("patient_file_counters", "core");
        builder.HasKey(c => c.TenantId);
        builder.Property(c => c.TenantId).ValueGeneratedNever();
        builder.Property(c => c.LastNumber).IsRequired();
    }
}

public class PatientMergeConfiguration : IEntityTypeConfiguration<PatientMerge>
{
    public void Configure(EntityTypeBuilder<PatientMerge> builder)
    {
        builder.ToTable("patient_merges", "core");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Ignore(m => m.IsActive);
        builder.Property(m => m.TenantId).IsRequired();
        builder.Property(m => m.SourcePatientId).IsRequired();
        builder.Property(m => m.TargetPatientId).IsRequired();
        builder.Property(m => m.Reason).IsRequired().HasMaxLength(500);
        builder.Property(m => m.MergedByUserId).IsRequired();
        builder.Property(m => m.MergedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(m => m.UndoneAtUtc).HasColumnType("timestamptz");
        builder.Property(m => m.UndoReason).HasMaxLength(500);

        builder.HasIndex(m => new { m.TenantId, m.MergedAtUtc });
        // A record is merged into at most one patient at a time.
        builder.HasIndex(m => m.SourcePatientId)
            .IsUnique()
            .HasFilter("\"UndoneAtUtc\" IS NULL")
            .HasDatabaseName("IX_patient_merges_one_active_per_source");
    }
}

public class PatientGuardianshipConfiguration : IEntityTypeConfiguration<PatientGuardianship>
{
    public void Configure(EntityTypeBuilder<PatientGuardianship> builder)
    {
        builder.ToTable("patient_guardianships", "core");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Ignore(g => g.IsActive);
        builder.Property(g => g.GuardianPatientId).IsRequired();
        builder.Property(g => g.DependentPatientId).IsRequired();
        builder.Property(g => g.Relationship).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(g => g.VerifiedByDesk).IsRequired();
        builder.Property(g => g.VerifiedByUserId).IsRequired();
        builder.Property(g => g.CreatedByGuardian).IsRequired();
        builder.Property(g => g.VerifiedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(g => g.EndedAtUtc).HasColumnType("timestamptz");
        builder.Property(g => g.EndReason).HasMaxLength(500);

        // One open link per guardian and dependent; the guardian's access check reads this index.
        builder.HasIndex(g => new { g.GuardianPatientId, g.DependentPatientId })
            .IsUnique()
            .HasFilter("\"EndedAtUtc\" IS NULL")
            .HasDatabaseName("IX_patient_guardianships_one_open_link");
        builder.HasIndex(g => g.DependentPatientId);
    }
}

public class TenantBrandingConfiguration : IEntityTypeConfiguration<TenantBranding>
{
    public void Configure(EntityTypeBuilder<TenantBranding> builder)
    {
        builder.ToTable("tenant_brandings", "core");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.TenantId).IsRequired();
        builder.HasIndex(b => b.TenantId).IsUnique();
        builder.Property(b => b.DisplayName).HasMaxLength(200);
        builder.Property(b => b.LegalName).HasMaxLength(200);
        builder.Property(b => b.Address).HasMaxLength(500);
        builder.Property(b => b.Phone).HasMaxLength(64);
        builder.Property(b => b.Email).HasMaxLength(320);
        builder.Property(b => b.TaxRegistrationNumber).HasMaxLength(64);
        builder.Property(b => b.CommercialRegistrationNumber).HasMaxLength(64);
        builder.Property(b => b.FooterText).HasMaxLength(500);
    }
}
