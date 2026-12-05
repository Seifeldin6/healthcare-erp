using Erp.Modules.HospitalBookings.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.HospitalBookings.Data.Configurations;

public class VisitPrescriptionItemConfiguration : IEntityTypeConfiguration<VisitPrescriptionItem>
{
    public void Configure(EntityTypeBuilder<VisitPrescriptionItem> builder)
    {
        builder.ToTable("visit_prescription_items", "hospital_bookings");

        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();

        builder.Property(i => i.VisitPrescriptionId).IsRequired();
        builder.HasIndex(i => i.VisitPrescriptionId);

        builder.Property(i => i.MedicationName).IsRequired().HasMaxLength(256);
        builder.Property(i => i.Dosage).IsRequired().HasMaxLength(256);
        builder.Property(i => i.Frequency).HasMaxLength(256);
        builder.Property(i => i.Duration).HasMaxLength(128);
        builder.Property(i => i.Instructions).HasMaxLength(1024);
        builder.Property(i => i.IsDeleted).IsRequired();

        builder.HasQueryFilter(i => !i.IsDeleted);
    }
}
