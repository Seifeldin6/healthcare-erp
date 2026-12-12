using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

public enum SubscriberType
{
    Tenant,
    Consultant,
    Pharmacy
}

// A business contact of a tenant (owner, manager, accountant), kept by the platform owner. Never a patient.
public class TenantContact : BaseEntity
{
    public const int MaxNameLength = 200;
    public const int MaxTitleLength = 100;

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Title { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public bool IsPrimary { get; private set; }

    private TenantContact() { }

    public static TenantContact Create(Guid id, Guid tenantId, string name, string? title, string? phone, string? email, bool isPrimary, DateTimeOffset now)
    {
        var contact = new TenantContact { Id = id, TenantId = tenantId, CreatedAt = now };
        contact.Update(name, title, phone, email, isPrimary, now);
        return contact;
    }

    public void Update(string name, string? title, string? phone, string? email, bool isPrimary, DateTimeOffset now)
    {
        Name = name.Trim();
        Title = Clean(title);
        Phone = Clean(phone);
        Email = Clean(email);
        IsPrimary = isPrimary;
        UpdatedAt = now;
    }

    public void ClearPrimary(DateTimeOffset now)
    {
        if (!IsPrimary)
            return;
        IsPrimary = false;
        UpdatedAt = now;
    }

    public void Remove(DateTimeOffset now, string? removedBy)
    {
        IsPrimary = false;
        SoftDelete(removedBy);
        UpdatedAt = now;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

// Append-only internal note of the platform owner about a subscriber: there is no update or delete; a correction is a
// new note (the table also refuses UPDATE and DELETE). Notes must never contain patient data.
public class SubscriberNote : BaseEntity
{
    public const int MaxBodyLength = 4000;

    public SubscriberType SubscriberType { get; private set; }
    public Guid SubscriberId { get; private set; }
    public Guid AuthorUserId { get; private set; }
    public string Body { get; private set; } = string.Empty;

    private SubscriberNote() { }

    public static SubscriberNote Create(SubscriberType subscriberType, Guid subscriberId, Guid authorUserId, string body, DateTimeOffset now)
    {
        var text = body.Trim();
        if (text.Length is 0 or > MaxBodyLength)
            throw new DomainException("VALIDATION_ERROR", $"A note must be 1 to {MaxBodyLength} characters.", 400);

        return new SubscriberNote
        {
            SubscriberType = subscriberType,
            SubscriberId = subscriberId,
            AuthorUserId = authorUserId,
            Body = text,
            CreatedAt = now,
            UpdatedAt = now
        };
    }
}

// One tenant's usage on one UTC day, written by TenantUsageSnapshotService from every module's ITenantUsageReader.
// A recomputed day replaces its rows. Counts only, no patient dimension.
public class TenantUsageDaily
{
    public Guid TenantId { get; private set; }
    public DateOnly UsageDate { get; private set; }
    public int ActiveStaffUsers { get; private set; }
    public int SignIns { get; private set; }
    public int BookingsCreated { get; private set; }
    public int VisitsCompleted { get; private set; }
    public int ConsultationsCompleted { get; private set; }
    public long StorageBytes { get; private set; }
    public DateTimeOffset ComputedAtUtc { get; private set; }

    private TenantUsageDaily() { }

    public static TenantUsageDaily Create(
        Guid tenantId,
        DateOnly usageDate,
        int activeStaffUsers,
        int signIns,
        int bookingsCreated,
        int visitsCompleted,
        int consultationsCompleted,
        long storageBytes,
        DateTimeOffset computedAtUtc)
        => new()
        {
            TenantId = tenantId,
            UsageDate = usageDate,
            ActiveStaffUsers = activeStaffUsers,
            SignIns = signIns,
            BookingsCreated = bookingsCreated,
            VisitsCompleted = visitsCompleted,
            ConsultationsCompleted = consultationsCompleted,
            StorageBytes = storageBytes,
            ComputedAtUtc = computedAtUtc
        };
}
