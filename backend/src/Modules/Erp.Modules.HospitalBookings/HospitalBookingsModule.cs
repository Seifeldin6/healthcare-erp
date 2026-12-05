using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Services;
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

        services.AddHostedService<ExpiredHospitalSlotCleanupService>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(HospitalBookingsModule).Assembly));

        return services;
    }

    public static IEndpointRouteBuilder MapHospitalBookingsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHospitalDirectoryEndpoints();
        app.MapBookingEndpoints();
        app.MapVisitAndAnalyticsEndpoints();
        return app;
    }
}
