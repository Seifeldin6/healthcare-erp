using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class HospitalCenterConfiguration : IEntityTypeConfiguration<HospitalCenter>
{
    public void Configure(EntityTypeBuilder<HospitalCenter> builder)
    {
        builder.ToTable("hospital_centers", "hospital_bookings");

        builder.HasKey(h => h.Id);

        builder.IsSyncTracked("hospital_bookings");
        builder.Property(h => h.Id).ValueGeneratedNever();

        builder.Property(h => h.TenantId).IsRequired();
        builder.HasIndex(h => h.TenantId);

        builder.Property(h => h.Name).IsRequired().HasMaxLength(256);
        builder.Property(h => h.CenterType).IsRequired().HasConversion<string>();
        builder.Property(h => h.Address).HasMaxLength(512);
        builder.Property(h => h.Phone).HasMaxLength(32);
        builder.Property(h => h.AllowReceptionRescheduleOrSwap).IsRequired();
        builder.Property(h => h.IsActive).IsRequired();
        builder.Property(h => h.IsDeleted).IsRequired();
        builder.Property(h => h.CreatedAtUtc).IsRequired().HasColumnType("timestamptz");

        builder.HasQueryFilter(h => !h.IsDeleted);
    }
}
