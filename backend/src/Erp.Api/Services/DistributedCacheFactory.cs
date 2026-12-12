using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Options;

namespace Erp.Api.Services;

public static class DistributedCacheFactory
{
    public static IDistributedCache Create(IConfiguration configuration)
    {
        var provider = configuration["Cache:Provider"] ?? "Memory";

        if (string.Equals(provider, "Memory", StringComparison.OrdinalIgnoreCase))
            return new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

        if (!string.Equals(provider, "Redis", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unknown Cache:Provider '{provider}'. Use Memory or Redis.");

        var connection = configuration["Cache:RedisConnection"];
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Cache:RedisConnection is required when Cache:Provider is Redis.");

        return new RedisCache(Options.Create(new RedisCacheOptions
        {
            Configuration = connection,
            InstanceName = configuration["Cache:RedisInstanceName"] ?? "healthcare-erp:"
        }));
    }
}
