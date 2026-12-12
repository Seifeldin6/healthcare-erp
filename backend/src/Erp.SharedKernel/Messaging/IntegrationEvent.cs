using MediatR;

namespace Erp.SharedKernel.Messaging;

// Base for every cross-module event. EventId is the idempotency key handlers record in their module's inbox.
public abstract record IntegrationEvent : INotification
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}
