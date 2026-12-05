using Erp.Modules.HospitalBookings.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class BookingNotificationConfiguration : IEntityTypeConfiguration<BookingNotification>
{
    public void Configure(EntityTypeBuilder<BookingNotification> builder)
    {
        builder.ToTable("booking_notifications", "hospital_bookings");

        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();

        builder.Property(n => n.BookingId).IsRequired();
        builder.HasIndex(n => n.BookingId);
        builder.Property(n => n.PatientId).IsRequired();
        builder.HasIndex(n => n.PatientId);

        builder.HasOne<HospitalBooking>()
            .WithMany()
            .HasForeignKey(n => n.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(n => n.NotificationType).IsRequired().HasMaxLength(64);
        builder.Property(n => n.Message).IsRequired().HasMaxLength(1024);
        builder.Property(n => n.IsRead).IsRequired();
        builder.Property(n => n.CreatedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(n => n.IsDeleted).IsRequired();

        builder.HasQueryFilter(n => !n.IsDeleted);
    }
}
