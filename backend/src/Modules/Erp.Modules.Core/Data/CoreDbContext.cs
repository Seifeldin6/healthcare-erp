using Erp.SharedKernel.Messaging;
using Erp.Modules.Core.Data.Configurations;
using Erp.Modules.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Data;

public class CoreDbContext : DbContext
{
    public CoreDbContext(DbContextOptions<CoreDbContext> options) : base(options) { }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<PatientClinicalSummary> PatientClinicalSummaries => Set<PatientClinicalSummary>();
    public DbSet<PatientSummaryMergeEntry> PatientSummaryMergeEntries => Set<PatientSummaryMergeEntry>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<RefundApprovalCode> RefundApprovalCodes => Set<RefundApprovalCode>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<PatientDocument> PatientDocuments => Set<PatientDocument>();
    public DbSet<LegalDocument> LegalDocuments => Set<LegalDocument>();
    public DbSet<LegalDocumentVersion> LegalDocumentVersions => Set<LegalDocumentVersion>();
    public DbSet<LegalAcceptance> LegalAcceptances => Set<LegalAcceptance>();
    public DbSet<PatientConsent> PatientConsents => Set<PatientConsent>();
    public DbSet<ModulePrice> ModulePrices => Set<ModulePrice>();
    public DbSet<TenantPlan> TenantPlans => Set<TenantPlan>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();
    public DbSet<TenantSubscriptionModule> TenantSubscriptionModules => Set<TenantSubscriptionModule>();
    public DbSet<SubscriptionPayment> SubscriptionPayments => Set<SubscriptionPayment>();
    public DbSet<SubscriptionPaymentLine> SubscriptionPaymentLines => Set<SubscriptionPaymentLine>();
    public DbSet<TenantContact> TenantContacts => Set<TenantContact>();
    public DbSet<SubscriberNote> SubscriberNotes => Set<SubscriberNote>();
    public DbSet<TenantUsageDaily> TenantUsageDaily => Set<TenantUsageDaily>();
    public DbSet<ConsultantCommissionRate> ConsultantCommissionRates => Set<ConsultantCommissionRate>();
    public DbSet<ConsultantLedgerEntry> ConsultantLedgerEntries => Set<ConsultantLedgerEntry>();
    public DbSet<ConsultantPayoutHold> ConsultantPayoutHolds => Set<ConsultantPayoutHold>();
    public DbSet<ConsultantPayoutAccount> ConsultantPayoutAccounts => Set<ConsultantPayoutAccount>();
    public DbSet<ConsultantPayout> ConsultantPayouts => Set<ConsultantPayout>();
    public DbSet<ConsultantStatement> ConsultantStatements => Set<ConsultantStatement>();
    public DbSet<ConsultantPayoutRun> ConsultantPayoutRuns => Set<ConsultantPayoutRun>();
    public DbSet<RegisteredDevice> RegisteredDevices => Set<RegisteredDevice>();
    public DbSet<BranchSession> BranchSessions => Set<BranchSession>();
    public DbSet<UserPushToken> UserPushTokens => Set<UserPushToken>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<NotificationDelivery> NotificationDeliveries => Set<NotificationDelivery>();
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();
    public DbSet<SavedReport> SavedReports => Set<SavedReport>();
    public DbSet<ReportSchedule> ReportSchedules => Set<ReportSchedule>();
    public DbSet<ReportExport> ReportExports => Set<ReportExport>();
    public DbSet<PatientFileNumber> PatientFileNumbers => Set<PatientFileNumber>();
    public DbSet<PatientTenantHistoryApproval> PatientTenantHistoryApprovals => Set<PatientTenantHistoryApproval>();
    public DbSet<PatientFileCounter> PatientFileCounters => Set<PatientFileCounter>();
    public DbSet<PatientMerge> PatientMerges => Set<PatientMerge>();
    public DbSet<PatientGuardianship> PatientGuardianships => Set<PatientGuardianship>();
    public DbSet<TenantBranding> TenantBrandings => Set<TenantBranding>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("core");
        modelBuilder.ApplyMessagingTables();

        modelBuilder.ApplyConfiguration(new TenantConfiguration());
        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new RefreshTokenConfiguration());
        modelBuilder.ApplyConfiguration(new PatientConfiguration());
        modelBuilder.ApplyConfiguration(new PatientClinicalSummaryConfiguration());
        modelBuilder.ApplyConfiguration(new PatientSummaryMergeEntryConfiguration());
        modelBuilder.ApplyConfiguration(new PaymentConfiguration());
        modelBuilder.ApplyConfiguration(new AuditLogConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationConfiguration());
        modelBuilder.ApplyConfiguration(new RefundApprovalCodeConfiguration());
        modelBuilder.ApplyConfiguration(new IdempotencyRecordConfiguration());
        modelBuilder.ApplyConfiguration(new StoredFileConfiguration());
        modelBuilder.ApplyConfiguration(new PatientDocumentConfiguration());
        modelBuilder.ApplyConfiguration(new LegalDocumentConfiguration());
        modelBuilder.ApplyConfiguration(new LegalDocumentVersionConfiguration());
        modelBuilder.ApplyConfiguration(new LegalAcceptanceConfiguration());
        modelBuilder.ApplyConfiguration(new PatientConsentConfiguration());
        modelBuilder.ApplyConfiguration(new ModulePriceConfiguration());
        modelBuilder.ApplyConfiguration(new TenantPlanConfiguration());
        modelBuilder.ApplyConfiguration(new TenantSubscriptionConfiguration());
        modelBuilder.ApplyConfiguration(new TenantSubscriptionModuleConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriptionPaymentConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriptionPaymentLineConfiguration());
        modelBuilder.ApplyConfiguration(new TenantContactConfiguration());
        modelBuilder.ApplyConfiguration(new SubscriberNoteConfiguration());
        modelBuilder.ApplyConfiguration(new TenantUsageDailyConfiguration());
        modelBuilder.ApplyConfiguration(new ConsultantCommissionRateConfiguration());
        modelBuilder.ApplyConfiguration(new ConsultantLedgerEntryConfiguration());
        modelBuilder.ApplyConfiguration(new ConsultantPayoutHoldConfiguration());
        modelBuilder.ApplyConfiguration(new ConsultantPayoutAccountConfiguration());
        modelBuilder.ApplyConfiguration(new ConsultantPayoutConfiguration());
        modelBuilder.ApplyConfiguration(new ConsultantStatementConfiguration());
        modelBuilder.ApplyConfiguration(new ConsultantPayoutRunConfiguration());
        modelBuilder.ApplyConfiguration(new RegisteredDeviceConfiguration());
        modelBuilder.ApplyConfiguration(new BranchSessionConfiguration());
        modelBuilder.ApplyConfiguration(new UserPushTokenConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationPreferenceConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationDeliveryConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationTemplateConfiguration());
        modelBuilder.ApplyConfiguration(new SavedReportConfiguration());
        modelBuilder.ApplyConfiguration(new ReportScheduleConfiguration());
        modelBuilder.ApplyConfiguration(new ReportExportConfiguration());
        modelBuilder.ApplyConfiguration(new PatientFileNumberConfiguration());
        modelBuilder.ApplyConfiguration(new PatientTenantHistoryApprovalConfiguration());
        modelBuilder.ApplyConfiguration(new PatientFileCounterConfiguration());
        modelBuilder.ApplyConfiguration(new PatientMergeConfiguration());
        modelBuilder.ApplyConfiguration(new PatientGuardianshipConfiguration());
        modelBuilder.ApplyConfiguration(new TenantBrandingConfiguration());
    }
}
