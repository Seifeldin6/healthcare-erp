using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record TenantModuleStateSnapshot(string Module, string State, DateTimeOffset? PaidThroughUtc);

// Written by Core with every change of a tenant's subscription (payment, void, suspend, resume, removal, plan change,
// lifecycle transition). ChangeKind is one of TenantModuleChangeKinds.
public sealed record TenantModulesChangedIntegrationEvent(
    Guid TenantId,
    string ChangeKind,
    IReadOnlyList<TenantModuleStateSnapshot> Modules,
    string? Reason,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;

public static class TenantModuleChangeKinds
{
    public const string PaymentRecorded = "PaymentRecorded";
    public const string PaymentVoided = "PaymentVoided";
    public const string Suspended = "Suspended";
    public const string Resumed = "Resumed";
    public const string ModuleRemoved = "ModuleRemoved";
    public const string PlanChanged = "PlanChanged";
    public const string ManualAdjustment = "ManualAdjustment";
    public const string PastDue = "PastDue";
    public const string Expired = "Expired";
}

// A module's paid period ends in DaysBefore days (30, 7 or 1); sent once per stage by the lifecycle job.
public sealed record SubscriptionRenewalDueIntegrationEvent(
    Guid TenantId,
    string Module,
    DateTimeOffset PaidThroughUtc,
    int DaysBefore,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
