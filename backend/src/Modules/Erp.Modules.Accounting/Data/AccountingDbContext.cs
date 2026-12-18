using Erp.Modules.Accounting.Data.Configurations;
using Erp.Modules.Accounting.Entities;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Patients;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Data;

public class AccountingDbContext : DbContext
{
    public const string Schema = "accounting";

    public AccountingDbContext(DbContextOptions<AccountingDbContext> options) : base(options) { }

    public DbSet<BillableService> BillableServices => Set<BillableService>();
    public DbSet<Payer> Payers => Set<Payer>();
    public DbSet<PriceList> PriceLists => Set<PriceList>();
    public DbSet<PriceListItem> PriceListItems => Set<PriceListItem>();
    public DbSet<ChargeItem> ChargeItems => Set<ChargeItem>();
    public DbSet<ChargeItemVoid> ChargeItemVoids => Set<ChargeItemVoid>();
    public DbSet<PatientAccountEntry> PatientAccountEntries => Set<PatientAccountEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyMessagingTables();
        modelBuilder.ApplyPatientRecordMoves();
        modelBuilder.HasSyncSequence(Schema);

        modelBuilder.ApplyConfiguration(new BillableServiceConfiguration());
        modelBuilder.ApplyConfiguration(new PayerConfiguration());
        modelBuilder.ApplyConfiguration(new PriceListConfiguration());
        modelBuilder.ApplyConfiguration(new PriceListItemConfiguration());
        modelBuilder.ApplyConfiguration(new ChargeItemConfiguration());
        modelBuilder.ApplyConfiguration(new ChargeItemVoidConfiguration());
        modelBuilder.ApplyConfiguration(new PatientAccountEntryConfiguration());
    }
}
