using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class LegalDocumentConfiguration : IEntityTypeConfiguration<LegalDocument>
{
    public void Configure(EntityTypeBuilder<LegalDocument> builder)
    {
        builder.ToTable("legal_documents", "core");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.DocumentType).IsRequired().HasConversion<string>().HasMaxLength(64);
        builder.Property(d => d.Audience).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(d => new { d.DocumentType, d.Audience }).IsUnique();
    }
}

public class LegalDocumentVersionConfiguration : IEntityTypeConfiguration<LegalDocumentVersion>
{
    public void Configure(EntityTypeBuilder<LegalDocumentVersion> builder)
    {
        builder.ToTable("legal_document_versions", "core");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();

        builder.HasOne<LegalDocument>()
            .WithMany()
            .HasForeignKey(v => v.LegalDocumentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(v => v.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(v => v.TitleAr).IsRequired().HasMaxLength(300);
        builder.Property(v => v.TitleEn).IsRequired().HasMaxLength(300);
        builder.Property(v => v.BodyAr).IsRequired();
        builder.Property(v => v.BodyEn).IsRequired();
        builder.Property(v => v.ContentSha256).IsRequired().HasMaxLength(64);
        builder.Property(v => v.EffectiveAtUtc).HasColumnType("timestamptz");
        builder.Property(v => v.PublishedAtUtc).HasColumnType("timestamptz");
        builder.Property(v => v.RetiredAtUtc).HasColumnType("timestamptz");
        builder.Property(v => v.PublicationReason).HasMaxLength(1000);
        builder.Property(v => v.RowVersion).IsRowVersion();

        builder.HasIndex(v => new { v.LegalDocumentId, v.VersionNumber }).IsUnique();
        builder.HasIndex(v => v.LegalDocumentId)
            .IsUnique()
            .HasFilter("\"Status\" = 'Published'")
            .HasDatabaseName("IX_legal_document_versions_one_published");
    }
}

public class LegalAcceptanceConfiguration : IEntityTypeConfiguration<LegalAcceptance>
{
    public void Configure(EntityTypeBuilder<LegalAcceptance> builder)
    {
        builder.ToTable("legal_acceptances", "core");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();

        builder.HasOne<LegalDocumentVersion>()
            .WithMany()
            .HasForeignKey(a => a.DocumentVersionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(a => a.AcceptedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(a => a.Channel).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.ClientInfo).HasMaxLength(200);
        builder.Property(a => a.IpAddress).HasMaxLength(64);
        builder.Property(a => a.Locale).IsRequired().HasMaxLength(8);

        builder.HasIndex(a => new { a.UserId, a.DocumentVersionId }).IsUnique();
    }
}

public class PatientConsentConfiguration : IEntityTypeConfiguration<PatientConsent>
{
    public void Configure(EntityTypeBuilder<PatientConsent> builder)
    {
        builder.ToTable("patient_consents", "core");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Ignore(c => c.IsActive);

        builder.HasOne<Patient>()
            .WithMany()
            .HasForeignKey(c => c.PatientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LegalDocumentVersion>()
            .WithMany()
            .HasForeignKey(c => c.DocumentVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(c => c.ConsentType).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(c => c.Method).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(c => c.WithdrawalMethod).HasConversion<string>().HasMaxLength(32);
        builder.Property(c => c.PaperReference).HasMaxLength(100);
        builder.Property(c => c.GrantedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(c => c.WithdrawnAtUtc).HasColumnType("timestamptz");
        builder.Property(c => c.RowVersion).IsRowVersion();

        builder.HasIndex(c => new { c.PatientId, c.ConsentType, c.GrantedAtUtc });
        builder.HasIndex(c => new { c.PatientId, c.ConsentType })
            .IsUnique()
            .HasFilter("\"WithdrawnAtUtc\" IS NULL")
            .HasDatabaseName("IX_patient_consents_one_active");
    }
}
