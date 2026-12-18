using System.Security.Cryptography;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Observability;
using Erp.SharedKernel.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Erp.Modules.Core.Services.Payouts;

public sealed record PayoutRunResult(
    PayoutPeriod Period,
    bool AlreadyCompleted,
    bool PayoutsEnabled,
    int EntriesReleased,
    int StatementsCreated,
    int PayoutsCreated,
    int PayoutsPaid,
    int PayoutsFailed,
    int PayoutsInManualReview);

// The weekly consultant payout run. Each run releases earnings whose hold ended, writes the statements of the week that
// just ended, and pays every eligible consultant's available balance through IPayoutGateway:
//   1. claim: one transaction under a per-consultant advisory lock inserts the payout and its Payout ledger entry (the
//      unique (consultant, week) index makes a repeated or concurrent run a no-op);
//   2. commit, then call the gateway with the payout id as idempotency key;
//   3. paid -> Paid; declined -> Failed with a PayoutReturned entry; exception or timeout -> RequiresManualReview with the
//      balance still claimed, so nobody is paid twice.
// Without a payout provider (or with Payouts:Enabled false) the run never pretends to pay: statements are written, the
// balances stay, and the run is recorded as disabled.
public sealed class ConsultantPayoutRunner
{
    // "PAYT": namespace of the per-consultant claim lock.
    private const int ClaimLockNamespace = 0x50415954;

    private readonly CoreDbContext _db;
    private readonly IServiceProvider _services;
    private readonly IFieldEncryptor _encryptor;
    private readonly NotificationDispatcher _notifications;
    private readonly PayoutOptions _options;
    private readonly PaymentOptions _payments;
    private readonly bool _isDevelopment;
    private readonly ILogger<ConsultantPayoutRunner> _logger;

    public ConsultantPayoutRunner(
        CoreDbContext db,
        IServiceProvider services,
        IFieldEncryptor encryptor,
        NotificationDispatcher notifications,
        IOptions<PayoutOptions> options,
        PaymentOptions payments,
        IHostEnvironment environment,
        ILogger<ConsultantPayoutRunner> logger)
    {
        _db = db;
        _services = services;
        _encryptor = encryptor;
        _notifications = notifications;
        _options = options.Value;
        _payments = payments;
        _isDevelopment = environment.IsDevelopment();
        _logger = logger;
    }

    public async Task<PayoutRunResult> RunAsync(DateTimeOffset now, CancellationToken ct)
    {
        var released = await ConsultantLedger.ReleaseDueAsync(_db, now, ct);
        await MoveStuckPayoutsToReviewAsync(now, ct);

        var period = PayoutSchedule.Latest(now, _options);
        var gateway = _services.GetService<IPayoutGateway>();
        var enabled = _options.IsEnabled(_isDevelopment) && gateway is not null;

        if (await _db.ConsultantPayoutRuns.AsNoTracking().AnyAsync(r => r.PeriodStartUtc == period.WeekStartUtc, ct))
            return new PayoutRunResult(period, true, enabled, released, 0, 0, 0, 0, 0);

        var statements = await CreateStatementsAsync(period, now, ct);

        int created = 0, paid = 0, failed = 0, review = 0;
        var claimErrors = 0;
        if (!enabled)
        {
            _logger.LogWarning(
                "Consultant payouts are disabled (Payouts:Enabled is false or no payout provider is registered); nothing was paid for the week starting {WeekStartUtc}. Balances stay until payouts are enabled.",
                period.WeekStartUtc);
        }
        else
        {
            // One consultant whose claim or send fails is logged and never stops the others. A failed claim leaves the run
            // open, so the next pass claims again for that consultant (claims are unique per consultant and week); a payout
            // that failed while Processing is moved to manual review by the processing timeout.
            foreach (var consultantUserId in await EligibleConsultantsAsync(period, now, ct))
            {
                try
                {
                    if (await ClaimAsync(consultantUserId, period, now, ct))
                        created++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    claimErrors++;
                    _db.ChangeTracker.Clear();
                    _logger.LogError(ex, "The payout claim of consultant {ConsultantUserId} failed; it is retried at the next pass.", consultantUserId);
                }
            }

            // This run's claims and any claim an interrupted run left unsent.
            var unsent = await _db.ConsultantPayouts.AsNoTracking()
                .Where(p => p.Status == PayoutStatus.Pending)
                .OrderBy(p => p.CreatedAt)
                .Select(p => p.Id)
                .ToListAsync(ct);
            foreach (var payoutId in unsent)
            {
                try
                {
                    switch (await SendAsync(payoutId, gateway!, now, ct))
                    {
                        case PayoutStatus.Paid: paid++; break;
                        case PayoutStatus.Failed: failed++; break;
                        case PayoutStatus.RequiresManualReview: review++; break;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _db.ChangeTracker.Clear();
                    _logger.LogError(ex, "Payout {PayoutId} could not be sent; it is retried or moved to manual review by a later pass.", payoutId);
                }
            }
        }

        if (claimErrors > 0)
            return new PayoutRunResult(period, false, enabled, released, statements, created, paid, failed, review);

        _db.ConsultantPayoutRuns.Add(ConsultantPayoutRun.Complete(period.WeekStartUtc, period.WeekEndUtc, enabled, statements, created, now));
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Another instance completed the same week first.
        }
        finally
        {
            _db.ChangeTracker.Clear();
        }

        return new PayoutRunResult(period, false, enabled, released, statements, created, paid, failed, review);
    }

    private async Task<int> CreateStatementsAsync(PayoutPeriod period, DateTimeOffset now, CancellationToken ct)
    {
        var weekRows = await _db.ConsultantLedgerEntries.AsNoTracking()
            .Where(e => e.CreatedAt >= period.WeekStartUtc && e.CreatedAt < period.WeekEndUtc &&
                        e.EntryType != LedgerEntryType.Payout && e.EntryType != LedgerEntryType.PayoutReturned)
            .GroupBy(e => e.ConsultantUserId)
            .Select(g => new
            {
                ConsultantUserId = g.Key,
                Consultations = g.Sum(e => e.EntryType == LedgerEntryType.Earning ? 1 : 0),
                Gross = g.Sum(e => e.EntryType == LedgerEntryType.Earning ? e.Amount : 0m),
                Commission = g.Sum(e => e.EntryType == LedgerEntryType.Commission || e.EntryType == LedgerEntryType.CommissionReversal ? e.Amount : 0m),
                Refunds = g.Sum(e => e.EntryType == LedgerEntryType.RefundReversal ? e.Amount : 0m),
                Adjustments = g.Sum(e => e.EntryType == LedgerEntryType.Adjustment ? e.Amount : 0m)
            })
            .ToListAsync(ct);
        if (weekRows.Count == 0)
            return 0;

        var existing = (await _db.ConsultantStatements.AsNoTracking()
                .Where(s => s.WeekStartUtc == period.WeekStartUtc)
                .Select(s => s.ConsultantUserId)
                .ToListAsync(ct))
            .ToHashSet();

        var created = 0;
        foreach (var row in weekRows.Where(r => !existing.Contains(r.ConsultantUserId)))
        {
            _db.ConsultantStatements.Add(ConsultantStatement.Create(
                row.ConsultantUserId, period.WeekStartUtc, period.WeekEndUtc, row.Consultations, row.Gross,
                -row.Commission, -row.Refunds, row.Adjustments, _payments.Currency, now));
            created++;
        }

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            created = 0;
        }
        finally
        {
            _db.ChangeTracker.Clear();
        }

        return created;
    }

    private async Task<List<Guid>> EligibleConsultantsAsync(PayoutPeriod period, DateTimeOffset now, CancellationToken ct)
    {
        var minimum = Math.Max(0.01m, _options.MinimumAmount);
        var accountCutoff = now.AddHours(-_options.AccountChangeHoldHours);
        var weekStart = period.WeekStartUtc;

        return await ConsultantLedger.Balances(_db)
            .Where(b => b.AvailableAmount >= minimum &&
                        _db.ConsultantPayoutAccounts.Any(a => a.ConsultantUserId == b.ConsultantUserId && a.ChangedAtUtc <= accountCutoff) &&
                        !_db.ConsultantPayoutHolds.Any(h => h.ConsultantUserId == b.ConsultantUserId && h.ReleasedAtUtc == null) &&
                        !_db.ConsultantPayouts.Any(p => p.ConsultantUserId == b.ConsultantUserId && p.PeriodStartUtc == weekStart))
            .OrderBy(b => b.ConsultantUserId)
            .Select(b => b.ConsultantUserId)
            .ToListAsync(ct);
    }

    // Everything is re-checked under the consultant's lock: a concurrent run, a hold placed meanwhile or an account change
    // all stop the claim.
    private async Task<bool> ClaimAsync(Guid consultantUserId, PayoutPeriod period, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var lockKey = BitConverter.ToInt32(consultantUserId.ToByteArray(), 0);
        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({ClaimLockNamespace}, {lockKey})", ct);

        var weekStart = period.WeekStartUtc;
        var accountCutoff = now.AddHours(-_options.AccountChangeHoldHours);
        if (await _db.ConsultantPayouts.AnyAsync(p => p.ConsultantUserId == consultantUserId && p.PeriodStartUtc == weekStart, ct) ||
            await _db.ConsultantPayoutHolds.AnyAsync(h => h.ConsultantUserId == consultantUserId && h.ReleasedAtUtc == null, ct))
            return false;

        var account = await _db.ConsultantPayoutAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.ConsultantUserId == consultantUserId, ct);
        var balance = await ConsultantLedger.BalanceAsync(_db, consultantUserId, ct);
        if (account is null || account.ChangedAtUtc > accountCutoff || balance.AvailableAmount < Math.Max(0.01m, _options.MinimumAmount))
            return false;

        var payout = ConsultantPayout.Claim(
            consultantUserId, period.WeekStartUtc, period.WeekEndUtc, balance.AvailableAmount, _payments.Currency, account.Method, account.MaskedSuffix, now);
        _db.ConsultantPayouts.Add(payout);
        _db.ConsultantLedgerEntries.Add(ConsultantLedgerEntry.ForPayout(consultantUserId, LedgerEntryType.Payout, -payout.Amount, payout.Id, now));

        var statement = await _db.ConsultantStatements.FirstOrDefaultAsync(s => s.ConsultantUserId == consultantUserId && s.WeekStartUtc == weekStart, ct);
        statement?.LinkPayout(payout.Id, now);

        try
        {
            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return false;
        }
        finally
        {
            _db.ChangeTracker.Clear();
        }
    }

    private async Task<PayoutStatus?> SendAsync(Guid payoutId, IPayoutGateway gateway, DateTimeOffset now, CancellationToken ct)
    {
        // Only the caller that moves the payout from Pending to Processing calls the gateway.
        var started = await _db.ConsultantPayouts
            .Where(p => p.Id == payoutId && p.Status == PayoutStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, PayoutStatus.Processing)
                .SetProperty(p => p.ProcessingStartedAtUtc, now)
                .SetProperty(p => p.GatewayProvider, gateway.ProviderName)
                .SetProperty(p => p.UpdatedAt, now), ct);
        if (started == 0)
            return null;

        var payout = await _db.ConsultantPayouts.FirstAsync(p => p.Id == payoutId, ct);
        var account = await _db.ConsultantPayoutAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.ConsultantUserId == payout.ConsultantUserId, ct);

        // The account changed after the claim (or is gone): nothing is sent, the money returns, and the next run pays the
        // new account once its change hold has passed.
        if (account is null || account.ChangedAtUtc > payout.CreatedAt)
            return await FailAsync(payout, "ACCOUNT_CHANGED", now, ct);

        string details;
        try
        {
            details = _encryptor.Decrypt(new EncryptedValue(account.EncryptedDetails, account.KeyId));
        }
        catch (CryptographicException)
        {
            _logger.LogError("Payout {PayoutId}: the payout account of consultant {ConsultantUserId} cannot be decrypted with the configured keys.", payout.Id, payout.ConsultantUserId);
            return await FailAsync(payout, "ACCOUNT_UNREADABLE", now, ct);
        }

        PayoutResult result;
        try
        {
            result = await gateway.CreatePayoutAsync(
                new PayoutRequest(payout.Id, account.Method.ToString(), account.HolderName, details, payout.Amount, payout.Currency, payout.Id.ToString()),
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Payout {PayoutId} has an unknown gateway outcome; it needs manual review before anything is paid again.", payout.Id);
            payout.MarkRequiresManualReview("GATEWAY_OUTCOME_UNKNOWN", now);
            await _db.SaveChangesAsync(CancellationToken.None);
            _db.ChangeTracker.Clear();
            return PayoutStatus.RequiresManualReview;
        }

        if (result.Outcome == PayoutOutcome.Declined)
            return await FailAsync(payout, string.IsNullOrWhiteSpace(result.FailureCode) ? "DECLINED" : result.FailureCode.Trim().ToUpperInvariant(), now, ct);

        if (string.IsNullOrWhiteSpace(result.GatewayPayoutId))
        {
            payout.MarkRequiresManualReview("GATEWAY_REFERENCE_MISSING", now);
            await _db.SaveChangesAsync(CancellationToken.None);
            _db.ChangeTracker.Clear();
            return PayoutStatus.RequiresManualReview;
        }

        payout.MarkPaid(result.GatewayPayoutId, now);
        await _db.SaveChangesAsync(CancellationToken.None);
        _db.ChangeTracker.Clear();
        await NotifyAsync(payout, "PAYOUT_PAID", "Payout Sent", $"Your payout of {payout.Amount:0.00} {payout.Currency} was sent to the account ending in {payout.AccountMaskedSuffix}.");
        return PayoutStatus.Paid;
    }

    private async Task<PayoutStatus> FailAsync(ConsultantPayout payout, string failureCode, DateTimeOffset now, CancellationToken ct)
    {
        await ReturnFailedPayoutAsync(_db, payout, failureCode, now, ct);
        await NotifyAsync(payout, "PAYOUT_FAILED", "Payout Failed", $"Your payout of {payout.Amount:0.00} {payout.Currency} could not be sent; the amount is back in your balance.");
        return PayoutStatus.Failed;
    }

    // Shared with the manual review resolution: the Failed status and the PayoutReturned entry commit together.
    public static async Task ReturnFailedPayoutAsync(CoreDbContext db, ConsultantPayout payout, string? failureCode, DateTimeOffset now, CancellationToken ct, Guid? resolvedByUserId = null, string? reason = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
        if (resolvedByUserId.HasValue)
            payout.ResolveFailed(resolvedByUserId.Value, reason ?? string.Empty, now);
        else
            payout.MarkFailed(failureCode ?? "DECLINED", now);
        db.ConsultantLedgerEntries.Add(ConsultantLedgerEntry.ForPayout(payout.ConsultantUserId, LedgerEntryType.PayoutReturned, payout.Amount, payout.Id, now));
        await db.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
        db.ChangeTracker.Clear();
    }

    private async Task MoveStuckPayoutsToReviewAsync(DateTimeOffset now, CancellationToken ct)
    {
        var cutoff = now.AddMinutes(-_options.ProcessingTimeoutMinutes);
        var moved = await _db.ConsultantPayouts
            .Where(p => p.Status == PayoutStatus.Processing && p.ProcessingStartedAtUtc < cutoff)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, PayoutStatus.RequiresManualReview)
                .SetProperty(p => p.FailureCode, "GATEWAY_OUTCOME_UNKNOWN")
                .SetProperty(p => p.UpdatedAt, now), ct);
        if (moved > 0)
            _logger.LogError("{Count} consultant payouts were interrupted during the gateway call and moved to manual review.", moved);
    }

    private Task NotifyAsync(ConsultantPayout payout, string type, string title, string message)
        => _notifications.DispatchAsync(
            payout.ConsultantUserId,
            type,
            title,
            message,
            JsonSerializer.Serialize(new { payoutId = payout.Id, amount = payout.Amount, currency = payout.Currency, status = payout.Status.ToString() }),
            CancellationToken.None);

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}

public sealed class ConsultantPayoutService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PayoutOptions _options;
    private readonly ILogger<ConsultantPayoutService> _logger;

    public ConsultantPayoutService(IServiceScopeFactory scopeFactory, IOptions<PayoutOptions> options, ILogger<ConsultantPayoutService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.BackgroundEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.CheckIntervalMinutes)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var result = await ErpTelemetry.RunJobAsync("consultant-payouts", async ct =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    return await scope.ServiceProvider.GetRequiredService<ConsultantPayoutRunner>().RunAsync(DateTimeOffset.UtcNow, ct);
                }, stoppingToken);
                if (!result.AlreadyCompleted)
                {
                    _logger.LogInformation(
                        "Consultant payout run for the week starting {WeekStartUtc}: {Statements} statements, {Created} payouts claimed, {Paid} paid, {Failed} failed, {Review} in manual review (payouts enabled: {Enabled}).",
                        result.Period.WeekStartUtc, result.StatementsCreated, result.PayoutsCreated, result.PayoutsPaid, result.PayoutsFailed, result.PayoutsInManualReview, result.PayoutsEnabled);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Consultant payout run failed.");
            }
        }
    }
}
