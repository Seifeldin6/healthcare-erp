using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class PatientDocumentConfiguration : IEntityTypeConfiguration<PatientDocument>
{
    public void Configure(EntityTypeBuilder<PatientDocument> builder)
    {
        builder.ToTable("patient_documents", "core");

        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();

        builder.Property(d => d.Title).IsRequired().HasMaxLength(200);
        builder.Property(d => d.Source).IsRequired().HasConversion<string>().HasMaxLength(30);

        builder.HasIndex(d => new { d.PatientId, d.CreatedAt });
        builder.HasIndex(d => d.StoredFileId).IsUnique();

        builder.HasQueryFilter(d => !d.IsDeleted);
    }
}
