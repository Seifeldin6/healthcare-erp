using Microsoft.Extensions.Logging;

namespace Erp.SharedKernel.Messaging;

// Real-time pushes (SignalR) that describe a database change. Inside an inbox handler (HandleOnceAsync) they are held
// until its transaction commits and dropped when it rolls back, so a client is never told about a change that did not
// happen, and a retried handler does not push twice. Outside a handler they run at once, after the caller's own commit.
public static class AfterCommit
{
    private static readonly AsyncLocal<List<Func<Task>>?> Current = new();

    // A push is best effort: a failure is logged and never fails the change, which clients read on their next request.
    public static Task PushAsync(Func<Task> push, ILogger logger)
    {
        async Task Guarded()
        {
            try
            {
                await push();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "A real-time push failed after commit; clients see the change on their next read.");
            }
        }

        var deferred = Current.Value;
        if (deferred is null)
            return Guarded();

        lock (deferred)
            deferred.Add(Guarded);
        return Task.CompletedTask;
    }

    // For a request that commits its own explicit transaction: pushes sent inside work go out once work has returned
    // (work commits before it returns) and are dropped when it throws.
    public static async Task DeferPushesAsync(Func<Task> work)
    {
        Scope scope;
        using (scope = Begin())
            await work();

        await scope.FlushAsync();
    }

    internal static Scope Begin()
    {
        var previous = Current.Value;
        var deferred = new List<Func<Task>>();
        Current.Value = deferred;
        return new Scope(previous, deferred);
    }

    internal sealed class Scope(List<Func<Task>>? previous, List<Func<Task>> deferred) : IDisposable
    {
        // Called only after the commit; each push guards itself, so one failure never skips the rest.
        public async Task FlushAsync()
        {
            Func<Task>[] pushes;
            lock (deferred)
            {
                pushes = [.. deferred];
                deferred.Clear();
            }

            foreach (var push in pushes)
                await push();
        }

        public void Dispose() => Current.Value = previous;
    }
}
