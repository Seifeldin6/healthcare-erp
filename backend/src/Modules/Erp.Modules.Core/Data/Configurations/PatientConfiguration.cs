using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> builder)
    {
        builder.ToTable("patients", "core");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .ValueGeneratedNever();

        builder.Property(p => p.UserId)
            .IsRequired();

        builder.HasIndex(p => p.UserId)
            .IsUnique();

        // The pre-15b plaintext column keeps its name until a later release drops it; the startup backfill empties it.
        builder.Property(p => p.LegacyNationalId)
            .HasColumnName("NationalId")
            .HasMaxLength(64);

        builder.HasIndex(p => p.LegacyNationalId)
            .HasFilter("\"NationalId\" IS NOT NULL")
            .HasDatabaseName("IX_patients_legacy_national_id_pending");

        builder.Property(p => p.NationalIdKeyId).HasMaxLength(32);
        builder.Property(p => p.NationalIdLast4).HasMaxLength(4);
        builder.HasIndex(p => p.NationalIdHash)
            .IsUnique()
            .HasFilter("\"NationalIdHash\" IS NOT NULL");

        // A passport number is unique per nationality: the nationality is part of the hashed value.
        builder.Property(p => p.Nationality).HasMaxLength(2);
        builder.Property(p => p.PassportNumberKeyId).HasMaxLength(32);
        builder.Property(p => p.PassportNumberLast4).HasMaxLength(4);
        builder.HasIndex(p => p.PassportNumberHash)
            .IsUnique()
            .HasFilter("\"PassportNumberHash\" IS NOT NULL");

        builder.Ignore(p => p.HasNationalId);
        builder.Ignore(p => p.HasPassport);

        builder.Property(p => p.DateOfBirth)
            .IsRequired()
            .HasColumnType("date");

        builder.Property(p => p.Gender)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(p => p.BloodType)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(p => p.WeightKg)
            .IsRequired()
            .HasPrecision(18, 2);

        builder.Property(p => p.HeightCm)
            .IsRequired()
            .HasPrecision(18, 2);

        builder.Property(p => p.WeightRecordedAtUtc)
            .HasColumnType("timestamptz");

        builder.Property(p => p.EmergencyContactName)
            .HasMaxLength(256);

        builder.Property(p => p.EmergencyContactPhone)
            .HasMaxLength(32);

        builder.Property(p => p.IsDeleted)
            .IsRequired();

        builder.Property(p => p.CreatedAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(p => p.RegisteredByTenantId);
        builder.Property(p => p.MergedIntoPatientId);
        builder.HasIndex(p => p.MergedIntoPatientId).HasFilter("\"MergedIntoPatientId\" IS NOT NULL");

        // Duplicate detection compares date of birth (with the normalized name) inside a tenant's files.
        builder.HasIndex(p => p.DateOfBirth);

        builder.HasQueryFilter(p => !p.IsDeleted);
    }
}
