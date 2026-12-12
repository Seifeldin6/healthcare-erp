using Erp.Modules.Accounting.Entities;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Accounting.Data.Configurations;

public class BillableServiceConfiguration : IEntityTypeConfiguration<BillableService>
{
    public void Configure(EntityTypeBuilder<BillableService> builder)
    {
        builder.ToTable("billable_services", AccountingDbContext.Schema);
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.IsSyncTracked(AccountingDbContext.Schema);

        builder.Property(s => s.ServiceType).IsRequired().HasMaxLength(64);
        builder.Property(s => s.Code).IsRequired().HasMaxLength(50);
        builder.Property(s => s.Name).IsRequired().HasMaxLength(256);
        builder.Property(s => s.NameAr).HasMaxLength(256);
        builder.Property(s => s.Unit).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.TaxCategory).HasMaxLength(64);
        builder.Property(s => s.CreatedBy).HasMaxLength(64);
        builder.Property(s => s.UpdatedBy).HasMaxLength(64);

        builder.HasIndex(s => new { s.TenantId, s.Code }).IsUnique();
        builder.HasIndex(s => new { s.TenantId, s.ServiceType });
    }
}

public class PayerConfiguration : IEntityTypeConfiguration<Payer>
{
    public void Configure(EntityTypeBuilder<Payer> builder)
    {
        builder.ToTable("payers", AccountingDbContext.Schema);
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.Name).IsRequired().HasMaxLength(256);
        builder.Property(p => p.PayerType).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.CreatedBy).HasMaxLength(64);
        builder.Property(p => p.UpdatedBy).HasMaxLength(64);

        builder.HasIndex(p => new { p.TenantId, p.Name });
    }
}

public class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder)
    {
        builder.ToTable("price_lists", AccountingDbContext.Schema);
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.IsSyncTracked(AccountingDbContext.Schema);

        builder.Property(l => l.Name).IsRequired().HasMaxLength(256);
        builder.Property(l => l.Kind).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Currency).IsRequired().HasMaxLength(3);
        builder.Property(l => l.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.ArchivedAtUtc).HasColumnType("timestamptz");
        builder.Property(l => l.ArchiveReason).HasMaxLength(1000);
        builder.Property(l => l.RowVersion).IsRowVersion();
        builder.Property(l => l.CreatedBy).HasMaxLength(64);
        builder.Property(l => l.UpdatedBy).HasMaxLength(64);

        builder.HasOne<Payer>().WithMany().HasForeignKey(l => l.PayerId).OnDelete(DeleteBehavior.Restrict);

        // One default list per tenant, kind, payer and branch scope is enforced by a partial unique index written in the
        // migration (NULL payer and branch compare equal there).
        builder.HasIndex(l => new { l.TenantId, l.Kind, l.Status });
    }
}

public class PriceListItemConfiguration : IEntityTypeConfiguration<PriceListItem>
{
    public void Configure(EntityTypeBuilder<PriceListItem> builder)
    {
        builder.ToTable("price_list_items", AccountingDbContext.Schema);
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.IsSyncTracked(AccountingDbContext.Schema);

        builder.Property(i => i.UnitPrice).IsRequired().HasPrecision(18, 2);
        builder.Property(i => i.ValidFromUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(i => i.ValidToUtc).HasColumnType("timestamptz");
        builder.Property(i => i.ChangeReason).HasMaxLength(1000);
        builder.Property(i => i.CreatedBy).HasMaxLength(64);
        builder.Property(i => i.UpdatedBy).HasMaxLength(64);

        builder.HasOne<PriceList>().WithMany().HasForeignKey(i => i.PriceListId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillableService>().WithMany().HasForeignKey(i => i.BillableServiceId).OnDelete(DeleteBehavior.Restrict);

        // At most one current price per list and service; the history rows keep their closing time.
        builder.HasIndex(i => new { i.PriceListId, i.BillableServiceId })
            .IsUnique()
            .HasFilter("\"ValidToUtc\" IS NULL")
            .HasDatabaseName("IX_price_list_items_current");
        builder.HasIndex(i => new { i.PriceListId, i.BillableServiceId, i.ValidFromUtc });
        builder.HasIndex(i => i.TenantId);
    }
}

public class ChargeItemConfiguration : IEntityTypeConfiguration<ChargeItem>
{
    public void Configure(EntityTypeBuilder<ChargeItem> builder)
    {
        builder.ToTable("charge_items", AccountingDbContext.Schema);
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.EncounterType).IsRequired().HasMaxLength(32);
        builder.Property(c => c.ServiceType).IsRequired().HasMaxLength(64);
        builder.Property(c => c.ServiceCode).HasMaxLength(50);
        builder.Property(c => c.Description).HasMaxLength(256);
        builder.Property(c => c.SourceModule).IsRequired().HasMaxLength(64);
        builder.Property(c => c.ServiceUnitType).HasMaxLength(32);
        builder.Property(c => c.CaseSource).HasMaxLength(32);
        builder.Property(c => c.Quantity).IsRequired().HasPrecision(18, 3);
        builder.Property(c => c.UnitPrice).IsRequired().HasPrecision(18, 2);
        builder.Property(c => c.ListUnitPrice).HasPrecision(18, 2);
        builder.Property(c => c.Amount).IsRequired().HasPrecision(18, 2);
        builder.Property(c => c.Currency).IsRequired().HasMaxLength(3);
        builder.Property(c => c.PriceSource).HasMaxLength(32);
        builder.Property(c => c.PaymentMethod).IsRequired().HasMaxLength(32);
        builder.Property(c => c.SettlementStatus).IsRequired().HasMaxLength(32);
        builder.Property(c => c.RenderedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(c => c.RecordedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(c => c.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.VoidReasonCode).HasMaxLength(64);
        builder.Property(c => c.VoidedAtUtc).HasColumnType("timestamptz");

        builder.HasIndex(c => new { c.TenantId, c.EncounterType, c.EncounterId });
        builder.HasIndex(c => new { c.TenantId, c.PatientId, c.RenderedAtUtc });
        builder.HasIndex(c => new { c.TenantId, c.RenderedAtUtc });
        builder.HasIndex(c => new { c.PatientId, c.EncounterType, c.EncounterId });
    }
}

public class ChargeItemVoidConfiguration : IEntityTypeConfiguration<ChargeItemVoid>
{
    public void Configure(EntityTypeBuilder<ChargeItemVoid> builder)
    {
        builder.ToTable("charge_item_voids", AccountingDbContext.Schema);
        builder.HasKey(v => v.ChargeItemId);
        builder.Property(v => v.ChargeItemId).ValueGeneratedNever();
        builder.Property(v => v.SourceModule).IsRequired().HasMaxLength(64);
        builder.Property(v => v.ReasonCode).IsRequired().HasMaxLength(64);
        builder.Property(v => v.VoidedAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(v => v.RecordedAtUtc).IsRequired().HasColumnType("timestamptz");
    }
}

public class PatientAccountEntryConfiguration : IEntityTypeConfiguration<PatientAccountEntry>
{
    public void Configure(EntityTypeBuilder<PatientAccountEntry> builder)
    {
        builder.ToTable("patient_account_entries", AccountingDbContext.Schema);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.EncounterType).IsRequired().HasMaxLength(32);
        builder.Property(e => e.EntryType).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Amount).IsRequired().HasPrecision(18, 2);
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3);
        builder.Property(e => e.Method).HasMaxLength(32);
        builder.Property(e => e.ReceiptNumber).HasMaxLength(32);
        builder.Property(e => e.OccurredAtUtc).IsRequired().HasColumnType("timestamptz");
        builder.Property(e => e.RecordedAtUtc).IsRequired().HasColumnType("timestamptz");

        builder.HasIndex(e => new { e.TenantId, e.EncounterType, e.EncounterId });
    }
}
