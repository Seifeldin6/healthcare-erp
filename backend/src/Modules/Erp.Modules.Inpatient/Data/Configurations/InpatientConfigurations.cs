using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Inpatient.Data.Configurations;

public class RoomTypeConfiguration : IEntityTypeConfiguration<RoomType>
{
    public void Configure(EntityTypeBuilder<RoomType> builder)
    {
        builder.ToTable("room_types", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Code).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(256);
        builder.Property(x => x.ElectiveDepositAmount).HasPrecision(18, 2);
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public class WardConfiguration : IEntityTypeConfiguration<Ward>
{
    public void Configure(EntityTypeBuilder<Ward> builder)
    {
        builder.ToTable("wards", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Code).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(256);
        builder.Property(x => x.WardType).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.GenderPolicy).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.BranchId, x.Code }).IsUnique();
    }
}

public class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("rooms", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Code).IsRequired().HasMaxLength(50);
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Ward>().WithMany().HasForeignKey(x => x.WardId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RoomType>().WithMany().HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.WardId, x.Code }).IsUnique();
        builder.HasIndex(x => x.TenantId);
    }
}

public class BedConfiguration : IEntityTypeConfiguration<Bed>
{
    public void Configure(EntityTypeBuilder<Bed> builder)
    {
        builder.ToTable("beds", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Label).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.StatusChangedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.ReservedUntilUtc).HasColumnType("timestamptz");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Room>().WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.RoomId, x.Label }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => new { x.Status, x.ReservedUntilUtc });
    }
}

public class BedStatusHistoryConfiguration : IEntityTypeConfiguration<BedStatusHistory>
{
    public void Configure(EntityTypeBuilder<BedStatusHistory> builder)
    {
        builder.ToTable("bed_status_history", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.FromStatus).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ToStatus).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Reason).HasMaxLength(1000);
        builder.Property(x => x.ChangedAtUtc).HasColumnType("timestamptz");
        builder.HasOne<Bed>().WithMany().HasForeignKey(x => x.BedId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.BedId, x.ChangedAtUtc });
    }
}

public class InpatientSettingsConfiguration : IEntityTypeConfiguration<InpatientSettings>
{
    public void Configure(EntityTypeBuilder<InpatientSettings> builder)
    {
        builder.ToTable("inpatient_settings", InpatientDbContext.Schema);
        builder.HasKey(x => x.TenantId);
        builder.Property(x => x.TenantId).ValueGeneratedNever();
        builder.Property(x => x.UpdatedAtUtc).HasColumnType("timestamptz");
    }
}

public class AdmissionRequestConfiguration : IEntityTypeConfiguration<AdmissionRequest>
{
    public void Configure(EntityTypeBuilder<AdmissionRequest> builder)
    {
        builder.ToTable("admission_requests", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.SourceType).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.RequestedByRole).IsRequired().HasMaxLength(32);
        builder.Property(x => x.AdmissionType).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.RequestedWardType).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.ClinicalReason).HasMaxLength(4000);
        builder.Property(x => x.ProvisionalDiagnosisCode).HasMaxLength(16);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ExpiresAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.ClosedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.CancelReason).HasMaxLength(1000);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
        builder.HasIndex(x => x.PatientId);
    }
}

public class AdmissionConfiguration : IEntityTypeConfiguration<Admission>
{
    public void Configure(EntityTypeBuilder<Admission> builder)
    {
        builder.ToTable("admissions", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.AdmissionNumber).IsRequired().HasMaxLength(20);
        builder.Property(x => x.AdmissionType).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.DischargeType).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.AdmittedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.DischargeOrderedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.DischargedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.CancelledAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.CancelReason).HasMaxLength(1000);
        builder.Property(x => x.EarlyWarningExclusionReason).HasMaxLength(1000);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.Ignore(x => x.NewRecords);

        builder.HasMany(x => x.Stays).WithOne().HasForeignKey(s => s.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.CareTeam).WithOne().HasForeignKey(m => m.AdmissionId).OnDelete(DeleteBehavior.Restrict);

        // One open admission per patient and tenant.
        builder.HasIndex(x => new { x.TenantId, x.PatientId })
            .IsUnique()
            .HasFilter("\"Status\" IN ('Admitted', 'DischargeOrdered')")
            .HasDatabaseName(InpatientConstraints.OpenAdmissionPerPatient);
        builder.HasIndex(x => new { x.BranchId, x.AdmissionSequence }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => new { x.CurrentWardId, x.Status });
        builder.HasIndex(x => x.PatientId);
    }
}

public class BedStayConfiguration : IEntityTypeConfiguration<BedStay>
{
    public void Configure(EntityTypeBuilder<BedStay> builder)
    {
        builder.ToTable("bed_stays", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RoomTypeCode).IsRequired().HasMaxLength(50);
        builder.Property(x => x.StartedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.EndedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.EndReason).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.TransferReason).HasMaxLength(1000);
        builder.HasOne<Bed>().WithMany().HasForeignKey(x => x.BedId).OnDelete(DeleteBehavior.Restrict);

        // A bed holds at most one open stay: the final guard against two patients in one bed.
        builder.HasIndex(x => x.BedId)
            .IsUnique()
            .HasFilter("\"EndedAtUtc\" IS NULL")
            .HasDatabaseName(InpatientConstraints.OpenStayPerBed);
        builder.HasIndex(x => new { x.BedId, x.StartedAtUtc });
    }
}

public class CareTeamMemberConfiguration : IEntityTypeConfiguration<AdmissionCareTeamMember>
{
    public void Configure(EntityTypeBuilder<AdmissionCareTeamMember> builder)
    {
        builder.ToTable("admission_care_team", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Role).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.AddedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.RemovedAtUtc).HasColumnType("timestamptz");
        builder.Ignore(x => x.IsActive);
        builder.HasIndex(x => new { x.AdmissionId, x.UserId }).IsUnique().HasFilter("\"RemovedAtUtc\" IS NULL");
        builder.HasIndex(x => x.UserId);
    }
}

public class AdmissionHistoryConfiguration : IEntityTypeConfiguration<AdmissionHistory>
{
    public void Configure(EntityTypeBuilder<AdmissionHistory> builder)
    {
        builder.ToTable("admission_history", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Action).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.ActorRole).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Reason).HasMaxLength(1000);
        builder.Property(x => x.OccurredAtUtc).HasColumnType("timestamptz");
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.OccurredAtUtc });
    }
}

public class DischargeSummaryConfiguration : IEntityTypeConfiguration<DischargeSummary>
{
    public void Configure(EntityTypeBuilder<DischargeSummary> builder)
    {
        builder.ToTable("discharge_summaries", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.PrimaryDiagnosisCode).IsRequired().HasMaxLength(16);
        builder.Property(x => x.SecondaryDiagnosisCodesJson).IsRequired().HasColumnType("jsonb");
        builder.Property(x => x.Summary).IsRequired().HasMaxLength(8000);
        builder.Property(x => x.DischargeMedicationsJson).IsRequired().HasColumnType("jsonb");
        builder.Property(x => x.FollowUpInstructions).HasMaxLength(4000);
        builder.Property(x => x.CreatedAtUtc).HasColumnType("timestamptz");
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.Version }).IsUnique();
    }
}

public class StayChargeDayConfiguration : IEntityTypeConfiguration<StayChargeDay>
{
    public void Configure(EntityTypeBuilder<StayChargeDay> builder)
    {
        builder.ToTable("stay_charge_days", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RoomTypeCode).IsRequired().HasMaxLength(50);
        builder.Property(x => x.CensusAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.PriceSource).IsRequired().HasMaxLength(32);
        builder.Property(x => x.VoidedAtUtc).HasColumnType("timestamptz");
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.StayDate }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.StayDate });
    }
}

public class AdmissionDepositConfiguration : IEntityTypeConfiguration<AdmissionDeposit>
{
    public void Configure(EntityTypeBuilder<AdmissionDeposit> builder)
    {
        builder.ToTable("admission_deposits", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3);
        builder.Property(x => x.Method).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ReceiptNumber).IsRequired().HasMaxLength(20);
        builder.Property(x => x.ProvisionalReceiptReference).HasMaxLength(64);
        builder.Property(x => x.ReceivedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.BranchId, x.ReceiptSequence }).IsUnique();
        builder.HasIndex(x => x.AdmissionId);
        builder.HasIndex(x => x.CashDrawerShiftId);
        builder.HasIndex(x => x.TenantId);
    }
}

public class AdmissionDepositRefundConfiguration : IEntityTypeConfiguration<AdmissionDepositRefund>
{
    public void Configure(EntityTypeBuilder<AdmissionDepositRefund> builder)
    {
        builder.ToTable("admission_deposit_refunds", InpatientDbContext.Schema);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.IsSyncTracked(InpatientDbContext.Schema);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3);
        builder.Property(x => x.Method).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.RefundedAtUtc).HasColumnType("timestamptz");
        builder.Property(x => x.CreatedBy).HasMaxLength(64);
        builder.Property(x => x.UpdatedBy).HasMaxLength(64);
        builder.HasOne<Admission>().WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.AdmissionId);
        builder.HasIndex(x => x.CashDrawerShiftId);
        builder.HasIndex(x => x.TenantId);
    }
}

public class AdmissionCounterConfiguration : IEntityTypeConfiguration<AdmissionCounter>
{
    public void Configure(EntityTypeBuilder<AdmissionCounter> builder)
    {
        builder.ToTable("admission_counters", InpatientDbContext.Schema);
        builder.HasKey(x => x.BranchId);
        builder.Property(x => x.BranchId).ValueGeneratedNever();
    }
}

public class DepositReceiptCounterConfiguration : IEntityTypeConfiguration<DepositReceiptCounter>
{
    public void Configure(EntityTypeBuilder<DepositReceiptCounter> builder)
    {
        builder.ToTable("deposit_receipt_counters", InpatientDbContext.Schema);
        builder.HasKey(x => x.BranchId);
        builder.Property(x => x.BranchId).ValueGeneratedNever();
    }
}

public static class InpatientConstraints
{
    public const string OpenAdmissionPerPatient = "UX_admissions_open_patient";
    public const string OpenStayPerBed = "UX_bed_stays_open_bed";
}
