using Erp.Modules.Consultations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Consultations.Data.Configurations;

public class PrescriptionItemConfiguration : IEntityTypeConfiguration<PrescriptionItem>
{
    public void Configure(EntityTypeBuilder<PrescriptionItem> builder)
    {
        builder.ToTable("prescription_items", "consultations");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Id)
            .ValueGeneratedNever();

        builder.Property(i => i.PrescriptionId)
            .IsRequired();

        builder.HasIndex(i => i.PrescriptionId);

        builder.Property(i => i.ItemType)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(i => i.HerbId);

        builder.HasIndex(i => i.HerbId);

        builder.HasOne<HerbsCatalog>()
            .WithMany()
            .HasForeignKey(i => i.HerbId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Property(i => i.Name)
            .IsRequired()
            .HasMaxLength(256);

        builder.Property(i => i.Dosage)
            .IsRequired()
            .HasMaxLength(256);

        builder.Property(i => i.Frequency)
            .HasMaxLength(256);

        builder.Property(i => i.Duration)
            .HasMaxLength(128);

        builder.Property(i => i.Instructions)
            .HasMaxLength(1024);

        builder.Property(i => i.IsDeleted)
            .IsRequired();

        builder.HasQueryFilter(i => !i.IsDeleted);
    }
}
