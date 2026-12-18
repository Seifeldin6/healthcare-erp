using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class CashDrawerShiftConfiguration : IEntityTypeConfiguration<CashDrawerShift>
{
    public void Configure(EntityTypeBuilder<CashDrawerShift> builder)
    {
        builder.ToTable("cash_drawer_shifts", "hospital_bookings");
        builder.HasKey(s => s.Id);
        builder.IsSyncTracked("hospital_bookings");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.OpeningBalance).IsRequired().HasPrecision(18, 2);
        builder.Property(s => s.Currency).IsRequired().HasMaxLength(10);
        builder.Property(s => s.OpenedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(s => s.OpenedOnDeviceAtUtc).HasColumnType("timestamptz");
        builder.Property(s => s.ClosedAtUtc).HasColumnType("timestamptz");
        builder.Property(s => s.CashCollected).HasPrecision(18, 2);
        builder.Property(s => s.CashRefunded).HasPrecision(18, 2);
        builder.Property(s => s.NonCashCollected).HasPrecision(18, 2);
        builder.Property(s => s.ExpectedCash).HasPrecision(18, 2);
        builder.Property(s => s.CountedCash).HasPrecision(18, 2);
        builder.Property(s => s.Variance).HasPrecision(18, 2);
        builder.Property(s => s.ClosingNotes).HasMaxLength(1000);
        builder.Property(s => s.RowVersion).IsRowVersion();

        builder.HasOne<HospitalCenter>().WithMany().HasForeignKey(s => s.HospitalCenterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.TenantId, s.OpenedAtUtc });
        builder.HasIndex(s => new { s.HospitalCenterId, s.ClosedAtUtc });
        // One open drawer per cashier and branch.
        builder.HasIndex(s => new { s.CashierUserId, s.HospitalCenterId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Open' AND NOT \"IsDeleted\"")
            .HasDatabaseName("IX_cash_drawer_shifts_one_open_per_cashier");
        builder.HasQueryFilter(s => !s.IsDeleted);
    }
}

public class ReceiptCounterConfiguration : IEntityTypeConfiguration<ReceiptCounter>
{
    public void Configure(EntityTypeBuilder<ReceiptCounter> builder)
    {
        builder.ToTable("receipt_counters", "hospital_bookings");
        builder.HasKey(c => c.HospitalCenterId);
        builder.Property(c => c.HospitalCenterId).ValueGeneratedNever();
        builder.Property(c => c.LastNumber).IsRequired();
    }
}

public class DoctorWorkingHoursConfiguration : IEntityTypeConfiguration<DoctorWorkingHours>
{
    public void Configure(EntityTypeBuilder<DoctorWorkingHours> builder)
    {
        builder.ToTable("doctor_working_hours", "hospital_bookings");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.Property(w => w.DayOfWeek).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(w => w.StartLocalTime).IsRequired().HasColumnType("time");
        builder.Property(w => w.EndLocalTime).IsRequired().HasColumnType("time");
        builder.HasIndex(w => new { w.DoctorUserId, w.HospitalCenterId });
        builder.HasQueryFilter(w => !w.IsDeleted);
    }
}

public class ScheduleBlockConfiguration : IEntityTypeConfiguration<ScheduleBlock>
{
    public void Configure(EntityTypeBuilder<ScheduleBlock> builder)
    {
        builder.ToTable("schedule_blocks", "hospital_bookings");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Kind).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(b => b.StartUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(b => b.EndUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(b => b.Reason).IsRequired().HasMaxLength(500);
        builder.HasIndex(b => new { b.TenantId, b.StartUtc, b.EndUtc });
        builder.HasIndex(b => new { b.DoctorUserId, b.StartUtc });
        builder.HasQueryFilter(b => !b.IsDeleted);
    }
}

public class WaitlistEntryConfiguration : IEntityTypeConfiguration<WaitlistEntry>
{
    public void Configure(EntityTypeBuilder<WaitlistEntry> builder)
    {
        builder.ToTable("waitlist_entries", "hospital_bookings");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.Ignore(w => w.IsActive);
        builder.Property(w => w.PreferredDate).IsRequired().HasColumnType("date");
        builder.Property(w => w.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(w => w.OfferedAtUtc).HasColumnType("timestamptz");
        builder.Property(w => w.OfferExpiresAtUtc).HasColumnType("timestamptz");
        builder.HasIndex(w => new { w.DoctorUserId, w.HospitalCenterId, w.PreferredDate, w.Status, w.CreatedAt });
        builder.HasIndex(w => w.OfferedBookingId).HasFilter("\"OfferedBookingId\" IS NOT NULL");
        builder.HasIndex(w => new { w.PatientId, w.DoctorUserId, w.HospitalCenterId, w.PreferredDate })
            .IsUnique()
            .HasFilter("\"Status\" IN ('Waiting', 'Offered') AND NOT \"IsDeleted\"")
            .HasDatabaseName("IX_waitlist_entries_one_active_per_patient_day");
        builder.HasQueryFilter(w => !w.IsDeleted);
    }
}

public class DoctorFollowUpPolicyConfiguration : IEntityTypeConfiguration<DoctorFollowUpPolicy>
{
    public void Configure(EntityTypeBuilder<DoctorFollowUpPolicy> builder)
    {
        builder.ToTable("doctor_follow_up_policies", "hospital_bookings");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => new { p.TenantId, p.DoctorUserId }).IsUnique();
        builder.HasQueryFilter(p => !p.IsDeleted);
    }
}

public class VisitFeedbackConfiguration : IEntityTypeConfiguration<VisitFeedback>
{
    public void Configure(EntityTypeBuilder<VisitFeedback> builder)
    {
        builder.ToTable("visit_feedback", "hospital_bookings");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.DoctorName).IsRequired().HasMaxLength(256);
        builder.Property(f => f.Comment).HasMaxLength(1000);
        builder.Property(f => f.SubmittedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.HasIndex(f => f.BookingId).IsUnique();
        builder.HasIndex(f => new { f.TenantId, f.SubmittedAtUtc });
        builder.HasQueryFilter(f => !f.IsDeleted);
    }
}

public class PatientMergeMoveConfiguration : IEntityTypeConfiguration<PatientMergeMove>
{
    public void Configure(EntityTypeBuilder<PatientMergeMove> builder)
    {
        builder.ToTable("patient_merge_moves", "hospital_bookings");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.EntityType).IsRequired().HasMaxLength(32);
        builder.Property(m => m.MovedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(m => m.RevertedAtUtc).HasColumnType("timestamptz");
        builder.HasIndex(m => m.MergeId);
    }
}
