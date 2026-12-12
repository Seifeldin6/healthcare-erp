using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class HospitalBookingConfiguration : IEntityTypeConfiguration<HospitalBooking>
{
    public void Configure(EntityTypeBuilder<HospitalBooking> builder)
    {
        builder.ToTable("bookings", "hospital_bookings");

        builder.HasKey(b => b.Id);

        builder.IsSyncTracked("hospital_bookings");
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
        builder.Property(b => b.PatientNotes).HasMaxLength(1000);
        builder.Property(b => b.CalledInAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.LastCalledAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.AttendanceConfirmedAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.ReminderSentAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.ReceiptNumber).HasMaxLength(32);
        builder.Property(b => b.ProvisionalReceiptReference).HasMaxLength(64);
        builder.Property(b => b.DeskRefundedAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.RefundedAtUtc).HasColumnType("timestamptz");
        builder.Property(b => b.IsFreeFollowUp).IsRequired().HasDefaultValue(false);
        builder.Property(b => b.RowVersion).IsRowVersion();
        builder.Property(b => b.IsDeleted).IsRequired();

        builder.HasIndex(b => new { b.HospitalCenterId, b.ReceiptSequence })
            .IsUnique()
            .HasFilter("\"ReceiptSequence\" IS NOT NULL");
        builder.HasIndex(b => b.CashDrawerShiftId).HasFilter("\"CashDrawerShiftId\" IS NOT NULL");
        builder.HasIndex(b => b.RefundCashDrawerShiftId).HasFilter("\"RefundCashDrawerShiftId\" IS NOT NULL");
        // A completed visit gives one free follow-up; a cancelled follow-up gives the right back.
        builder.HasIndex(b => b.FollowUpOfBookingId)
            .IsUnique()
            .HasFilter("\"FollowUpOfBookingId\" IS NOT NULL AND \"Status\" <> 'Cancelled' AND NOT \"IsDeleted\"")
            .HasDatabaseName("IX_bookings_one_free_follow_up_per_visit");
        // Reminder sweep: confirmed bookings still without a reminder.
        builder.HasIndex(b => b.ScheduledStartUtc).HasFilter("\"ReminderSentAtUtc\" IS NULL AND \"Status\" = 'Confirmed'")
            .HasDatabaseName("IX_bookings_reminder_due");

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

        builder.HasMany(b => b.CareTeam)
            .WithOne()
            .HasForeignKey(a => a.BookingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(b => b.CareTeam).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(b => b.PatientId);
        builder.HasIndex(b => b.ScheduleSlotId);
        builder.HasIndex(b => new { b.DoctorUserId, b.ScheduledStartUtc });
        builder.HasIndex(b => new { b.HospitalCenterId, b.Status, b.ScheduledStartUtc });
        // Daily tenant usage snapshot (bookings created per day).
        builder.HasIndex(b => b.BookedAtUtc);
        // Reporting engine: bookings, revenue (payments and refunds) and refunds per tenant center and period.
        builder.HasIndex(b => new { b.HospitalCenterId, b.ScheduledStartUtc });
        builder.HasIndex(b => b.PaidAtUtc).HasFilter("\"PaidAtUtc\" IS NOT NULL");
        builder.HasIndex(b => b.CancelledAtUtc).HasFilter("\"CancelledAtUtc\" IS NOT NULL");

        builder.HasQueryFilter(b => !b.IsDeleted);
    }
}
