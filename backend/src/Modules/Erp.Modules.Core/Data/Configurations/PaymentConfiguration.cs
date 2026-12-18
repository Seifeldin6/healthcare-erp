using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", "core");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .ValueGeneratedNever();

        builder.Property(p => p.PatientId)
            .IsRequired();

        builder.HasIndex(p => p.PatientId);

        builder.Property(p => p.TenantId);
        builder.HasIndex(p => p.TenantId);

        builder.Property(p => p.ProviderUserId);
        builder.HasIndex(p => p.ProviderUserId);

        builder.Property(p => p.ReferenceEntityId)
            .IsRequired();

        builder.Property(p => p.ReferenceModule)
            .IsRequired()
            .HasMaxLength(128);

        // One live payment per payable target: failed attempts do not count, so a declined charge can be retried.
        builder.HasIndex(p => new { p.ReferenceModule, p.ReferenceEntityId })
            .IsUnique()
            .HasFilter("\"Status\" <> 'Failed' AND \"IsDeleted\" = false")
            .HasDatabaseName("UX_payments_active_reference");

        builder.HasIndex(p => new { p.GatewayProvider, p.GatewayTransactionId })
            .IsUnique()
            .HasFilter("\"GatewayTransactionId\" IS NOT NULL")
            .HasDatabaseName("UX_payments_gateway_transaction");

        builder.Property(p => p.Amount)
            .IsRequired()
            .HasPrecision(18, 2);

        builder.Property(p => p.Currency)
            .IsRequired()
            .HasMaxLength(8);

        builder.Property(p => p.GatewayProvider)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(p => p.GatewayTransactionId)
            .HasMaxLength(256);

        builder.Property(p => p.Status)
            .IsRequired()
            .HasConversion<string>();

        builder.HasIndex(p => p.Status);

        builder.Property(p => p.RefundReferenceId)
            .HasMaxLength(200);

        builder.Property(p => p.RefundReason)
            .HasMaxLength(1000);

        builder.Property(p => p.RefundedAtUtc)
            .HasColumnType("timestamptz");

        builder.Property(p => p.RefundApprovedByUserId);

        builder.Property(p => p.ManualReviewReason)
            .HasMaxLength(1000);

        builder.Property(p => p.RowVersion)
            .IsRowVersion();

        builder.Property(p => p.CreatedAtUtc)
            .IsRequired()
            .HasColumnType("timestamptz");

        builder.Property(p => p.PaidAtUtc)
            .HasColumnType("timestamptz");
    }
}
