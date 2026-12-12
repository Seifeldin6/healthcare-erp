using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Endpoints;
using Erp.Modules.Accounting.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Reporting;
using Erp.SharedKernel.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Modules.Accounting;

// The Accounting foundation (task 19): billable services, payers, price lists, the charge items store and running bills.
// It is part of every provider tenant's package and gated by HospitalBookings; the future ledger, invoices, insurance and
// e-invoicing join this module and will be gated by the Accounting subscription.
public static class AccountingModule
{
    public static IServiceCollection AddAccountingModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AccountingDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AccountingDbContext.Schema)));

        services.AddMemoryCache();
        services.Configure<BillingOptions>(configuration.GetSection(BillingOptions.SectionName));
        services.AddSingleton<PriceCache>();
        services.AddScoped<AccountingAccessGuard>();
        services.AddScoped<IPriceListReader, PriceListReader>();
        services.AddScoped<IRunningBillReader, RunningBillReader>();
        services.AddOutboxStore<AccountingDbContext>(ModuleNames.Accounting);
        services.AddReportingDbContextFactory<AccountingDbContext>(configuration);
        services.AddScoped<IReportSource, AccountingReportSource>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(AccountingModule).Assembly));
        services.AddRequestValidators(typeof(AccountingModule).Assembly);

        return services;
    }

    public static IEndpointRouteBuilder MapAccountingEndpoints(this IEndpointRouteBuilder app)
    {
        var module = app.MapGroup(string.Empty).RequireModule(ModuleNames.HospitalBookings);
        module.MapBillingCatalogEndpoints();
        module.MapPriceListEndpoints();
        module.MapChargeEndpoints();
        module.MapAccountingSyncEndpoints();
        return app;
    }
}
