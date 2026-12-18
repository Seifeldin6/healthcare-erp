using Microsoft.EntityFrameworkCore;

namespace Erp.SharedKernel.Reporting;

// Base for a module's report source: each spec runs on the module's own reporting DbContext.
public abstract class SqlReportSource<TContext> : IReportSource where TContext : DbContext
{
    private readonly IReportingDbContextFactory<TContext> _factory;

    protected SqlReportSource(IReportingDbContextFactory<TContext> factory)
    {
        _factory = factory;
    }

    protected abstract IReadOnlyList<SqlReportSpec> Specs { get; }

    public virtual IReadOnlyList<ReportDefinition> Definitions => Specs.Select(s => s.Definition).ToList();

    public virtual async Task<ReportData> RunAsync(ResolvedReportQuery query, int maxGroups, CancellationToken ct)
    {
        await using var db = _factory.CreateDbContext();
        return await SqlReportExecutor.RunAsync(db, Spec(query.Definition.Key), query, maxGroups, ct);
    }

    public virtual async Task<ReportDrillDownData> DrillDownAsync(
        ResolvedReportQuery query, IReadOnlyList<string?> groupKeys, int pageNumber, int pageSize, CancellationToken ct)
    {
        await using var db = _factory.CreateDbContext();
        return await SqlReportExecutor.DrillDownAsync(db, Spec(query.Definition.Key), query, groupKeys, pageNumber, pageSize, ct);
    }

    protected TContext CreateDbContext() => _factory.CreateDbContext();

    protected SqlReportSpec Spec(string key)
        => Specs.FirstOrDefault(s => s.Key == key) ?? throw new InvalidOperationException($"Report '{key}' is not served by {GetType().Name}.");
}
