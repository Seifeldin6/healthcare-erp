using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class VisitPrescriptionConfiguration : IEntityTypeConfiguration<VisitPrescription>
{
    public void Configure(EntityTypeBuilder<VisitPrescription> builder)
    {
        builder.ToTable("visit_prescriptions", "hospital_bookings");

        builder.HasKey(p => p.Id);

        builder.IsSyncTracked("hospital_bookings");
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.ClinicalVisitId).IsRequired();
        builder.HasIndex(p => p.ClinicalVisitId).IsUnique();

        builder.HasOne<ClinicalVisit>()
            .WithOne()
            .HasForeignKey<VisitPrescription>(p => p.ClinicalVisitId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(p => p.PatientId).IsRequired();
        builder.HasIndex(p => p.PatientId);
        builder.Property(p => p.DoctorUserId).IsRequired();
        builder.Property(p => p.PrescriptionNumber).IsRequired().HasMaxLength(128);
        builder.HasIndex(p => p.PrescriptionNumber).IsUnique();
        builder.Property(p => p.DiagnosisSummary).IsRequired().HasMaxLength(1024);
        builder.Property(p => p.GeneralInstructions).HasMaxLength(2048);
        builder.Property(p => p.FollowUpDateUtc).HasColumnType("timestamptz");
        builder.Property(p => p.IssuedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(p => p.IsDeleted).IsRequired();

        builder.HasMany(p => p.Items)
            .WithOne()
            .HasForeignKey(i => i.VisitPrescriptionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(p => p.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasQueryFilter(p => !p.IsDeleted);
    }
}
