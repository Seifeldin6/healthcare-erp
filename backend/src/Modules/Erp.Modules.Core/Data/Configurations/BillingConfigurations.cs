using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Data.Configurations;

public class ModulePriceConfiguration : IEntityTypeConfiguration<ModulePrice>
{
    public void Configure(EntityTypeBuilder<ModulePrice> builder)
    {
        builder.ToTable("module_prices", "core");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.ModuleName).IsRequired().HasMaxLength(64);
        builder.Property(p => p.BillingPeriod).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.Amount).HasPrecision(18, 2);
        builder.Property(p => p.EffectiveFromUtc).HasColumnType("timestamptz");
        builder.Property(p => p.EffectiveToUtc).HasColumnType("timestamptz");

        // One current price per module and period; closing it and opening the next happen in one transaction.
        builder.HasIndex(p => new { p.ModuleName, p.BillingPeriod })
            .IsUnique()
            .HasFilter("\"EffectiveToUtc\" IS NULL")
            .HasDatabaseName("UX_module_prices_current");
        builder.HasIndex(p => new { p.ModuleName, p.BillingPeriod, p.EffectiveFromUtc });
    }
}

public class TenantPlanConfiguration : IEntityTypeConfiguration<TenantPlan>
{
    public void Configure(EntityTypeBuilder<TenantPlan> builder)
    {
        builder.ToTable("tenant_plans", "core");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Code).IsRequired().HasMaxLength(40);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(100);
        builder.HasIndex(p => p.Code).IsUnique();
        builder.HasIndex(p => p.IsDefault)
            .IsUnique()
            .HasFilter("\"IsDefault\" = true")
            .HasDatabaseName("UX_tenant_plans_one_default");
    }
}

public class TenantSubscriptionConfiguration : IEntityTypeConfiguration<TenantSubscription>
{
    public void Configure(EntityTypeBuilder<TenantSubscription> builder)
    {
        builder.ToTable("tenant_subscriptions", "core");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.HasOne<Tenant>()
            .WithOne()
            .HasForeignKey<TenantSubscription>(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.TenantId).IsUnique();

        builder.HasOne<TenantPlan>()
            .WithMany()
            .HasForeignKey(s => s.PlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(s => s.SuspendedAtUtc).HasColumnType("timestamptz");
        builder.Property(s => s.RowVersion).IsRowVersion();

        builder.HasMany(s => s.Modules)
            .WithOne()
            .HasForeignKey(m => m.TenantSubscriptionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Modules).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public class TenantSubscriptionModuleConfiguration : IEntityTypeConfiguration<TenantSubscriptionModule>
{
    public void Configure(EntityTypeBuilder<TenantSubscriptionModule> builder)
    {
        builder.ToTable("tenant_subscription_modules", "core");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.ModuleName).IsRequired().HasMaxLength(64);
        builder.Property(m => m.BillingPeriod).HasConversion<string>().HasMaxLength(16);
        builder.Property(m => m.ListPrice).HasPrecision(18, 2);
        builder.Property(m => m.AgreedPrice).HasPrecision(18, 2);
        builder.Property(m => m.State).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(m => m.PaidThroughUtc).HasColumnType("timestamptz");
        builder.Property(m => m.ManualPaidThroughUtc).HasColumnType("timestamptz");
        builder.Property(m => m.ActivatedAtUtc).HasColumnType("timestamptz");
        builder.Property(m => m.RemovedAtUtc).HasColumnType("timestamptz");

        builder.HasIndex(m => new { m.TenantSubscriptionId, m.ModuleName }).IsUnique();
        // Lifecycle job, renewals and overdue reports scan by state and end date.
        builder.HasIndex(m => new { m.State, m.PaidThroughUtc });
    }
}

public class SubscriptionPaymentConfiguration : IEntityTypeConfiguration<SubscriptionPayment>
{
    public void Configure(EntityTypeBuilder<SubscriptionPayment> builder)
    {
        builder.ToTable("subscription_payments", "core");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(p => p.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(p => p.AmountReceived).HasPrecision(18, 2);
        builder.Property(p => p.Method).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Status).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.ReceivedAtUtc).HasColumnType("timestamptz");
        builder.Property(p => p.VoidedAtUtc).HasColumnType("timestamptz");
        builder.Property(p => p.Reference).HasMaxLength(200);
        builder.Property(p => p.Notes).HasMaxLength(1000);
        builder.Property(p => p.VoidReason).HasMaxLength(1000);

        builder.HasMany(p => p.Lines)
            .WithOne()
            .HasForeignKey(l => l.SubscriptionPaymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(p => p.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(p => new { p.TenantId, p.ReceivedAtUtc });
        // Revenue reports group recorded payments by the month received.
        builder.HasIndex(p => new { p.Status, p.ReceivedAtUtc });
    }
}

public class SubscriptionPaymentLineConfiguration : IEntityTypeConfiguration<SubscriptionPaymentLine>
{
    public void Configure(EntityTypeBuilder<SubscriptionPaymentLine> builder)
    {
        builder.ToTable("subscription_payment_lines", "core");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.ModuleName).IsRequired().HasMaxLength(64);
        builder.Property(l => l.BillingPeriod).IsRequired().HasConversion<string>().HasMaxLength(16);
        builder.Property(l => l.ListAmount).HasPrecision(18, 2);
        builder.Property(l => l.DiscountAmount).HasPrecision(18, 2);
        builder.Property(l => l.AgreedAmount).HasPrecision(18, 2);
        builder.Property(l => l.CoversFromUtc).HasColumnType("timestamptz");
        builder.Property(l => l.CoversToUtc).HasColumnType("timestamptz");
        builder.HasIndex(l => new { l.SubscriptionPaymentId, l.ModuleName }).IsUnique();
    }
}
