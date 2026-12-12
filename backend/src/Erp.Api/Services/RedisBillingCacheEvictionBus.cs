using System.Text.Json;
using Erp.Modules.Core.Services.Billing;
using StackExchange.Redis;

namespace Erp.Api.Services;

// Spreads billing cache evictions to every API instance over Redis pub/sub (Cache:Provider=Redis), so a subscription or
// plan change applies everywhere at once instead of after Billing:AccessCacheSeconds. Publishing never fails the change
// that triggered it: a lost message only waits for the cache entry to expire.
public sealed class RedisBillingCacheEvictionBus : IBillingCacheEvictionBus, IHostedService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Guid _instanceId = Guid.NewGuid();
    private readonly RedisConnection _redis;
    private readonly IServiceProvider _services;
    private readonly ILogger<RedisBillingCacheEvictionBus> _logger;
    private readonly RedisChannel _channel;
    private readonly CancellationTokenSource _stopping = new();
    private Task? _subscription;

    public RedisBillingCacheEvictionBus(RedisConnection redis, IServiceProvider services, ILogger<RedisBillingCacheEvictionBus> logger)
    {
        _redis = redis;
        _services = services;
        _logger = logger;
        _channel = RedisChannel.Literal($"{redis.ChannelPrefix}billing-cache-evictions");
    }

    public void Publish(BillingCacheEviction eviction) => _ = PublishAsync(eviction);

    // Waits a few seconds for the first subscription, so an instance with Redis up starts already listening; without
    // Redis it starts anyway and keeps retrying in the background.
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = SubscribeAsync(_stopping.Token);
        await Task.WhenAny(_subscription, Task.Delay(TimeSpan.FromSeconds(5), cancellationToken));
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();
        if (_subscription is not null)
            await Task.WhenAny(_subscription, Task.Delay(Timeout.Infinite, cancellationToken));
    }

    private async Task PublishAsync(BillingCacheEviction eviction)
    {
        try
        {
            var connection = await _redis.GetAsync();
            var message = JsonSerializer.Serialize(new EvictionMessage(_instanceId, eviction.TenantId, eviction.Plans), JsonOptions);
            await connection.GetSubscriber().PublishAsync(_channel, message);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Billing cache eviction could not be published; other instances refresh when their entries expire.");
        }
    }

    // Retries until the first subscription succeeds; the Redis client restores it by itself after later reconnects.
    private async Task SubscribeAsync(CancellationToken ct)
    {
        var delay = TimeSpan.FromSeconds(1);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var connection = await _redis.GetAsync();
                await connection.GetSubscriber().SubscribeAsync(_channel, (_, value) => OnMessage(value));
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Subscribing to billing cache evictions failed; retrying in {Delay}.", delay);
            }

            try
            {
                await Task.Delay(delay, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 60));
        }
    }

    private void OnMessage(RedisValue value)
    {
        try
        {
            var message = JsonSerializer.Deserialize<EvictionMessage>(value.ToString(), JsonOptions);
            if (message is null || message.Origin == _instanceId)
                return;
            _services.GetRequiredService<BillingCache>().Apply(new BillingCacheEviction(message.TenantId, message.Plans));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "A billing cache eviction message could not be applied.");
        }
    }

    private sealed record EvictionMessage(Guid Origin, Guid? TenantId, bool Plans);
}
