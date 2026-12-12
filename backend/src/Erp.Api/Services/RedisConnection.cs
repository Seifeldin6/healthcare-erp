using StackExchange.Redis;

namespace Erp.Api.Services;

// The API's own Redis connection (readiness check and billing cache evictions), registered only when Cache:Provider is
// Redis. It is opened on first use and keeps reconnecting in the background, so a Redis outage never blocks startup.
public sealed class RedisConnection : IAsyncDisposable
{
    private readonly Lazy<Task<IConnectionMultiplexer>> _connection;

    public RedisConnection(IConfiguration configuration)
    {
        var options = ConfigurationOptions.Parse(configuration["Cache:RedisConnection"]
            ?? throw new InvalidOperationException("Cache:RedisConnection is required when Cache:Provider is Redis."));
        options.AbortOnConnectFail = false;
        options.ConnectTimeout = Math.Min(options.ConnectTimeout, 5000);
        _connection = new Lazy<Task<IConnectionMultiplexer>>(async () => await ConnectionMultiplexer.ConnectAsync(options));
        ChannelPrefix = configuration["Cache:RedisInstanceName"] ?? "healthcare-erp:";
    }

    public string ChannelPrefix { get; }

    public Task<IConnectionMultiplexer> GetAsync() => _connection.Value;

    public async ValueTask DisposeAsync()
    {
        if (_connection.IsValueCreated)
            await (await _connection.Value).DisposeAsync();
    }
}
