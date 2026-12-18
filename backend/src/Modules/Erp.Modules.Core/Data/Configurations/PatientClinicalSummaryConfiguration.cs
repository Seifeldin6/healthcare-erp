using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class PatientClinicalSummaryConfiguration : IEntityTypeConfiguration<PatientClinicalSummary>
{
    public void Configure(EntityTypeBuilder<PatientClinicalSummary> builder)
    {
        builder.ToTable("patient_clinical_summaries", "core");

        builder.HasKey(pcs => pcs.Id);

        builder.Property(pcs => pcs.Id)
            .ValueGeneratedNever();

        builder.Property(pcs => pcs.PatientId)
            .IsRequired();

        builder.HasIndex(pcs => pcs.PatientId)
            .IsUnique();

        builder.Property(pcs => pcs.AllergiesJson)
            .IsRequired()
            .HasColumnType("jsonb");

        builder.Property(pcs => pcs.ChronicConditionsJson)
            .IsRequired()
            .HasColumnType("jsonb");

        builder.Property(pcs => pcs.ActiveMedicationsJson)
            .IsRequired()
            .HasColumnType("jsonb");

        builder.Property(pcs => pcs.ActiveHerbalPrescriptionsJson)
            .IsRequired()
            .HasColumnType("jsonb");

        builder.Property(pcs => pcs.MajorSurgeriesJson)
            .IsRequired()
            .HasColumnType("jsonb");

        builder.Property(pcs => pcs.LastUpdatedAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(pcs => pcs.RowVersion).IsRowVersion();
    }
}

public class PatientSummaryMergeEntryConfiguration : IEntityTypeConfiguration<PatientSummaryMergeEntry>
{
    public void Configure(EntityTypeBuilder<PatientSummaryMergeEntry> builder)
    {
        builder.ToTable("patient_summary_merge_entries", "core");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.ListName).IsRequired().HasMaxLength(64);
        builder.Property(e => e.ElementJson).IsRequired();
        builder.Property(e => e.AddedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(e => e.RevertedAtUtc).HasColumnType("timestamptz");
        builder.HasIndex(e => e.MergeId);
    }
}
