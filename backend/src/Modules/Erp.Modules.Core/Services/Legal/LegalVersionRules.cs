using Erp.Modules.Core.Enums;

namespace Erp.Modules.Core.Services.Legal;

public sealed record VersionInfo(
    Guid Id,
    Guid LegalDocumentId,
    int VersionNumber,
    LegalVersionStatus Status,
    bool RequiresReacceptance,
    DateTimeOffset? EffectiveAtUtc,
    DateTimeOffset? PublishedAtUtc,
    string TitleAr,
    string TitleEn);

// Version selection for one document, from its non-draft versions:
// - in force: the highest version already effective (its status may be Retired while a newer one waits for its date);
// - upcoming: the published version whose effective date is still ahead;
// - baseline: the oldest version an acceptance may have been given for and still count. Editorial fixes
//   (RequiresReacceptance = false) keep acceptances of the version before them valid.
public static class LegalVersionRules
{
    public static VersionInfo? InForce(IEnumerable<VersionInfo> versions, DateTimeOffset now)
        => versions
            .Where(v => v.Status != LegalVersionStatus.Draft && v.PublishedAtUtc.HasValue && v.EffectiveAtUtc <= now)
            .MaxBy(v => v.VersionNumber);

    public static VersionInfo? Upcoming(IEnumerable<VersionInfo> versions, DateTimeOffset now)
        => versions.FirstOrDefault(v => v.Status == LegalVersionStatus.Published && v.EffectiveAtUtc > now);

    public static int BaselineVersionNumber(IReadOnlyList<VersionInfo> versions, VersionInfo inForce)
    {
        var published = versions
            .Where(v => v.Status != LegalVersionStatus.Draft && v.PublishedAtUtc.HasValue && v.VersionNumber <= inForce.VersionNumber)
            .OrderByDescending(v => v.VersionNumber)
            .ToList();

        var baseline = inForce.VersionNumber;
        foreach (var version in published)
        {
            baseline = version.VersionNumber;
            if (version.RequiresReacceptance)
                break;
        }

        return baseline;
    }

    // A user may accept the version in force or the upcoming one; anything else is outdated.
    public static bool IsAcceptable(IReadOnlyList<VersionInfo> versions, Guid versionId, DateTimeOffset now)
        => InForce(versions, now)?.Id == versionId || Upcoming(versions, now)?.Id == versionId;
}
