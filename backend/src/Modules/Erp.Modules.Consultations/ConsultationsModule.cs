using Erp.Modules.Consultations.Adapters;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Services;
using Erp.SharedKernel.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

        services.AddScoped<IVideoProvider, JitsiVideoProvider>();
        services.AddScoped<IConsultantMetricsReader, ConsultantMetricsReader>();
        services.AddHostedService<ExpiredSlotCleanupService>();

        services.AddSignalR();

        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(ConsultationsModule).Assembly));

        return services;
    }

    public static IEndpointRouteBuilder MapConsultationsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHerbsEndpoints();
        app.MapConsultantEndpoints();
        app.MapAdminConsultantEndpoints();
        app.MapConsultationEndpoints();
        return app;
    }
}
