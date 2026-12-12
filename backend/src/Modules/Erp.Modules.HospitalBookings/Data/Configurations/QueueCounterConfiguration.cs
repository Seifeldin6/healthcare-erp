using Erp.Modules.HospitalBookings.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class QueueCounterConfiguration : IEntityTypeConfiguration<QueueCounter>
{
    public void Configure(EntityTypeBuilder<QueueCounter> builder)
    {
        builder.ToTable("queue_counters", "hospital_bookings");
        builder.HasKey(c => new { c.HospitalCenterId, c.DepartmentId, c.QueueDate });
        builder.Property(c => c.QueueDate).HasColumnType("date");
        builder.Property(c => c.LastNumber).IsRequired();
    }
}
