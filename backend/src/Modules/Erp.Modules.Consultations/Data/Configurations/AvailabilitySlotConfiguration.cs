using Erp.Modules.Consultations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Consultations.Data.Configurations;

public class AvailabilitySlotConfiguration : IEntityTypeConfiguration<AvailabilitySlot>
{
    public void Configure(EntityTypeBuilder<AvailabilitySlot> builder)
    {
        builder.ToTable("availability_slots", "consultations");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Id)
            .ValueGeneratedNever();

        builder.Property(s => s.ConsultantProfileId)
            .IsRequired();

        builder.HasOne<ConsultantProfile>()
            .WithMany()
            .HasForeignKey(s => s.ConsultantProfileId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(s => s.StartAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(s => s.EndAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(s => s.Status)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(s => s.ConsultationId);

        builder.HasIndex(s => s.ConsultationId);
        builder.HasIndex(s => new { s.ConsultantProfileId, s.StartAtUtc, s.EndAtUtc });
        builder.HasIndex(s => new { s.Status, s.HeldUntilUtc });

        builder.Property(s => s.HeldUntilUtc)
            .HasColumnType("timestamptz");

        builder.Property(s => s.RowVersion)
            .IsRowVersion();

        builder.Property(s => s.IsDeleted)
            .IsRequired();

        builder.HasQueryFilter(s => !s.IsDeleted);
    }
}
