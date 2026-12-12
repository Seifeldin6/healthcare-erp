using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Validation;
using Erp.SharedKernel.Messaging;
using Erp.Modules.Consultations.Adapters;
using Erp.Modules.Consultations.Adapters.Video;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Services;
using Erp.SharedKernel.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Erp.Modules.Consultations;

public static class ConsultationsModule
{
    public static IServiceCollection AddConsultationsModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<ConsultationsDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "consultations")));

        // Video:Provider selects self-hosted Jitsi or JaaS; settings are read when the provider is first used, after the
        // startup check (VideoConfiguration.Validate) has run.
        services.AddHttpClient(JitsiVideoProvider.EndMeetingHttpClientName, client => client.Timeout = TimeSpan.FromSeconds(5));
        services.AddSingleton<IVideoProvider>(sp =>
        {
            var settings = VideoConfiguration.Load(
                sp.GetRequiredService<IConfiguration>(),
                sp.GetRequiredService<IHostEnvironment>().IsDevelopment());
            return settings.Mode == VideoProviderMode.JaaS
                ? new JaasVideoProvider(settings.Jaas!, settings.TokenLifetime)
                : new JitsiVideoProvider(settings.Jitsi!, settings.TokenLifetime, sp.GetRequiredService<IHttpClientFactory>());
        });
        services.AddScoped<VideoCallService>();
        services.AddScoped<ChatService>();
        services.Configure<ConsultationMediaOptions>(configuration.GetSection("Media"));
        services.AddOutboxStore<ConsultationsDbContext>(ModuleNames.Consultations);
        services.AddScoped<IConsultantMetricsReader, ConsultantMetricsReader>();
        services.AddScoped<ITenantUsageReader, ConsultationsUsageReader>();
        services.AddScoped<IConsultationConsentReader, ConsultationConsentReader>();
        services.AddHostedService<ExpiredSlotCleanupService>();

        services.AddSignalR();

        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(ConsultationsModule).Assembly));
        services.AddRequestValidators(typeof(ConsultationsModule).Assembly);

        return services;
    }

    // Consultant and consultation endpoints are gated by the caller's tenant (tenant-affiliated consultants and doctors);
    // independent consultants and patients have no tenant and are not gated here. The herbs reference catalog and the
    // SuperAdmin consultant routes are platform data.
    public static IEndpointRouteBuilder MapConsultationsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHerbsEndpoints();
        app.MapAdminConsultantEndpoints();
        var module = app.MapGroup(string.Empty).RequireModule(ModuleNames.Consultations);
        module.MapConsultantEndpoints();
        module.MapConsultationEndpoints();
        return app;
    }
}
