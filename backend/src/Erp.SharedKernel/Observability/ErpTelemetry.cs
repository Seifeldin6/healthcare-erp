using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Erp.SharedKernel.Observability;

// The application's own spans and metrics (outbox delivery, background jobs, rate limits), exported with the framework's
// HTTP, database and SignalR telemetry when Telemetry:OtlpEndpoint is set. Tags and labels carry only names of code
// (module, event type, job, outcome) and never patient data, tenant or user ids, or raw request paths.
public static class ErpTelemetry
{
    public const string Name = "Erp";

    public const string OutcomeSuccess = "success";
    public const string OutcomeFailure = "failure";
    public const string OutcomeCancelled = "cancelled";

    public static readonly ActivitySource Source = new(Name);

    private static readonly Meter Meter = new(Name);

    private static readonly Counter<long> OutboxMessages = Meter.CreateCounter<long>(
        "erp.outbox.messages", unit: "{message}", description: "Integration events handled by the outbox dispatcher, by outcome.");

    private static readonly Histogram<double> OutboxDuration = Meter.CreateHistogram<double>(
        "erp.outbox.message.duration", unit: "s", description: "Time to run every handler of one integration event.");

    private static readonly Counter<long> JobRuns = Meter.CreateCounter<long>(
        "erp.job.runs", unit: "{run}", description: "Passes of background jobs, by outcome.");

    private static readonly Histogram<double> JobDuration = Meter.CreateHistogram<double>(
        "erp.job.duration", unit: "s", description: "Duration of one background job pass.");

    private static readonly Counter<long> RateLimitRejections = Meter.CreateCounter<long>(
        "erp.rate_limit.rejections", unit: "{request}", description: "Requests refused by a rate limit, by policy.");

    private static readonly Counter<long> RetentionDeletes = Meter.CreateCounter<long>(
        "erp.retention.deleted", unit: "{row}", description: "Rows deleted by retention jobs, by table.");

    // One pass of a background job: a root span and the run counter and duration. The exception is rethrown for the
    // caller's own logging; the span records only its type, never its message.
    public static async Task RunJobAsync(string job, Func<CancellationToken, Task> pass, CancellationToken ct)
        => await RunJobAsync<bool>(job, async token =>
        {
            await pass(token);
            return true;
        }, ct);

    public static async Task<T> RunJobAsync<T>(string job, Func<CancellationToken, Task<T>> pass, CancellationToken ct)
    {
        using var activity = Source.StartActivity($"job {job}", ActivityKind.Internal);
        activity?.SetTag("erp.job", job);
        var started = Stopwatch.GetTimestamp();
        var outcome = OutcomeSuccess;
        try
        {
            return await pass(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            outcome = OutcomeCancelled;
            throw;
        }
        catch (Exception ex)
        {
            outcome = OutcomeFailure;
            activity?.SetStatus(ActivityStatusCode.Error, ex.GetType().Name);
            throw;
        }
        finally
        {
            var tags = new TagList { { "erp.job", job }, { "erp.outcome", outcome } };
            JobRuns.Add(1, tags);
            JobDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, tags);
        }
    }

    public static Activity? StartOutboxMessage(string module, string eventType)
    {
        var activity = Source.StartActivity($"outbox process {eventType}", ActivityKind.Consumer);
        activity?.SetTag("messaging.system", "erp-outbox");
        activity?.SetTag("messaging.operation.type", "process");
        activity?.SetTag("erp.module", module);
        activity?.SetTag("erp.event_type", eventType);
        return activity;
    }

    public static void RecordOutboxMessage(string module, string eventType, string outcome, TimeSpan duration)
    {
        var tags = new TagList { { "erp.module", module }, { "erp.event_type", eventType }, { "erp.outcome", outcome } };
        OutboxMessages.Add(1, tags);
        OutboxDuration.Record(duration.TotalSeconds, tags);
    }

    public static void RecordRateLimitRejection(string policy)
        => RateLimitRejections.Add(1, new KeyValuePair<string, object?>("erp.policy", policy));

    public static void RecordRetentionDeletes(string table, int deleted)
    {
        if (deleted > 0)
            RetentionDeletes.Add(deleted, new KeyValuePair<string, object?>("erp.table", table));
    }
}
