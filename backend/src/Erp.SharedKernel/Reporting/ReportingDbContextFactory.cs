using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Erp.SharedKernel.Reporting;

// Report queries run on ConnectionStrings:ReportingReplica when it is set (a streaming replica), otherwise on the primary,
// always inside a read-only transaction (SqlReportExecutor), so heavy reports never take write locks on the front desk's
// database and a replica that lags only delays report data.
public interface IReportingDbContextFactory<out TContext> where TContext : DbContext
{
    TContext CreateDbContext();

    bool UsesReplica { get; }
}

public sealed class ReportingDbContextFactory<TContext> : IReportingDbContextFactory<TContext> where TContext : DbContext
{
    public const string ReplicaConnectionName = "ReportingReplica";

    private readonly IServiceProvider _services;
    private readonly Lazy<DbContextOptions<TContext>> _options;

    public ReportingDbContextFactory(IServiceProvider services, IConfiguration configuration, IOptions<ReportingOptions> options)
    {
        _services = services;
        var replica = configuration.GetConnectionString(ReplicaConnectionName);
        UsesReplica = !string.IsNullOrWhiteSpace(replica);
        var connection = UsesReplica ? replica! : configuration.GetConnectionString("DefaultConnection");
        var timeout = Math.Max(1, options.Value.CommandTimeoutSeconds);
        _options = new Lazy<DbContextOptions<TContext>>(() => new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(connection, npgsql => npgsql.CommandTimeout(timeout))
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options);
    }

    public bool UsesReplica { get; }

    public TContext CreateDbContext() => ActivatorUtilities.CreateInstance<TContext>(_services, _options.Value);
}

public static class ReportingServiceCollectionExtensions
{
    public static IServiceCollection AddReportingDbContextFactory<TContext>(this IServiceCollection services, IConfiguration configuration)
        where TContext : DbContext
    {
        services.Configure<ReportingOptions>(configuration.GetSection(ReportingOptions.SectionName));
        services.TryAddSingleton<IReportingDbContextFactory<TContext>, ReportingDbContextFactory<TContext>>();
        return services;
    }
}
