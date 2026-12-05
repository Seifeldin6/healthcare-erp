using Erp.Modules.HospitalBookings.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class BookingHistoryConfiguration : IEntityTypeConfiguration<BookingHistory>
{
    public void Configure(EntityTypeBuilder<BookingHistory> builder)
    {
        builder.ToTable("booking_histories", "hospital_bookings");

        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();

        builder.Property(h => h.BookingId).IsRequired();
        builder.HasIndex(h => h.BookingId);

        builder.HasOne<HospitalBooking>()
            .WithMany()
            .HasForeignKey(h => h.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(h => h.ActionType).IsRequired().HasConversion<string>();
        builder.Property(h => h.PerformedByUserId).IsRequired();
        builder.Property(h => h.PerformedByRole).IsRequired().HasMaxLength(64);
        builder.Property(h => h.PreviousStartUtc).HasColumnType("timestamptz");
        builder.Property(h => h.NewStartUtc).HasColumnType("timestamptz");
        builder.Property(h => h.Notes).HasMaxLength(1024);
        builder.Property(h => h.OccurredAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(h => h.IsDeleted).IsRequired();

        builder.HasQueryFilter(h => !h.IsDeleted);
    }
}
