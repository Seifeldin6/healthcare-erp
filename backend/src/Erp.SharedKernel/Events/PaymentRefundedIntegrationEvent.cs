using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record PaymentRefundedIntegrationEvent(
    Guid PaymentId,
    string ReferenceModule,
    Guid ReferenceEntityId,
    string RefundReferenceId,
    DateTimeOffset RefundedAtUtc) : IntegrationEvent;
