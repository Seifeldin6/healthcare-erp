using Erp.Modules.HospitalBookings.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class ClinicalVisitConfiguration : IEntityTypeConfiguration<ClinicalVisit>
{
    public void Configure(EntityTypeBuilder<ClinicalVisit> builder)
    {
        builder.ToTable("clinical_visits", "hospital_bookings");

        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();

        builder.Property(v => v.BookingId).IsRequired();
        builder.HasIndex(v => v.BookingId).IsUnique();

        builder.HasOne<HospitalBooking>()
            .WithOne()
            .HasForeignKey<ClinicalVisit>(v => v.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(v => v.HospitalCenterId).IsRequired();
        builder.Property(v => v.DepartmentId).IsRequired();
        builder.Property(v => v.PatientId).IsRequired();
        builder.HasIndex(v => v.PatientId);
        builder.Property(v => v.DoctorUserId).IsRequired();
        builder.HasIndex(v => v.DoctorUserId);
        builder.Property(v => v.DoctorName).IsRequired().HasMaxLength(256);
        builder.Property(v => v.Specialty).IsRequired().HasMaxLength(128);
        builder.HasIndex(v => v.Specialty);

        builder.Property(v => v.ChiefComplaint).HasMaxLength(2048);
        builder.Property(v => v.Diagnosis).IsRequired().HasMaxLength(1024);
        builder.Property(v => v.ClinicalNotes);
        builder.Property(v => v.VitalsJson).HasColumnType("jsonb");
        builder.Property(v => v.VisitedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(v => v.CompletedAtUtc).HasColumnType("timestamptz");
        builder.Property(v => v.IsCompleted).IsRequired();
        builder.Property(v => v.IsDeleted).IsRequired();

        builder.HasQueryFilter(v => !v.IsDeleted);
    }
}
