using Erp.Modules.HospitalBookings.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class HospitalBookingConfiguration : IEntityTypeConfiguration<HospitalBooking>
{
    public void Configure(EntityTypeBuilder<HospitalBooking> builder)
    {
        builder.ToTable("bookings", "hospital_bookings");

        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();

        builder.Property(b => b.BookingNumber).IsRequired().HasMaxLength(64);
        builder.HasIndex(b => b.BookingNumber).IsUnique();

        builder.Property(b => b.HospitalCenterId).IsRequired();
        builder.Property(b => b.DepartmentId).IsRequired();
        builder.Property(b => b.ScheduleSlotId);
        builder.Property(b => b.PatientId).IsRequired();
        builder.Property(b => b.DoctorUserId).IsRequired();
        builder.Property(b => b.DoctorName).IsRequired().HasMaxLength(256);
        builder.Property(b => b.Specialty).IsRequired().HasMaxLength(128);

        builder.Property(b => b.BookingType).IsRequired().HasConversion<string>();
        builder.Property(b => b.Priority).IsRequired().HasConversion<string>();
        builder.Property(b => b.Status).IsRequired().HasConversion<string>();
        builder.Property(b => b.PaymentMethod).IsRequired().HasConversion<string>();
        builder.Property(b => b.PaymentStatus).IsRequired().HasConversion<string>();
        builder.Property(b => b.PaidAmount).IsRequired().HasPrecision(18, 2);
        builder.Property(b => b.Currency).IsRequired().HasMaxLength(10);
        builder.Property(b => b.PaidAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.CancellationReason).HasMaxLength(1000);
        builder.Property(b => b.CancelledAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.CancelledByUserId);

        builder.Property(b => b.ScheduledStartUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(b => b.ScheduledEndUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(b => b.BookedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(b => b.ArrivedAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.QueueNumber).IsRequired();

        builder.Property(b => b.ReferralSourceType).HasMaxLength(64);
        builder.Property(b => b.ReferralReferenceId);
        builder.Property(b => b.ReferralNotes).HasMaxLength(1024);
        builder.Property(b => b.RowVersion).IsRowVersion();
        builder.Property(b => b.IsDeleted).IsRequired();

        builder.HasOne<HospitalCenter>()
            .WithMany()
            .HasForeignKey(b => b.HospitalCenterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Department>()
            .WithMany()
            .HasForeignKey(b => b.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PractitionerScheduleSlot>()
            .WithMany()
            .HasForeignKey(b => b.ScheduleSlotId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(b => b.PatientId);
        builder.HasIndex(b => b.ScheduleSlotId);
        builder.HasIndex(b => new { b.DoctorUserId, b.ScheduledStartUtc });
        builder.HasIndex(b => new { b.HospitalCenterId, b.Status, b.ScheduledStartUtc });

        builder.HasQueryFilter(b => !b.IsDeleted);
    }
}
