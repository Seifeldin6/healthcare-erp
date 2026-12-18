using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Messaging;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Gateways;
using Erp.Modules.Core.Media;
using Erp.Modules.Core.Media.Storage;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Billing;
using Erp.Modules.Core.Services.Legal;
using Erp.Modules.Core.Services.Notifications;
using Erp.Modules.Core.Services.Sessions;
using Erp.Modules.Core.Services.OwnerConsole;
using Erp.Modules.Core.Services.Payouts;
using Erp.Modules.Core.Services.Reporting;
using Erp.SharedKernel.Reporting;
using Erp.Modules.Core.Services.Security;
using Erp.SharedKernel.Exports;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Erp.Modules.Core;

public static class CoreModule
{
    public static IServiceCollection AddCoreModule(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddCoreDbContext(configuration);
        services.AddMediaStorage(configuration);
        services.AddScoped<IMediaFileService, MediaFileService>();
        services.AddScoped<IPatientDocumentService, PatientDocumentService>();
        services.AddScoped<HiddenDocumentPurger>();
        services.AddHostedService<HiddenDocumentPurgeService>();

        services.AddMemoryCache();
        services.Configure<BillingOptions>(configuration.GetSection(BillingOptions.SectionName));
        services.Configure<ApiRateLimitOptions>(configuration.GetSection(ApiRateLimitOptions.SectionName));
        services.AddSingleton<IBillingCacheEvictionBus, LocalBillingCacheEvictionBus>();
        services.AddSingleton<BillingCache>();
        services.AddScoped<ITenantModuleAccess, TenantModuleAccessService>();
        services.AddScoped<ITenantPlanLimitsReader, TenantPlanLimitsReader>();
        services.AddScoped<SubscriptionLifecycleRunner>();
        services.AddHostedService<SubscriptionLifecycleService>();

        services.Configure<OwnerConsoleOptions>(configuration.GetSection(OwnerConsoleOptions.SectionName));
        services.AddSingleton<ITabularExporter, TabularExporter>();
        services.AddScoped<ITenantUsageReader, CoreTenantUsageReader>();
        services.AddScoped<TenantUsageSnapshotRunner>();
        services.AddHostedService<TenantUsageSnapshotService>();

        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<JwtTokenGenerator>();
        services.AddSingleton<HubConnectionRegistry>();
        services.AddSingleton<SessionValidator>();
        services.AddHostedService<HubSessionRevalidationService>();
        services.AddSingleton<LoginAttemptLimiter>();
        services.AddScoped<IUserLookupService, UserLookupService>();
        services.AddScoped<ISubscriptionStatusChecker, SubscriptionStatusChecker>();
        services.AddScoped<IUserProvisioningService, UserProvisioningService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddOutboxStore<CoreDbContext>(ModuleNames.Core);
        services.AddScoped<RefundApprovalCodeService>();
        services.AddScoped<IRefundApprovalPolicyReader, RefundApprovalPolicyReader>();
        services.AddScoped<IRefundApprovalCodes, RefundApprovalCodes>();
        services.Configure<IdempotencyOptions>(configuration.GetSection(IdempotencyOptions.SectionName));
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddHostedService<IdempotencyRecordCleanupService>();
        // The mock gateways exist only for Development and tests; other environments must register real adapters.
        if (environment.IsDevelopment())
        {
            services.AddScoped<IPaymentGateway, MockPaymentGateway>();
            services.AddScoped<IPayoutGateway, MockPayoutGateway>();
        }

        services.Configure<PayoutOptions>(configuration.GetSection(PayoutOptions.SectionName));
        services.AddSingleton<IFieldEncryptor, FieldEncryptor>();
        services.AddScoped<ConsultantPayoutRunner>();
        services.AddHostedService<ConsultantPayoutService>();

        services.AddScoped<StuckRefundSweeper>();
        services.AddHostedService<StuckRefundSweeperService>();
        services.AddScoped<Services.NotificationDispatcher>();
        services.AddScoped<Services.PatientNotificationFanOut>();
        services.AddNotificationChannels(configuration, environment.IsDevelopment());
        services.AddSingleton<NotificationDeliveryRunner>();
        services.AddHostedService<NotificationDeliveryService>();
        services.AddSingleton<NotificationDeliveryRetention>();
        services.AddHostedService<NotificationDeliveryRetentionService>();

        services.Configure<SessionOptions>(configuration.GetSection(SessionOptions.SectionName));
        services.AddScoped<BranchSessionService>();
        services.AddScoped<BranchSessionSweeper>();
        services.AddHostedService<BranchSessionSweepService>();

        services.AddReportingDbContextFactory<CoreDbContext>(configuration);
        services.AddScoped<IReportSource, CoreReportSource>();
        services.AddScoped<ReportEngine>();
        services.AddSingleton<ReportFileRenderer>();
        services.AddScoped<ReportJobRunner>();
        services.AddHostedService<ReportingBackgroundService>();

        services.AddScoped<LegalComplianceService>();
        services.AddScoped<ILegalAcceptanceGate>(sp => sp.GetRequiredService<LegalComplianceService>());
        services.AddScoped<PatientConsentReader>();
        services.AddScoped<IPatientConsentReader>(sp => sp.GetRequiredService<PatientConsentReader>());
        services.AddScoped<LegalRecordService>();
        services.AddScoped<ITenantBrandingReader, Services.PatientRegistry.TenantBrandingReader>();
        services.AddSingleton<LookupHasher>();
        services.AddSingleton<Services.PatientRegistry.PatientIdentityProtector>();
        services.AddScoped<Services.Legal.LegalVersionNotificationRunner>();
        services.AddHostedService<Services.Legal.LegalVersionNotificationService>();
        services.AddScoped<IPatientGuardianshipReader, Services.PatientRegistry.PatientGuardianshipReader>();
        services.AddScoped<ICrossTenantHistoryGate, Services.PatientRegistry.CrossTenantHistoryGate>();
        services.AddScoped<IQueueDisplayDeviceAuthenticator, QueueDisplayDeviceAuthenticator>();

        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(CoreModule).Assembly));
        services.AddRequestValidators(typeof(CoreModule).Assembly);

        return services;
    }

    // Also used by the media worker, which needs the file registry and Core's outbox but none of the API services.
    public static IServiceCollection AddCoreDbContext(this IServiceCollection services, IConfiguration configuration)
        => services.AddDbContext<CoreDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "core")));

    public static IEndpointRouteBuilder MapCoreEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAuthEndpoints();
        app.MapPatientEndpoints();
        app.MapPatientDocumentEndpoints();
        app.MapLocalStorageEndpoints();
        app.MapPaymentEndpoints();
        app.MapRefundEndpoints();
        app.MapRefundApprovalEndpoints();
        app.MapNotificationEndpoints();
        app.MapAdminEndpoints();
        app.MapAdminPaymentEndpoints();
        app.MapAdminOutboxEndpoints();
        app.MapTenantEndpoints();
        app.MapLegalEndpoints();
        app.MapConsentEndpoints();
        app.MapHistoryAccessEndpoints();
        app.MapBillingEndpoints();
        app.MapOwnerConsoleEndpoints();
        app.MapConsultantPayoutEndpoints();
        app.MapDeviceEndpoints();
        app.MapSessionEndpoints();
        app.MapNotificationChannelEndpoints();
        app.MapReportEndpoints();
        app.MapProfileEndpoints();
        app.MapTenantBrandingEndpoints();
        app.MapPatientRegistryEndpoints();
        return app;
    }
}
