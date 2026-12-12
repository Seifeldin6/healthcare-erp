using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.SharedKernel.Messaging;

public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddOutboxStore<TContext>(this IServiceCollection services, string module)
        where TContext : DbContext
        => services.AddScoped<IOutboxStore>(sp => new OutboxStore<TContext>(sp.GetRequiredService<TContext>(), module));

    public static IServiceCollection AddIntegrationEventDispatching(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OutboxOptions>(configuration.GetSection("Outbox"));
        services.AddSingleton<IIntegrationEventDispatcher, IntegrationEventDispatcher>();
        services.AddHostedService<OutboxBackgroundService>();
        services.AddSingleton<OutboxRetention>();
        services.AddHostedService<OutboxRetentionService>();
        return services;
    }
}
