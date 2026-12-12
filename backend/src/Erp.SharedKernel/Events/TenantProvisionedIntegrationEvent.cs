using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record TenantProvisionedIntegrationEvent(
    Guid TenantId,
    string TenantName,
    TenantType TenantType,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
