using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Endpoints;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Inpatient.Services;

// The daily census: for every open admission, one stay day per local day whose census instant (the tenant's census time
// in Inpatient:TimeZone) the patient spent in a bed. Each admission is handled in its own transaction under its advisory
// lock, so a re-run, a missed night or a concurrent discharge never records a day twice. One admission that fails is
// logged and retried at the next run; it never stops the census of the others. Never gated by the module: a patient
// admitted while the module lapsed is still charged.
public sealed class StayCensusRunner
{
    private readonly InpatientDbContext _db;
    private readonly InpatientCharges _charges;
    private readonly IIntegrationEventDispatcher _dispatcher;
    private readonly ILogger<StayCensusRunner> _logger;

    public StayCensusRunner(InpatientDbContext db, InpatientCharges charges, IIntegrationEventDispatcher dispatcher, ILogger<StayCensusRunner> logger)
    {
        _db = db;
        _charges = charges;
        _dispatcher = dispatcher;
        _logger = logger;
    }

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct)
    {
        using var collector = IntegrationEventCollector.BeginScope();
        var openIds = await _db.Admissions.AsNoTracking()
            .Where(a => a.Status == Entities.AdmissionStatus.Admitted || a.Status == Entities.AdmissionStatus.DischargeOrdered)
            .OrderBy(a => a.AdmittedAtUtc)
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .ToListAsync(ct);

        var recorded = 0;
        foreach (var admissionId in openIds)
        {
            try
            {
                recorded += await RecordAdmissionAsync(admissionId, now, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "Census of admission {AdmissionId} failed; it is retried at the next run.", admissionId);
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }

        await _dispatcher.FlushPendingAsync(ct);
        return recorded;
    }

    private async Task<int> RecordAdmissionAsync(Guid admissionId, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        await InpatientLocks.LockAdmissionAsync(_db, admissionId, ct);
        var admission = await _db.Admissions.Include(a => a.Stays).FirstAsync(a => a.Id == admissionId, ct);
        if (!admission.IsOpen)
            return 0;

        var settings = await SetupEndpoints.LoadSettingsAsync(_db, admission.TenantId, ct);
        var count = (await _charges.RecordStayDaysAsync(_db, admission, settings, now, 0, ct)).Count;
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return count;
    }
}

public sealed class StayCensusService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly InpatientOptions _options;
    private readonly ILogger<StayCensusService> _logger;

    public StayCensusService(IServiceScopeFactory scopeFactory, IOptions<InpatientOptions> options, ILogger<StayCensusService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.BackgroundEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.CensusPollMinutes)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ErpTelemetry.RunJobAsync("inpatient-census", async ct =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<StayCensusRunner>().RunAsync(DateTimeOffset.UtcNow, ct);
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Inpatient census run failed; it is retried at the next interval.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken))
                break;
        }
    }
}
