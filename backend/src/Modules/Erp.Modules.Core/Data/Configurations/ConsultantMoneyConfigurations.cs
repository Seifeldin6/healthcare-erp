using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class ConsultantCommissionRateConfiguration : IEntityTypeConfiguration<ConsultantCommissionRate>
{
    public void Configure(EntityTypeBuilder<ConsultantCommissionRate> builder)
    {
        builder.ToTable("consultant_commission_rates", "core");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Percent).IsRequired().HasPrecision(5, 2);
        builder.Property(r => r.EffectiveFromUtc).HasColumnType("timestamptz");
        builder.Property(r => r.Reason).IsRequired().HasMaxLength(ConsultantCommissionRate.MaxReasonLength);

        // Provisioning compensation deletes a just-created user together with its first rate.
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(r => r.ConsultantUserId)
            .OnDelete(DeleteBehavior.Cascade);

        // The rate in effect is the latest row at or before a moment; two rows can never start at the same instant.
        builder.HasIndex(r => new { r.ConsultantUserId, r.EffectiveFromUtc }).IsUnique();
    }
}

public class ConsultantLedgerEntryConfiguration : IEntityTypeConfiguration<ConsultantLedgerEntry>
{
    public void Configure(EntityTypeBuilder<ConsultantLedgerEntry> builder)
    {
        builder.ToTable("consultant_ledger_entries", "core");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.EntryType).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.State).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.Amount).IsRequired().HasPrecision(18, 2);
        builder.Property(e => e.CommissionPercent).HasPrecision(5, 2);
        builder.Property(e => e.AvailableAtUtc).HasColumnType("timestamptz");
        builder.Property(e => e.Reason).HasMaxLength(ConsultantLedgerEntry.MaxReasonLength);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.ConsultantUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ConsultantPayout>()
            .WithMany()
            .HasForeignKey(e => e.PayoutId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(e => e.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        // A payment produces each entry type at most once, so a redelivered event or a retried refund cannot double it.
        builder.HasIndex(e => new { e.PaymentId, e.EntryType })
            .IsUnique()
            .HasFilter("\"PaymentId\" IS NOT NULL")
            .HasDatabaseName("UX_consultant_ledger_payment_entry");

        // A payout is claimed once and returned at most once.
        builder.HasIndex(e => new { e.PayoutId, e.EntryType })
            .IsUnique()
            .HasFilter("\"PayoutId\" IS NOT NULL")
            .HasDatabaseName("UX_consultant_ledger_payout_entry");

        // Balances and statements sum per consultant by state and by creation time.
        builder.HasIndex(e => new { e.ConsultantUserId, e.State });
        builder.HasIndex(e => new { e.ConsultantUserId, e.CreatedAt });
        builder.HasIndex(e => new { e.State, e.AvailableAtUtc });
        builder.HasIndex(e => new { e.EntryType, e.CreatedAt });
    }
}

public class ConsultantPayoutHoldConfiguration : IEntityTypeConfiguration<ConsultantPayoutHold>
{
    public void Configure(EntityTypeBuilder<ConsultantPayoutHold> builder)
    {
        builder.ToTable("consultant_payout_holds", "core");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.Reason).IsRequired().HasMaxLength(1000);
        builder.Property(h => h.ReleaseReason).HasMaxLength(1000);
        builder.Property(h => h.PlacedAtUtc).HasColumnType("timestamptz");
        builder.Property(h => h.ReleasedAtUtc).HasColumnType("timestamptz");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(h => h.ConsultantUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(h => h.ConsultantUserId)
            .IsUnique()
            .HasFilter("\"ReleasedAtUtc\" IS NULL")
            .HasDatabaseName("UX_consultant_payout_holds_open");
    }
}

public class ConsultantPayoutAccountConfiguration : IEntityTypeConfiguration<ConsultantPayoutAccount>
{
    public void Configure(EntityTypeBuilder<ConsultantPayoutAccount> builder)
    {
        builder.ToTable("consultant_payout_accounts", "core");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Method).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.HolderName).IsRequired().HasMaxLength(ConsultantPayoutAccount.MaxHolderNameLength);
        builder.Property(a => a.BankName).HasMaxLength(ConsultantPayoutAccount.MaxBankNameLength);
        builder.Property(a => a.EncryptedDetails).IsRequired().HasColumnType("bytea");
        builder.Property(a => a.KeyId).IsRequired().HasMaxLength(32);
        builder.Property(a => a.MaskedSuffix).IsRequired().HasMaxLength(8);
        builder.Property(a => a.ChangedAtUtc).HasColumnType("timestamptz");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(a => a.ConsultantUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.ConsultantUserId).IsUnique();
    }
}

public class ConsultantPayoutConfiguration : IEntityTypeConfiguration<ConsultantPayout>
{
    public void Configure(EntityTypeBuilder<ConsultantPayout> builder)
    {
        builder.ToTable("consultant_payouts", "core");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.PeriodStartUtc).HasColumnType("timestamptz");
        builder.Property(p => p.PeriodEndUtc).HasColumnType("timestamptz");
        builder.Property(p => p.Amount).IsRequired().HasPrecision(18, 2);
        builder.Property(p => p.Currency).IsRequired().HasMaxLength(8);
        builder.Property(p => p.Status).IsRequired().HasConversion<string>().HasMaxLength(32);
        builder.Property(p => p.Method).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.AccountMaskedSuffix).IsRequired().HasMaxLength(8);
        builder.Property(p => p.GatewayProvider).HasMaxLength(128);
        builder.Property(p => p.GatewayPayoutId).HasMaxLength(256);
        builder.Property(p => p.FailureCode).HasMaxLength(ConsultantPayout.MaxFailureCodeLength);
        builder.Property(p => p.ProcessingStartedAtUtc).HasColumnType("timestamptz");
        builder.Property(p => p.PaidAtUtc).HasColumnType("timestamptz");
        builder.Property(p => p.FailedAtUtc).HasColumnType("timestamptz");
        builder.Property(p => p.ResolutionReason).HasMaxLength(1000);
        builder.Property(p => p.RowVersion).IsRowVersion();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(p => p.ConsultantUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.ConsultantUserId, p.PeriodStartUtc }).IsUnique();
        builder.HasIndex(p => new { p.Status, p.CreatedAt });
    }
}

public class ConsultantStatementConfiguration : IEntityTypeConfiguration<ConsultantStatement>
{
    public void Configure(EntityTypeBuilder<ConsultantStatement> builder)
    {
        builder.ToTable("consultant_statements", "core");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.WeekStartUtc).HasColumnType("timestamptz");
        builder.Property(s => s.WeekEndUtc).HasColumnType("timestamptz");
        builder.Property(s => s.Gross).HasPrecision(18, 2);
        builder.Property(s => s.Commission).HasPrecision(18, 2);
        builder.Property(s => s.Refunds).HasPrecision(18, 2);
        builder.Property(s => s.Adjustments).HasPrecision(18, 2);
        builder.Property(s => s.Net).HasPrecision(18, 2);
        builder.Property(s => s.Currency).IsRequired().HasMaxLength(8);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.ConsultantUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ConsultantPayout>()
            .WithMany()
            .HasForeignKey(s => s.PayoutId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.ConsultantUserId, s.WeekStartUtc }).IsUnique();
    }
}

public class ConsultantPayoutRunConfiguration : IEntityTypeConfiguration<ConsultantPayoutRun>
{
    public void Configure(EntityTypeBuilder<ConsultantPayoutRun> builder)
    {
        builder.ToTable("consultant_payout_runs", "core");
        builder.HasKey(r => r.PeriodStartUtc);
        builder.Property(r => r.PeriodStartUtc).HasColumnType("timestamptz");
        builder.Property(r => r.PeriodEndUtc).HasColumnType("timestamptz");
        builder.Property(r => r.CompletedAtUtc).HasColumnType("timestamptz");
    }
}
