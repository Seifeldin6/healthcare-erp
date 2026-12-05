using Erp.Modules.Consultations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Consultations.Data.Configurations;

public class PrescriptionConfiguration : IEntityTypeConfiguration<Prescription>
{
    public void Configure(EntityTypeBuilder<Prescription> builder)
    {
        builder.ToTable("prescriptions", "consultations");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .ValueGeneratedNever();

        builder.Property(p => p.ConsultationId)
            .IsRequired();

        builder.HasIndex(p => p.ConsultationId)
            .IsUnique();

        builder.Property(p => p.PatientId)
            .IsRequired();

        builder.HasIndex(p => p.PatientId);

        builder.Property(p => p.ConsultantProfileId)
            .IsRequired();

        builder.HasIndex(p => p.ConsultantProfileId);

        builder.Property(p => p.PrescriptionNumber)
            .IsRequired()
            .HasMaxLength(128);

        builder.HasIndex(p => p.PrescriptionNumber)
            .IsUnique();

        builder.Property(p => p.ClinicalDiagnosisSummary);
        builder.Property(p => p.InteractionWarnings);
        builder.Property(p => p.DietaryAndLifestyleInstructions);

        builder.Property(p => p.DurationDays)
            .IsRequired();

        builder.Property(p => p.PdfDocumentUrl)
            .HasMaxLength(2048);

        builder.Property(p => p.IsDeleted)
            .IsRequired();

        builder.Property(p => p.IssuedAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.HasMany(p => p.Items)
            .WithOne()
            .HasForeignKey(i => i.PrescriptionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(p => p.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasQueryFilter(p => !p.IsDeleted);
    }
}
