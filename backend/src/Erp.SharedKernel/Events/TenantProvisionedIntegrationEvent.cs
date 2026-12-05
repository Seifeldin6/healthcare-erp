using MediatR;

namespace Erp.SharedKernel.Events;

public sealed record TenantProvisionedIntegrationEvent(
    Guid TenantId,
    string TenantName,
    string TenantType,
    DateTimeOffset OccurredAtUtc) : INotification;
