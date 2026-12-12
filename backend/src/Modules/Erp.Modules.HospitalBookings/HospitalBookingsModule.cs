using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Validation;
using Erp.SharedKernel.Messaging;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Reporting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Modules.HospitalBookings;

public static class HospitalBookingsModule
{
    public static IServiceCollection AddHospitalBookingsModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<HospitalBookingsDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "hospital_bookings")));

        services.AddScoped<HospitalAccessGuard>();
        services.AddScoped<PatientActor>();
        services.Configure<HospitalBookingsOptions>(configuration.GetSection(HospitalBookingsOptions.SectionName));
        services.AddSingleton<BookingActionTokens>();
        services.AddScoped<WaitlistOffers>();
        services.AddScoped<BookingReminderRunner>();
        services.AddHostedService<BookingReminderService>();
        services.AddOutboxStore<HospitalBookingsDbContext>(ModuleNames.HospitalBookings);
        services.AddScoped<IHospitalCareRelationshipReader, HospitalCareRelationshipReader>();
        services.AddScoped<IBranchDirectory, BranchDirectory>();
        services.AddScoped<IOutpatientEncounterReader, OutpatientEncounterReader>();
        services.AddScoped<ICashDrawerDirectory, CashDrawerDirectory>();
        services.AddScoped<ITenantUsageReader, HospitalBookingsUsageReader>();
        services.AddReportingDbContextFactory<HospitalBookingsDbContext>(configuration);
        services.AddScoped<IReportSource, HospitalBookingsReportSource>();
        services.AddHostedService<ExpiredHospitalSlotCleanupService>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(HospitalBookingsModule).Assembly));
        services.AddRequestValidators(typeof(HospitalBookingsModule).Assembly);

        return services;
    }

    // Every endpoint of the module is gated by the caller's tenant subscription (403 MODULE_NOT_ENABLED, or
    // SUBSCRIPTION_INACTIVE for writes while read-only); patient actions are gated by the target tenant in the handlers.
    public static IEndpointRouteBuilder MapHospitalBookingsEndpoints(this IEndpointRouteBuilder app)
    {
        var module = app.MapGroup(string.Empty).RequireModule(ModuleNames.HospitalBookings);
        module.MapHospitalDirectoryEndpoints();
        module.MapBookingEndpoints();
        module.MapCareTeamEndpoints();
        module.MapVisitAndAnalyticsEndpoints();
        module.MapSyncEndpoints();
        module.MapDocumentEndpoints();
        module.MapScheduleRulesEndpoints();
        module.MapCashDrawerEndpoints();
        module.MapQueueEndpoints();
        module.MapPatientExperienceEndpoints();
        return app;
    }
}
