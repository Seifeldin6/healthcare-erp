using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// Written by the media worker to Core's outbox when a file leaves processing (Ready, Rejected or Failed), so the owning
// module can tell its clients (for example the consultation chat room) without polling.
public sealed record StoredFileProcessedIntegrationEvent(
    Guid FileId,
    string ScopeType,
    Guid ScopeId,
    string Status,
    string? RejectionCode,
    DateTimeOffset ProcessedAtUtc) : IntegrationEvent;
