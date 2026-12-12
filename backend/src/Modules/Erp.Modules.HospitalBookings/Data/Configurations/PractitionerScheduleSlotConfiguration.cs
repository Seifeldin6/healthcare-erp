using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class PractitionerScheduleSlotConfiguration : IEntityTypeConfiguration<PractitionerScheduleSlot>
{
    public void Configure(EntityTypeBuilder<PractitionerScheduleSlot> builder)
    {
        builder.ToTable("schedule_slots", "hospital_bookings");

        builder.HasKey(s => s.Id);

        builder.IsSyncTracked("hospital_bookings");
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.HospitalCenterId).IsRequired();
        builder.Property(s => s.DepartmentId).IsRequired();
        builder.Property(s => s.DoctorUserId).IsRequired();
        builder.Property(s => s.DoctorName).IsRequired().HasMaxLength(256);
        builder.Property(s => s.Specialty).IsRequired().HasMaxLength(128);
        builder.Property(s => s.StartAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(s => s.EndAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(s => s.ConsultationFee).IsRequired().HasPrecision(18, 2);
        builder.Property(s => s.FeeServiceCode).HasMaxLength(50);
        builder.Property(s => s.FeeServiceName).HasMaxLength(256);
        builder.Property(s => s.Status).IsRequired().HasConversion<string>();
        builder.Property(s => s.HeldUntilUtc).HasColumnType("timestamptz");
        builder.Property(s => s.HeldByPatientId);
        builder.Property(s => s.RowVersion).IsRowVersion();
        builder.Property(s => s.IsDeleted).IsRequired();

        builder.HasOne<HospitalCenter>()
            .WithMany()
            .HasForeignKey(s => s.HospitalCenterId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Department>()
            .WithMany()
            .HasForeignKey(s => s.DepartmentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => new { s.HospitalCenterId, s.DepartmentId, s.StartAtUtc });
        builder.HasIndex(s => new { s.DoctorUserId, s.StartAtUtc, s.EndAtUtc });
        builder.HasIndex(s => s.Status);
        // Reporting engine: slot utilization per tenant center and period.
        builder.HasIndex(s => new { s.HospitalCenterId, s.StartAtUtc });

        builder.HasQueryFilter(s => !s.IsDeleted);
    }
}
