using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Data;

// Seeds one document per applicable type and audience, each with a version 1 placeholder text in Arabic and English that
// is clearly marked as a draft for a lawyer to replace. Outside Development the placeholders stay drafts, so nothing is
// required until the platform owner publishes lawyer-drafted texts. Development publishes them (unless
// Legal:PublishPlaceholdersInDevelopment is false) so the acceptance and consent flows can be exercised.
public static class LegalDocumentSeeder
{
    public const string PlaceholderTitlePrefixEn = "DRAFT - to be replaced by a lawyer";
    public const string PlaceholderTitlePrefixAr = "مسودة - يستبدلها محامٍ";

    public static readonly IReadOnlyList<(LegalDocumentType Type, LegalAudience[] Audiences)> Matrix =
    [
        (LegalDocumentType.TermsOfUse, [LegalAudience.Patient, LegalAudience.Consultant, LegalAudience.Pharmacy, LegalAudience.Website]),
        (LegalDocumentType.PrivacyPolicy, [LegalAudience.Patient, LegalAudience.Staff, LegalAudience.Consultant, LegalAudience.Pharmacy, LegalAudience.Website]),
        (LegalDocumentType.CookiePolicy, [LegalAudience.Website]),
        (LegalDocumentType.HealthDataConsent, [LegalAudience.Patient]),
        (LegalDocumentType.HistorySharingConsent, [LegalAudience.Patient]),
        (LegalDocumentType.TelemedicineConsent, [LegalAudience.Patient]),
        (LegalDocumentType.CancellationRefundPolicy, [LegalAudience.Patient, LegalAudience.Website]),
        (LegalDocumentType.PharmacyOrderingTerms, [LegalAudience.Patient]),
        (LegalDocumentType.TenantSubscriptionAgreement, [LegalAudience.Tenant]),
        (LegalDocumentType.ConsultantAgreement, [LegalAudience.Consultant]),
        (LegalDocumentType.PharmacyPartnerAgreement, [LegalAudience.Pharmacy]),
        (LegalDocumentType.AcceptableUsePolicy, [LegalAudience.Tenant, LegalAudience.Staff, LegalAudience.Consultant])
    ];

    public static async Task SeedAsync(CoreDbContext db, bool publishPlaceholders, CancellationToken ct = default)
    {
        var existing = await db.LegalDocuments
            .Select(d => new { d.Id, d.DocumentType, d.Audience })
            .ToListAsync(ct);

        var now = DateTimeOffset.UtcNow;
        foreach (var (type, audiences) in Matrix)
        {
            foreach (var audience in audiences)
            {
                if (existing.Any(d => d.DocumentType == type && d.Audience == audience))
                    continue;

                var document = LegalDocument.Create(type, audience);
                var version = LegalDocumentVersion.CreateDraft(
                    document.Id,
                    1,
                    $"{PlaceholderTitlePrefixAr}: {ArabicName(type)} ({ArabicAudience(audience)})",
                    $"{PlaceholderTitlePrefixEn}: {EnglishName(type)} ({audience})",
                    PlaceholderBodyAr(type, audience),
                    PlaceholderBodyEn(type, audience),
                    isPlaceholder: true);
                db.LegalDocuments.Add(document);
                db.LegalDocumentVersions.Add(version);
            }
        }

        await db.SaveChangesAsync(ct);

        if (!publishPlaceholders)
            return;

        var documentsWithoutPublication = await db.LegalDocuments
            .Where(d => !db.LegalDocumentVersions.Any(v => v.LegalDocumentId == d.Id && v.Status != LegalVersionStatus.Draft))
            .Select(d => d.Id)
            .ToListAsync(ct);
        var drafts = await db.LegalDocumentVersions
            .Where(v => documentsWithoutPublication.Contains(v.LegalDocumentId) && v.Status == LegalVersionStatus.Draft && v.IsPlaceholder && v.VersionNumber == 1)
            .ToListAsync(ct);
        foreach (var draft in drafts)
            draft.Publish(SystemActor.UserId, "Development placeholder published at startup.", null, requiresReacceptance: true, now, notifyUsers: false);

        await db.SaveChangesAsync(ct);
    }

    // Placeholder versions in force or upcoming. Outside Development startup refuses to run with any, so users are never
    // asked to accept a text that has no legal effect; the operator either publishes lawyer-drafted versions first (in a
    // Development copy) or starts once with Legal:RetirePublishedPlaceholders=true, which retires them (audited).
    public static Task<int> PublishedPlaceholderCountAsync(CoreDbContext db, CancellationToken ct = default)
        => db.LegalDocumentVersions.AsNoTracking().CountAsync(v => v.IsPlaceholder && v.Status == LegalVersionStatus.Published, ct);

    public static async Task<int> RetirePublishedPlaceholdersAsync(CoreDbContext db, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var published = await db.LegalDocumentVersions
            .Where(v => v.IsPlaceholder && v.Status == LegalVersionStatus.Published)
            .ToListAsync(ct);
        foreach (var version in published)
        {
            version.Retire(now);
            db.AuditLogs.Add(AuditLog.Create(
                SystemActor.UserId, null, ModuleNames.Core, nameof(LegalDocumentVersion), version.Id.ToString(),
                AuditActionType.RetireLegalPlaceholder,
                System.Text.Json.JsonSerializer.Serialize(new { Status = nameof(LegalVersionStatus.Published) }),
                System.Text.Json.JsonSerializer.Serialize(new { Status = nameof(LegalVersionStatus.Retired), version.LegalDocumentId, version.VersionNumber }),
                "Placeholder legal text retired at startup outside Development (Legal:RetirePublishedPlaceholders)."));
        }

        await db.SaveChangesAsync(ct);
        return published.Count;
    }

    // Audiences that accept documents but have no version in force yet; logged as a startup warning outside Development.
    public static async Task<IReadOnlyList<string>> AudiencesWithoutPublishedDocumentsAsync(CoreDbContext db, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var published = await db.LegalDocumentVersions.AsNoTracking()
            .Where(v => v.Status != LegalVersionStatus.Draft && v.EffectiveAtUtc <= now)
            .Join(db.LegalDocuments.AsNoTracking(), v => v.LegalDocumentId, d => d.Id, (v, d) => d.Audience)
            .Distinct()
            .ToListAsync(ct);

        return Enum.GetValues<LegalAudience>()
            .Where(a => a != LegalAudience.Website && a != LegalAudience.Pharmacy && !published.Contains(a))
            .Select(a => a.ToString())
            .ToList();
    }

    private static string PlaceholderBodyEn(LegalDocumentType type, LegalAudience audience) =>
        $"""
        # {PlaceholderTitlePrefixEn}

        This is placeholder text for the {EnglishName(type)} ({audience}). It has no legal effect.

        The platform owner must replace it with text drafted by a qualified lawyer, in Arabic and English, before real users accept it.
        """;

    private static string PlaceholderBodyAr(LegalDocumentType type, LegalAudience audience) =>
        $"""
        # {PlaceholderTitlePrefixAr}

        هذا نص مؤقت لوثيقة {ArabicName(type)} ({ArabicAudience(audience)}). ليس له أي أثر قانوني.

        يجب على مالك المنصة استبداله بنص يصوغه محامٍ مؤهل باللغتين العربية والإنجليزية قبل أن يقبله المستخدمون الفعليون.
        """;

    private static string EnglishName(LegalDocumentType type) => type switch
    {
        LegalDocumentType.TermsOfUse => "Terms of Use",
        LegalDocumentType.PrivacyPolicy => "Privacy Policy",
        LegalDocumentType.CookiePolicy => "Cookie Policy",
        LegalDocumentType.HealthDataConsent => "Consent to Health Data Processing",
        LegalDocumentType.HistorySharingConsent => "Consent to Sharing Medical History",
        LegalDocumentType.TelemedicineConsent => "Telemedicine Consent",
        LegalDocumentType.CancellationRefundPolicy => "Cancellation and Refund Policy",
        LegalDocumentType.PharmacyOrderingTerms => "Pharmacy Ordering Terms",
        LegalDocumentType.TenantSubscriptionAgreement => "Subscription Agreement and Data Processing Agreement",
        LegalDocumentType.ConsultantAgreement => "Consultant Agreement",
        LegalDocumentType.PharmacyPartnerAgreement => "Pharmacy Partner Agreement",
        LegalDocumentType.AcceptableUsePolicy => "Acceptable Use Policy",
        _ => type.ToString()
    };

    private static string ArabicName(LegalDocumentType type) => type switch
    {
        LegalDocumentType.TermsOfUse => "شروط الاستخدام",
        LegalDocumentType.PrivacyPolicy => "سياسة الخصوصية",
        LegalDocumentType.CookiePolicy => "سياسة ملفات تعريف الارتباط",
        LegalDocumentType.HealthDataConsent => "الموافقة على معالجة البيانات الصحية",
        LegalDocumentType.HistorySharingConsent => "الموافقة على مشاركة السجل الطبي",
        LegalDocumentType.TelemedicineConsent => "الموافقة على الاستشارات عن بعد",
        LegalDocumentType.CancellationRefundPolicy => "سياسة الإلغاء والاسترداد",
        LegalDocumentType.PharmacyOrderingTerms => "شروط الطلب من الصيدليات",
        LegalDocumentType.TenantSubscriptionAgreement => "اتفاقية الاشتراك واتفاقية معالجة البيانات",
        LegalDocumentType.ConsultantAgreement => "اتفاقية الاستشاري",
        LegalDocumentType.PharmacyPartnerAgreement => "اتفاقية شراكة الصيدلية",
        LegalDocumentType.AcceptableUsePolicy => "سياسة الاستخدام المقبول",
        _ => type.ToString()
    };

    private static string ArabicAudience(LegalAudience audience) => audience switch
    {
        LegalAudience.Patient => "المرضى",
        LegalAudience.Tenant => "المنشآت المشتركة",
        LegalAudience.Staff => "موظفو المنشآت",
        LegalAudience.Consultant => "الاستشاريون",
        LegalAudience.Pharmacy => "الصيدليات",
        LegalAudience.Website => "زوار الموقع",
        _ => audience.ToString()
    };
}
