using Erp.Modules.Consultations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Consultations.Data.Configurations;

public class ConsultationConfiguration : IEntityTypeConfiguration<Consultation>
{
    public void Configure(EntityTypeBuilder<Consultation> builder)
    {
        builder.ToTable("consultations", "consultations");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id)
            .ValueGeneratedNever();

        builder.Property(c => c.PatientId)
            .IsRequired();

        builder.HasIndex(c => c.PatientId);

        // The acting guardian's consultation list.
        builder.HasIndex(c => c.ActingGuardianPatientId);

        builder.Property(c => c.DependentWeightKg)
            .HasPrecision(5, 2);

        builder.Property(c => c.DependentWeightRecordedAtUtc)
            .HasColumnType("timestamptz");

        builder.Ignore(c => c.IsForDependent);

        builder.Property(c => c.ConsultantProfileId)
            .IsRequired();

        builder.HasIndex(c => c.ConsultantProfileId);

        builder.Property(c => c.AvailabilitySlotId);

        builder.HasIndex(c => c.AvailabilitySlotId);

        builder.HasOne<AvailabilitySlot>()
            .WithMany()
            .HasForeignKey(c => c.AvailabilitySlotId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Property(c => c.ScheduledStartUtc)
            .HasColumnType("timestamptz");

        builder.Property(c => c.ScheduledEndUtc)
            .HasColumnType("timestamptz");

        builder.Property(c => c.TenantId);

        builder.HasIndex(c => c.TenantId);

        // Daily tenant usage snapshot and the console's per-consultant activity count (consultations completed per day).
        builder.HasIndex(c => new { c.CompletedAtUtc, c.ConsultantProfileId });

        builder.Property(c => c.AgreedFeeAmount)
            .IsRequired()
            .HasPrecision(18, 2);

        builder.Property(c => c.RequestedFeeAmount)
            .IsRequired()
            .HasPrecision(18, 2);

        builder.Property(c => c.FeeApprovedAtUtc)
            .HasColumnType("timestamptz");

        builder.Property(c => c.ChiefComplaintAndSymptoms)
            .IsRequired();

        builder.Property(c => c.RefundReferenceId)
            .HasMaxLength(64);

        builder.Property(c => c.RowVersion)
            .IsRowVersion();

        builder.Property(c => c.ClinicalSummaryConsentGranted)
            .IsRequired();

        builder.Property(c => c.Status)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(c => c.RejectionReason);

        builder.Property(c => c.CancellationReason)
            .HasMaxLength(1000);

        builder.Property(c => c.CancelledAtUtc)
            .HasColumnType("timestamptz");

        builder.Property(c => c.CancelledByUserId);

        builder.Property(c => c.IsDeleted)
            .IsRequired();

        builder.Property(c => c.RequestedAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(c => c.ExpiresAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(c => c.AcceptedAtUtc)
            .HasColumnType("timestamptz");

        builder.Property(c => c.CompletedAtUtc)
            .HasColumnType("timestamptz");

        builder.HasQueryFilter(c => !c.IsDeleted);
    }
}
