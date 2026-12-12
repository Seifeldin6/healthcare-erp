using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

public sealed record PaymentLineInput(string Module, BillingPeriod Period, int PeriodsCount, decimal ListAmount, decimal AgreedAmount);

// Kind is TenantModuleChangeKinds.PastDue / Expired, or RenewalDue with DaysBefore set.
public sealed record ModuleLifecycleChange(string Module, string Kind, int? DaysBefore, DateTimeOffset? PaidThroughUtc);

// One per tenant: the plan and the module rows. Every change goes through these methods and touches the subscription
// row, so its xmin token turns concurrent changes of one tenant into 409 CONCURRENCY_CONFLICT.
public class TenantSubscription : BaseEntity
{
    public const string RenewalDueKind = "RenewalDue";

    private readonly List<TenantSubscriptionModule> _modules = [];

    public Guid TenantId { get; private set; }
    public Guid PlanId { get; private set; }
    public bool IsSuspended { get; private set; }
    public DateTimeOffset? SuspendedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public IReadOnlyList<TenantSubscriptionModule> Modules => _modules;

    private TenantSubscription() { }

    public static TenantSubscription Create(Guid tenantId, Guid planId, DateTimeOffset now)
        => new() { TenantId = tenantId, PlanId = planId, CreatedAt = now, UpdatedAt = now };

    public TenantSubscriptionModule? FindModule(string module)
        => _modules.FirstOrDefault(m => string.Equals(m.ModuleName, module, StringComparison.OrdinalIgnoreCase));

    public void AddPendingModule(string module, DateTimeOffset now)
    {
        if (ModuleCatalog.Find(module) is not { } definition)
            throw new DomainException("MODULE_NOT_AVAILABLE", "This module is not sold.");
        if (FindModule(definition.Name) is null)
            _modules.Add(TenantSubscriptionModule.Create(Id, definition.Name, now));
        Touch(now);
    }

    // Compatibility adapter for the old tenant subscription fields (POST /api/admin/tenants and the deprecated
    // PATCH /api/admin/tenants/{id}/subscription). Active without an expiry keeps the old open-ended meaning.
    public void ApplyLegacyStatus(SubscriptionStatus status, DateTimeOffset? expiresAtUtc, DateTimeOffset now, int graceDays)
    {
        foreach (var module in ActiveRows())
        {
            switch (status)
            {
                case SubscriptionStatus.Active:
                    module.SetManualCoverage(expiresAtUtc);
                    module.MarkActivated(now);
                    break;
                case SubscriptionStatus.Pending:
                    if (expiresAtUtc.HasValue)
                        module.SetManualCoverage(expiresAtUtc);
                    module.ResetToPending();
                    break;
                case SubscriptionStatus.Expired:
                    var endOfGrace = now.AddDays(-graceDays);
                    module.SetManualCoverage(expiresAtUtc.HasValue && expiresAtUtc.Value < endOfGrace ? expiresAtUtc : endOfGrace);
                    module.MarkActivated(now);
                    break;
                case SubscriptionStatus.Suspended:
                    if (expiresAtUtc.HasValue)
                        module.SetManualCoverage(expiresAtUtc);
                    break;
            }
        }

        IsSuspended = status == SubscriptionStatus.Suspended;
        SuspendedAtUtc = IsSuspended ? SuspendedAtUtc ?? now : null;
        RefreshAll(now, graceDays);
        Touch(now);
    }

    public SubscriptionPayment RecordPayment(
        Guid paymentId,
        TenantType tenantType,
        decimal amountReceived,
        SubscriptionPaymentMethod method,
        DateTimeOffset receivedAtUtc,
        string? reference,
        string? notes,
        IReadOnlyList<PaymentLineInput> lines,
        Guid recordedByUserId,
        DateTimeOffset now,
        int graceDays)
    {
        if (lines.Count == 0)
            throw new DomainException("VALIDATION_ERROR", "A payment needs at least one line.", 400);

        if (decimal.Round(lines.Sum(l => l.AgreedAmount), 2) != decimal.Round(amountReceived, 2))
            throw new DomainException("INVALID_AMOUNT", "The amount received must equal the sum of the lines' agreed amounts.", 400);

        var paidInThisPayment = lines.Select(l => l.Module).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var payment = SubscriptionPayment.Create(paymentId, TenantId, amountReceived, method, receivedAtUtc, reference, notes, recordedByUserId, now);

        foreach (var line in lines)
        {
            var definition = ModuleCatalog.Find(line.Module)
                ?? throw new DomainException("MODULE_NOT_AVAILABLE", "This module is not sold.");
            if (!definition.AllowedTenantTypes.Contains(tenantType))
                throw new DomainException("MODULE_NOT_AVAILABLE", $"{definition.Name} is not sold to {tenantType} tenants.");

            var paymentLine = SubscriptionPaymentLine.Create(
                payment.Id, definition.Name, line.Period, line.PeriodsCount, line.ListAmount, line.AgreedAmount,
                CoverageStart(definition.Name, now, graceDays), now);

            foreach (var required in definition.Requires)
            {
                if (!paidInThisPayment.Contains(required) && FindModule(required)?.IsActiveThrough(paymentLine.CoversToUtc) != true)
                {
                    throw new DomainException(
                        "MODULE_DEPENDENCY_MISSING",
                        $"{definition.Name} requires {required} to be active through {paymentLine.CoversToUtc:yyyy-MM-dd} or paid in the same payment.");
                }
            }

            payment.AddLine(paymentLine);
        }

        foreach (var paymentLine in payment.Lines)
        {
            var module = FindModule(paymentLine.ModuleName);
            if (module is null)
            {
                module = TenantSubscriptionModule.Create(Id, paymentLine.ModuleName, now);
                _modules.Add(module);
            }

            module.ApplyCoverage(paymentLine, now);
            module.RefreshState(now, graceDays, IsSuspended);
        }

        Touch(now);
        return payment;
    }

    // PaidThroughUtc of each module of the voided payment is recomputed from the other recorded lines and the manual
    // baseline (migrated expiry or a deprecated-adapter adjustment).
    public void VoidPayment(
        SubscriptionPayment payment,
        IReadOnlyCollection<SubscriptionPaymentLine> otherRecordedLines,
        string reason,
        Guid voidedByUserId,
        DateTimeOffset now,
        int graceDays)
    {
        if (payment.TenantId != TenantId)
            throw new DomainException("SUBSCRIPTION_PAYMENT_NOT_FOUND", "The payment does not belong to this tenant.", 404);

        payment.Void(reason, voidedByUserId, now);
        foreach (var moduleName in payment.Lines.Select(l => l.ModuleName).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var module = FindModule(moduleName);
            if (module is null)
                continue;

            var latest = otherRecordedLines
                .Where(l => string.Equals(l.ModuleName, moduleName, StringComparison.OrdinalIgnoreCase))
                .MaxBy(l => l.CoversToUtc);
            module.RecomputeCoverage(latest);
            module.RefreshState(now, graceDays, IsSuspended);
        }

        Touch(now);
    }

    public void ChangePlan(Guid planId, DateTimeOffset now)
    {
        PlanId = planId;
        Touch(now);
    }

    public void Suspend(DateTimeOffset now, int graceDays)
    {
        IsSuspended = true;
        SuspendedAtUtc ??= now;
        RefreshAll(now, graceDays);
        Touch(now);
    }

    public void Resume(DateTimeOffset now, int graceDays)
    {
        IsSuspended = false;
        SuspendedAtUtc = null;
        foreach (var module in ActiveRows())
            module.ClearSuspension();
        RefreshAll(now, graceDays);
        Touch(now);
    }

    // The module's data stays (read-only); a later payment for the module brings it back.
    public void RemoveModule(string module, DateTimeOffset now)
    {
        var row = FindModule(module);
        if (row is null || row.State == SubscriptionModuleState.Removed)
            throw new DomainException("MODULE_NOT_SUBSCRIBED", "The tenant's subscription has no such active module.", 404);

        row.Remove(now);
        Touch(now);
    }

    // Hourly job: moves paid-out modules to PastDue, then Expired after the grace period, and returns the renewal
    // reminders that are due (each stage once per paid period, deduplicated by LastReminderStage).
    public IReadOnlyList<ModuleLifecycleChange> AdvanceLifecycle(DateTimeOffset now, int graceDays, IReadOnlyList<int> reminderDays)
    {
        var changes = new List<ModuleLifecycleChange>();
        foreach (var module in ActiveRows())
        {
            var before = module.State;
            module.RefreshState(now, graceDays, IsSuspended);
            if (module.State != before && module.State is SubscriptionModuleState.PastDue or SubscriptionModuleState.Expired)
            {
                changes.Add(new ModuleLifecycleChange(
                    module.ModuleName,
                    module.State == SubscriptionModuleState.PastDue ? TenantModuleChangeKinds.PastDue : TenantModuleChangeKinds.Expired,
                    null,
                    module.PaidThroughUtc));
            }

            if (module.State == SubscriptionModuleState.Active && module.PaidThroughUtc is { } paidThrough)
            {
                var daysLeft = (paidThrough - now).TotalDays;
                var due = reminderDays.Where(d => daysLeft <= d).DefaultIfEmpty(-1).Min();
                if (due >= 0 && (module.LastReminderStage is null || module.LastReminderStage > due))
                {
                    module.SetReminderStage(due, now);
                    changes.Add(new ModuleLifecycleChange(module.ModuleName, RenewalDueKind, due, paidThrough));
                }
            }
        }

        if (changes.Count > 0)
            Touch(now);
        return changes;
    }

    public ModuleAccess AccessFor(string module, DateTimeOffset now, int graceDays)
        => FindModule(module)?.AccessAt(now, graceDays) ?? ModuleAccess.NotEnabled;

    // The single status shown where the old tenant fields were (tenant lists, dashboard, TenantAdmin view).
    public string SummaryStatus(DateTimeOffset now, int graceDays)
    {
        if (IsSuspended)
            return nameof(SubscriptionStatus.Suspended);
        if (ActiveRows().Any(m => m.AccessAt(now, graceDays) == ModuleAccess.Enabled))
            return nameof(SubscriptionStatus.Active);
        return ActiveRows().Any(m => m.ActivatedAtUtc.HasValue) ? nameof(SubscriptionStatus.Expired) : nameof(SubscriptionStatus.Pending);
    }

    public DateTimeOffset? EarliestPaidThroughUtc()
        => ActiveRows()
            .Where(m => m.State is SubscriptionModuleState.Active or SubscriptionModuleState.PastDue && m.PaidThroughUtc.HasValue)
            .Select(m => m.PaidThroughUtc)
            .Min();

    public IReadOnlyList<TenantModuleStateSnapshot> Snapshot()
        => _modules.Select(m => new TenantModuleStateSnapshot(m.ModuleName, m.State.ToString(), m.PaidThroughUtc)).ToList();

    private DateTimeOffset CoverageStart(string module, DateTimeOffset now, int graceDays)
    {
        // A renewal inside the paid period or its grace period continues from the old end, so the grace days are not free.
        var row = FindModule(module);
        return row is { State: not SubscriptionModuleState.Removed, ActivatedAtUtc: not null, PaidThroughUtc: { } paidThrough } &&
               now < paidThrough.AddDays(graceDays)
            ? paidThrough
            : now;
    }

    private IEnumerable<TenantSubscriptionModule> ActiveRows() => _modules.Where(m => m.State != SubscriptionModuleState.Removed);

    private void RefreshAll(DateTimeOffset now, int graceDays)
    {
        foreach (var module in ActiveRows())
            module.RefreshState(now, graceDays, IsSuspended);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = now;
}

public class TenantSubscriptionModule : BaseEntity
{
    public Guid TenantSubscriptionId { get; private set; }
    public string ModuleName { get; private set; } = default!;
    public BillingPeriod? BillingPeriod { get; private set; }
    public decimal? ListPrice { get; private set; }
    public decimal? AgreedPrice { get; private set; }
    public SubscriptionModuleState State { get; private set; }
    public DateTimeOffset? PaidThroughUtc { get; private set; }
    public DateTimeOffset? ManualPaidThroughUtc { get; private set; }
    public bool IsLegacyOpenEnded { get; private set; }
    public DateTimeOffset? ActivatedAtUtc { get; private set; }
    public DateTimeOffset? RemovedAtUtc { get; private set; }
    public int? LastReminderStage { get; private set; }

    private TenantSubscriptionModule() { }

    internal static TenantSubscriptionModule Create(Guid subscriptionId, string moduleName, DateTimeOffset now)
        => new()
        {
            TenantSubscriptionId = subscriptionId,
            ModuleName = moduleName,
            State = SubscriptionModuleState.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

    public ModuleAccess AccessAt(DateTimeOffset now, int graceDays)
    {
        if (State is not (SubscriptionModuleState.Active or SubscriptionModuleState.PastDue))
            return ModuleAccess.ReadOnly;
        if (PaidThroughUtc is not { } paidThrough)
            return IsLegacyOpenEnded ? ModuleAccess.Enabled : ModuleAccess.ReadOnly;
        return now < paidThrough.AddDays(graceDays) ? ModuleAccess.Enabled : ModuleAccess.ReadOnly;
    }

    internal bool IsActiveThrough(DateTimeOffset until)
        => State is SubscriptionModuleState.Active or SubscriptionModuleState.PastDue &&
           (PaidThroughUtc is null ? IsLegacyOpenEnded : PaidThroughUtc.Value >= until);

    internal void RefreshState(DateTimeOffset now, int graceDays, bool subscriptionSuspended)
    {
        if (State == SubscriptionModuleState.Removed)
            return;

        var next = subscriptionSuspended
            ? SubscriptionModuleState.Suspended
            : ActivatedAtUtc is null
                ? SubscriptionModuleState.Pending
                : PaidThroughUtc is not { } paidThrough
                    ? IsLegacyOpenEnded ? SubscriptionModuleState.Active : SubscriptionModuleState.Expired
                    : now < paidThrough
                        ? SubscriptionModuleState.Active
                        : now < paidThrough.AddDays(graceDays) ? SubscriptionModuleState.PastDue : SubscriptionModuleState.Expired;

        if (next != State)
        {
            State = next;
            UpdatedAt = now;
        }
    }

    internal void ApplyCoverage(SubscriptionPaymentLine line, DateTimeOffset now)
    {
        if (State == SubscriptionModuleState.Removed)
        {
            RemovedAtUtc = null;
            State = SubscriptionModuleState.Pending;
        }

        BillingPeriod = line.BillingPeriod;
        ListPrice = decimal.Round(line.ListAmount / line.PeriodsCount, 2);
        AgreedPrice = decimal.Round(line.AgreedAmount / line.PeriodsCount, 2);
        PaidThroughUtc = PaidThroughUtc.HasValue && PaidThroughUtc.Value > line.CoversToUtc ? PaidThroughUtc : line.CoversToUtc;
        IsLegacyOpenEnded = false;
        ActivatedAtUtc ??= now;
        LastReminderStage = null;
        UpdatedAt = now;
    }

    internal void RecomputeCoverage(SubscriptionPaymentLine? latestRemainingLine)
    {
        var fromLines = latestRemainingLine?.CoversToUtc;
        PaidThroughUtc = (fromLines, ManualPaidThroughUtc) switch
        {
            ({ } a, { } b) => a > b ? a : b,
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => null
        };

        if (latestRemainingLine is not null)
        {
            BillingPeriod = latestRemainingLine.BillingPeriod;
            ListPrice = decimal.Round(latestRemainingLine.ListAmount / latestRemainingLine.PeriodsCount, 2);
            AgreedPrice = decimal.Round(latestRemainingLine.AgreedAmount / latestRemainingLine.PeriodsCount, 2);
        }

        LastReminderStage = null;
    }

    // An audited manual end date (migration, compatibility adapter); null means open-ended, as the old tenant fields allowed.
    internal void SetManualCoverage(DateTimeOffset? paidThroughUtc)
    {
        ManualPaidThroughUtc = paidThroughUtc;
        PaidThroughUtc = paidThroughUtc;
        IsLegacyOpenEnded = paidThroughUtc is null;
        LastReminderStage = null;
    }

    internal void MarkActivated(DateTimeOffset now) => ActivatedAtUtc ??= now;

    internal void ResetToPending()
    {
        ActivatedAtUtc = null;
        State = SubscriptionModuleState.Pending;
    }

    internal void ClearSuspension()
    {
        if (State == SubscriptionModuleState.Suspended)
            State = SubscriptionModuleState.Pending;
    }

    internal void Remove(DateTimeOffset now)
    {
        State = SubscriptionModuleState.Removed;
        RemovedAtUtc = now;
        UpdatedAt = now;
    }

    internal void SetReminderStage(int daysBefore, DateTimeOffset now)
    {
        LastReminderStage = daysBefore;
        UpdatedAt = now;
    }
}
