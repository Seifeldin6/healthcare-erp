using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Inpatient.Data.Configurations;

internal static class ClinicalRecordMapping
{
    public static void MapClinicalRecord<T>(this EntityTypeBuilder<T> builder, string table) where T : ClinicalRecord
    {
        builder.ToTable(table, InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.AuthorRole).IsRequired().HasMaxLength(32);
        builder.Property(x => x.RecordedOnDeviceAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.CorrectionKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.CorrectionReason).HasMaxLength(1000);
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.TenantId);
        builder.HasIndex(x => x.CorrectsRecordId);
    }
}

public class VitalSignsRecordConfiguration : IEntityTypeConfiguration<VitalSignsRecord>
{
    public void Configure(EntityTypeBuilder<VitalSignsRecord> builder)
    {
        builder.MapClinicalRecord("vital_signs");
        builder.Property(x => x.SpO2Scale).IsRequired().HasConversion<string>().HasMaxLength(10);
        builder.Property(x => x.Consciousness).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.OxygenFlowLitresPerMinute).HasPrecision(6, 2);
        builder.Property(x => x.OxygenDevice).HasMaxLength(100);
        builder.Property(x => x.TemperatureCelsius).HasPrecision(4, 1);
        builder.Property(x => x.BloodGlucose).HasPrecision(6, 1);
        builder.Property(x => x.WeightKg).HasPrecision(6, 2);
        builder.Property(x => x.TakenAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.EarlyWarningBand).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.ScoringScheme).HasMaxLength(20);
        builder.Property(x => x.PolicyVersion).HasMaxLength(40);
        builder.Property(x => x.NotScoredReason).HasMaxLength(40);
        builder.HasIndex(x => new { x.AdmissionId, x.TakenAtUtc });
    }
}

public class EarlyWarningAlertConfiguration : IEntityTypeConfiguration<EarlyWarningAlert>
{
    public void Configure(EntityTypeBuilder<EarlyWarningAlert> builder)
    {
        builder.ToTable("early_warning_alerts", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Band).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.OpenedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.AcknowledgedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.ResponseNote).HasMaxLength(2000);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<VitalSignsRecord>().WithMany().HasForeignKey(x => x.VitalSignsRecordId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.OpenedAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.WardId, x.AcknowledgedAtUtc });
    }
}

public class MedicationOrderConfiguration : IEntityTypeConfiguration<MedicationOrder>
{
    public void Configure(EntityTypeBuilder<MedicationOrder> builder)
    {
        builder.ToTable("medication_orders", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.DrugName).IsRequired().HasMaxLength(256);
        builder.Property(x => x.DrugCatalogCode).HasMaxLength(64);
        builder.Property(x => x.DoseAmount).HasPrecision(12, 3);
        builder.Property(x => x.DoseUnit).IsRequired().HasMaxLength(20);
        builder.Property(x => x.Route).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ScheduleType).IsRequired().HasConversion<string>().HasMaxLength(12);
        builder.Property(x => x.TimesOfDayCsv).IsRequired().HasMaxLength(200);
        builder.Property(x => x.StartAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.EndAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.Instructions).HasMaxLength(2000);
        builder.Property(x => x.PriceListCode).HasMaxLength(50);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.DiscontinuedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.DiscontinueReason).HasMaxLength(1000);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.Status });
        builder.HasIndex(x => x.TenantId);
    }
}

public class MedicationAdministrationConfiguration : IEntityTypeConfiguration<MedicationAdministration>
{
    public void Configure(EntityTypeBuilder<MedicationAdministration> builder)
    {
        builder.MapClinicalRecord("medication_administrations");
        builder.Property(x => x.ScheduledForUtc).HasColumnType("timestamptz");
        builder.Property(x => x.Outcome).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.OutcomeReason).HasMaxLength(1000);
        builder.Property(x => x.AmountGiven).HasPrecision(12, 3);
        builder.Property(x => x.Unit).HasMaxLength(20);
        builder.Property(x => x.Route).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Site).HasMaxLength(100);
        builder.Property(x => x.AdministeredAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.DuplicateReason).HasMaxLength(1000);
        builder.HasOne<MedicationOrder>().WithMany().HasForeignKey(x => x.MedicationOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.MedicationOrderId, x.AdministeredAtUtc });
        builder.HasIndex(x => x.DoseId);
        builder.HasIndex(x => x.AdmissionId);
    }
}

public class ClinicalNoteConfiguration : IEntityTypeConfiguration<ClinicalNote>
{
    public void Configure(EntityTypeBuilder<ClinicalNote> builder)
    {
        builder.MapClinicalRecord("clinical_notes");
        builder.Property(x => x.Kind).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Text).IsRequired().HasMaxLength(8000);
        builder.HasIndex(x => new { x.AdmissionId, x.CreatedAt });
    }
}

public class ProcedureRecordConfiguration : IEntityTypeConfiguration<ProcedureRecord>
{
    public void Configure(EntityTypeBuilder<ProcedureRecord> builder)
    {
        builder.MapClinicalRecord("procedure_records");
        builder.Property(x => x.ServiceCode).IsRequired().HasMaxLength(50);
        builder.Property(x => x.PerformedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.Notes).HasMaxLength(4000);
        builder.HasIndex(x => new { x.AdmissionId, x.PerformedAtUtc });
    }
}

public class ConsumableUsageConfiguration : IEntityTypeConfiguration<ConsumableUsage>
{
    public void Configure(EntityTypeBuilder<ConsumableUsage> builder)
    {
        builder.MapClinicalRecord("consumable_usages");
        builder.Property(x => x.ServiceCode).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Quantity).HasPrecision(12, 3);
        builder.Property(x => x.UsedAtUtc).HasColumnType("timestamptz");
        builder.HasOne<ProcedureRecord>().WithMany().HasForeignKey(x => x.ProcedureRecordId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.UsedAtUtc });
    }
}

public class WardTaskConfiguration : IEntityTypeConfiguration<WardTask>
{
    public void Configure(EntityTypeBuilder<WardTask> builder)
    {
        builder.ToTable("ward_tasks", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(256);
        builder.Property(x => x.Details).HasMaxLength(2000);
        builder.Property(x => x.DueAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.ShiftCode).HasMaxLength(20);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.CompletedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.CancelledAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.CancelReason).HasMaxLength(1000);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.WardId, x.Status, x.DueAtUtc });
    }
}

public class HandoverSessionConfiguration : IEntityTypeConfiguration<HandoverSession>
{
    public void Configure(EntityTypeBuilder<HandoverSession> builder)
    {
        builder.ToTable("handover_sessions", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.ShiftCode).IsRequired().HasMaxLength(20);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.GivenAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.AcknowledgedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.AcknowledgmentNote).HasMaxLength(2000);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Ward>().WithMany().HasForeignKey(x => x.WardId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.HandoverSessionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.WardId, x.ShiftDate });
        builder.HasIndex(x => new { x.ReceivingNurseUserId, x.Status });
    }
}

public class HandoverEntryConfiguration : IEntityTypeConfiguration<HandoverEntry>
{
    public void Configure(EntityTypeBuilder<HandoverEntry> builder)
    {
        builder.ToTable("handover_entries", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Situation).HasMaxLength(4000);
        builder.Property(x => x.Background).HasMaxLength(4000);
        builder.Property(x => x.Assessment).HasMaxLength(4000);
        builder.Property(x => x.Recommendation).HasMaxLength(4000);
        builder.Property(x => x.CreatedAt).HasColumnType("timestamptz");
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.AdmissionId);
    }
}

public class MedicationSafetyFlagConfiguration : IEntityTypeConfiguration<MedicationSafetyFlag>
{
    public void Configure(EntityTypeBuilder<MedicationSafetyFlag> builder)
    {
        builder.ToTable("medication_safety_flags", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Kind).IsRequired().HasMaxLength(40);
        builder.Property(x => x.RaisedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.ReviewedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.ReviewOutcome).HasMaxLength(2000);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicationAdministration>().WithMany().HasForeignKey(x => x.AdministrationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.ReviewedAtUtc });
        builder.HasIndex(x => x.TenantId);
    }
}
