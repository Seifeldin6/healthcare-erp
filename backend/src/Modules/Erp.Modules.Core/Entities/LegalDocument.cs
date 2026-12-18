using System.Security.Cryptography;
using System.Text;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

// One legal text per document type and audience; its wording lives in versions.
public class LegalDocument : BaseEntity
{
    public LegalDocumentType DocumentType { get; private set; }
    public LegalAudience Audience { get; private set; }

    private LegalDocument() { }

    public static LegalDocument Create(LegalDocumentType documentType, LegalAudience audience, Guid? id = null)
        => new() { Id = id ?? Guid.NewGuid(), DocumentType = documentType, Audience = audience };
}

// A version is editable only as a Draft. Publishing makes it immutable; the previous published version is retired in the
// same transaction (a partial unique index allows one Published version per document). A version with a future
// EffectiveAtUtc is "upcoming": until then the latest version that is already effective stays the one in force, even
// though its status is Retired.
public class LegalDocumentVersion : BaseEntity
{
    public const string NotDraftCode = "LEGAL_VERSION_NOT_DRAFT";

    public Guid LegalDocumentId { get; private set; }
    public int VersionNumber { get; private set; }
    public LegalVersionStatus Status { get; private set; }
    public string TitleAr { get; private set; } = default!;
    public string TitleEn { get; private set; } = default!;
    public string BodyAr { get; private set; } = default!;
    public string BodyEn { get; private set; } = default!;
    public string ContentSha256 { get; private set; } = default!;
    public bool IsPlaceholder { get; private set; }
    public bool RequiresReacceptance { get; private set; } = true;
    public DateTimeOffset? EffectiveAtUtc { get; private set; }
    public DateTimeOffset? PublishedAtUtc { get; private set; }
    public Guid? PublishedByUserId { get; private set; }
    public string? PublicationReason { get; private set; }
    public DateTimeOffset? RetiredAtUtc { get; private set; }

    // Null while the users who must accept this published version are still being notified (LEGAL_DOCUMENT_UPDATED);
    // set at publication when nobody needs a notice.
    public DateTimeOffset? NotificationsCompletedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    private LegalDocumentVersion() { }

    public static LegalDocumentVersion CreateDraft(
        Guid legalDocumentId,
        int versionNumber,
        string titleAr,
        string titleEn,
        string bodyAr,
        string bodyEn,
        bool isPlaceholder = false,
        Guid? id = null)
    {
        var version = new LegalDocumentVersion
        {
            Id = id ?? Guid.NewGuid(),
            LegalDocumentId = legalDocumentId,
            VersionNumber = versionNumber,
            Status = LegalVersionStatus.Draft,
            IsPlaceholder = isPlaceholder
        };
        version.SetContent(titleAr, titleEn, bodyAr, bodyEn);
        return version;
    }

    public bool IsEffectiveAt(DateTimeOffset now)
        => Status != LegalVersionStatus.Draft && PublishedAtUtc.HasValue && EffectiveAtUtc <= now;

    // An edited draft is the owner's own text, no longer the seeded placeholder.
    public void UpdateDraft(string titleAr, string titleEn, string bodyAr, string bodyEn)
    {
        EnsureDraft();
        SetContent(titleAr, titleEn, bodyAr, bodyEn);
        IsPlaceholder = false;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Publish(Guid publishedByUserId, string reason, DateTimeOffset? effectiveAtUtc, bool requiresReacceptance, DateTimeOffset now, bool notifyUsers = false)
    {
        EnsureDraft();
        Status = LegalVersionStatus.Published;
        PublishedAtUtc = now;
        PublishedByUserId = publishedByUserId;
        PublicationReason = reason;
        EffectiveAtUtc = effectiveAtUtc is { } at && at > now ? at.ToUniversalTime() : now;
        RequiresReacceptance = requiresReacceptance;
        NotificationsCompletedAtUtc = notifyUsers ? null : now;
        UpdatedAt = now;
    }

    public void CompleteNotifications(DateTimeOffset now)
    {
        NotificationsCompletedAtUtc = now;
        UpdatedAt = now;
    }

    public void Retire(DateTimeOffset now)
    {
        if (Status != LegalVersionStatus.Published)
            return;

        Status = LegalVersionStatus.Retired;
        RetiredAtUtc = now;
        UpdatedAt = now;
    }

    private void EnsureDraft()
    {
        if (Status != LegalVersionStatus.Draft)
            throw new DomainException(NotDraftCode, "Only a draft version can be changed or published.");
    }

    private void SetContent(string titleAr, string titleEn, string bodyAr, string bodyEn)
    {
        TitleAr = titleAr.Trim();
        TitleEn = titleEn.Trim();
        BodyAr = bodyAr;
        BodyEn = bodyEn;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{TitleAr}\n{TitleEn}\n{BodyAr}\n{BodyEn}"));
        ContentSha256 = Convert.ToHexStringLower(hash);
    }
}

// Append-only record that a user accepted one version. A unique index on (UserId, DocumentVersionId) makes a repeated
// acceptance return the existing row.
public class LegalAcceptance : BaseEntity
{
    public Guid UserId { get; private set; }
    public Guid DocumentVersionId { get; private set; }
    public DateTimeOffset AcceptedAtUtc { get; private set; }
    public AcceptanceChannel Channel { get; private set; }
    public string? ClientInfo { get; private set; }
    public string? IpAddress { get; private set; }
    public string Locale { get; private set; } = default!;

    private LegalAcceptance() { }

    public static LegalAcceptance Create(
        Guid userId,
        Guid documentVersionId,
        AcceptanceChannel channel,
        string locale,
        string? clientInfo,
        string? ipAddress,
        DateTimeOffset now)
        => new()
        {
            UserId = userId,
            DocumentVersionId = documentVersionId,
            AcceptedAtUtc = now,
            Channel = channel,
            Locale = locale,
            ClientInfo = clientInfo is { Length: > 200 } ? clientInfo[..200] : clientInfo,
            IpAddress = ipAddress is { Length: > 64 } ? ipAddress[..64] : ipAddress
        };
}
