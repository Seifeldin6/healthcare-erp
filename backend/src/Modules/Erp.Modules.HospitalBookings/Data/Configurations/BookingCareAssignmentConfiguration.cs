using Erp.Modules.HospitalBookings.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class BookingCareAssignmentConfiguration : IEntityTypeConfiguration<BookingCareAssignment>
{
    public void Configure(EntityTypeBuilder<BookingCareAssignment> builder)
    {
        builder.ToTable("booking_care_assignments", "hospital_bookings");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Ignore(a => a.IsActive);

        builder.Property(a => a.NurseUserId).IsRequired();
        builder.Property(a => a.AssignedByUserId).IsRequired();
        builder.Property(a => a.AssignedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(a => a.UnassignedAtUtc).HasColumnType("timestamptz");

        builder.HasIndex(a => a.BookingId);
        builder.HasIndex(a => new { a.NurseUserId, a.BookingId });
        builder.HasIndex(a => new { a.BookingId, a.NurseUserId })
            .IsUnique()
            .HasFilter("\"UnassignedAtUtc\" IS NULL")
            .HasDatabaseName("IX_booking_care_assignments_one_open_per_nurse");
    }
}
