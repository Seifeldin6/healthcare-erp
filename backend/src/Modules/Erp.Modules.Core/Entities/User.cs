using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

public class User : BaseEntity
{
    public Guid? TenantId { get; private set; }
    public string Email { get; private set; } = string.Empty;

    // Lower-case, trimmed copy of Email; uniqueness and lookups use it so addresses differing only by case collide.
    public string NormalizedEmail { get; private set; } = string.Empty;
    public string PhoneNumber { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; } = true;
    public bool CanIssueRefundApprovalCodes { get; private set; }

    // Carried in every access token; any change that must end existing sessions replaces it.
    public string SecurityStamp { get; private set; } = NewStamp();
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    // Set by sign-in and by session refresh (written with an atomic update, not through this entity); the platform
    // owner console derives the tenant's last activity from it.
    public DateTimeOffset? LastSignInAtUtc { get; private set; }

    // Language of the out-of-band notification text (SMS, email, WhatsApp): "ar" or "en".
    public string PreferredLocale { get; private set; } = DefaultLocale;

    public const string DefaultLocale = "ar";

    // A patient registered at a front desk: the account cannot sign in (its password hash matches no password) until the
    // patient claims it; notifications still reach the in-app inbox, and email only when a real address was given.
    public bool IsDeskRegistered { get; private set; }

    // Profile photo: an image file in the user's storage partition (tenant for staff, patient for patients).
    public Guid? PhotoFileId { get; private set; }

    // Reserved top-level domain (RFC 2606): an address here is never deliverable, so email delivery skips it.
    public const string PlaceholderEmailDomain = "patients.invalid";

    public static bool IsPlaceholderEmail(string? email)
        => email is not null && email.EndsWith("@" + PlaceholderEmailDomain, StringComparison.OrdinalIgnoreCase);

    // A dependent (a child) registered without a phone of its own gets this unique, non-dialable placeholder; the guardian's
    // account is the contact. SMS and WhatsApp delivery skip it.
    public const string PlaceholderPhonePrefix = "dep-";

    public static bool IsPlaceholderPhone(string? phone)
        => phone is not null && phone.StartsWith(PlaceholderPhonePrefix, StringComparison.Ordinal);

    private User() { }

    public static User CreateDeskRegisteredPatient(Guid id, string? email, string? phoneNumber, string unusablePasswordHash, string fullName)
    {
        var user = Create(
            id,
            null,
            email ?? $"desk-{id:N}@{PlaceholderEmailDomain}",
            phoneNumber ?? PlaceholderPhonePrefix + id.ToString("N")[..28],
            unusablePasswordHash,
            fullName,
            UserRole.Patient);
        user.IsDeskRegistered = true;
        return user;
    }

    public void SetPhoto(Guid? fileId)
    {
        PhotoFileId = fileId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetPreferredLocale(string locale)
    {
        PreferredLocale = locale;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static User Create(
        Guid? tenantId,
        string email,
        string phoneNumber,
        string passwordHash,
        string fullName,
        UserRole role)
    {
        return new User
        {
            TenantId = tenantId,
            Email = email.Trim(),
            NormalizedEmail = NormalizeEmail(email),
            PhoneNumber = phoneNumber,
            PasswordHash = passwordHash,
            FullName = fullName,
            Role = role
        };
    }

    public static User Create(
        Guid id,
        Guid? tenantId,
        string email,
        string phoneNumber,
        string passwordHash,
        string fullName,
        UserRole role)
    {
        var user = Create(tenantId, email, phoneNumber, passwordHash, fullName, role);
        user.Id = id;
        return user;
    }

    public void SetActive(bool isActive)
    {
        if (IsActive && !isActive)
            RotateSecurityStamp();
        IsActive = isActive;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void ChangePassword(string passwordHash)
    {
        PasswordHash = passwordHash;
        RotateSecurityStamp();
    }

    public void ChangeRole(UserRole role)
    {
        if (Role == role)
            return;
        Role = role;
        RotateSecurityStamp();
    }

    public void MoveToTenant(Guid? tenantId)
    {
        if (TenantId == tenantId)
            return;
        TenantId = tenantId;
        RotateSecurityStamp();
    }

    public void Delete(string? deletedBy)
    {
        SoftDelete(deletedBy);
        RotateSecurityStamp();
    }

    private void RotateSecurityStamp()
    {
        SecurityStamp = NewStamp();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static string NewStamp() => Guid.NewGuid().ToString("N");

    public void SetRefundCodePermission(bool canIssue)
    {
        CanIssueRefundApprovalCodes = canIssue;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
