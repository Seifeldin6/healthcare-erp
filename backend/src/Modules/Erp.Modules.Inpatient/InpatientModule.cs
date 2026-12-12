using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Endpoints;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Modules.Inpatient;

// Inpatient core (task 17): wards, rooms, beds, admission requests, admissions, transfers, discharge, the bed board,
// deposits and census stay charges. Sold to hospital tenants only and requires HospitalBookings (ModuleCatalog).
public static class InpatientModule
{
    public static IServiceCollection AddInpatientModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<InpatientDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InpatientDbContext.Schema)));

        services.Configure<InpatientOptions>(configuration.GetSection(InpatientOptions.SectionName));
        services.AddScoped<InpatientAccessGuard>();
        services.AddScoped<InpatientCharges>();
        services.AddScoped<StayCensusRunner>();
        services.AddScoped<Erp.SharedKernel.Interfaces.ICashDrawerCollectionSource, InpatientCashDrawerSource>();
        services.AddScoped<Erp.SharedKernel.Interfaces.IOpenAdmissionReader, OpenAdmissionReader>();
        services.AddHostedService<StayCensusService>();
        services.AddOutboxStore<InpatientDbContext>(ModuleNames.Inpatient);
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(InpatientModule).Assembly));
        services.AddRequestValidators(typeof(InpatientModule).Assembly);
        return services;
    }

    // Every route is gated by the caller's Inpatient module; writes that finish care of an open admission are marked
    // AllowWhenModuleReadOnly, so a lapsed subscription never strands a patient. Patients are not gated by tenant.
    public static IEndpointRouteBuilder MapInpatientEndpoints(this IEndpointRouteBuilder app)
    {
        var module = app.MapGroup(string.Empty).RequireModule(ModuleNames.Inpatient);
        module.MapInpatientSetupEndpoints();
        module.MapAdmissionRequestEndpoints();
        module.MapAdmissionEndpoints();
        module.MapDepositEndpoints();
        module.MapClinicalEndpoints();
        module.MapNotesAndHandoverEndpoints();
        module.MapProcedureAndTaskEndpoints();
        module.MapBoardPatientAndSyncEndpoints();
        return app;
    }
}
