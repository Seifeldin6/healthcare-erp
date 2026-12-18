using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("departments", "hospital_bookings");

        builder.HasKey(d => d.Id);

        builder.IsSyncTracked("hospital_bookings");
        builder.Property(d => d.Id).ValueGeneratedNever();

        builder.Property(d => d.HospitalCenterId).IsRequired();
        builder.HasIndex(d => d.HospitalCenterId);

        builder.HasOne<HospitalCenter>()
            .WithMany()
            .HasForeignKey(d => d.HospitalCenterId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(d => d.Name).IsRequired().HasMaxLength(256);
        builder.Property(d => d.Specialty).IsRequired().HasMaxLength(128);
        builder.HasIndex(d => d.Specialty);
        builder.Property(d => d.RoomNumber).HasMaxLength(64);
        builder.Property(d => d.IsActive).IsRequired();
        builder.Property(d => d.IsDeleted).IsRequired();

        builder.HasQueryFilter(d => !d.IsDeleted);
    }
}
