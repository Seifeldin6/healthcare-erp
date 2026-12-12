using System.Globalization;
using System.Text;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.PatientRegistry;

public static class PatientFileNumbers
{
    // Opens the patient's file at the tenant, or returns the existing one. Must run inside the caller's transaction: the
    // tenant's counter row is locked first (FOR UPDATE) and only then is the file looked up, so two concurrent openers of
    // the same tenant are serialized, a patient never gets two files, and a number is used only when the file is written.
    public static async Task<PatientFileNumber> EnsureOpenAsync(CoreDbContext db, Guid tenantId, Guid patientId, Guid? openedByUserId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Opening a patient file needs an open transaction.");

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO core.patient_file_counters ("TenantId", "LastNumber") VALUES ({tenantId}, 0) ON CONFLICT ("TenantId") DO NOTHING""", ct);
        var last = (await db.Database
            .SqlQuery<long>($"""SELECT "LastNumber" AS "Value" FROM core.patient_file_counters WHERE "TenantId" = {tenantId} FOR UPDATE""")
            .ToListAsync(ct)).Single();

        var existing = await db.PatientFileNumbers.FirstOrDefaultAsync(f => f.TenantId == tenantId && f.PatientId == patientId, ct);
        if (existing is not null)
            return existing;

        var next = last + 1;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE core.patient_file_counters SET "LastNumber" = {next} WHERE "TenantId" = {tenantId}""", ct);

        var file = PatientFileNumber.Open(tenantId, patientId, next, openedByUserId, DateTimeOffset.UtcNow);
        db.PatientFileNumbers.Add(file);
        await db.SaveChangesAsync(ct);
        return file;
    }
}

public static class PatientIdentityRules
{
    private static readonly HashSet<string> GovernorateCodes =
    [
        "01", "02", "03", "04", "11", "12", "13", "14", "15", "16", "17", "18", "19",
        "21", "22", "23", "24", "25", "26", "27", "28", "29", "31", "32", "33", "34", "35", "88"
    ];

    public static string DigitsOnly(string? value) => new((value ?? string.Empty).Where(char.IsDigit).ToArray());

    // Egyptian national number: 14 digits = century (2 for 1900s, 3 for 2000s), YYMMDD of birth, governorate code, a
    // 4-digit sequence (odd for men) and a check digit. The embedded birth date must equal the date of birth given, which
    // catches most typing errors at the desk.
    public static bool IsValidEgyptianNationalId(string nationalId, DateOnly dateOfBirth)
    {
        if (nationalId.Length != 14 || !nationalId.All(char.IsDigit))
            return false;

        var century = nationalId[0] switch { '2' => 1900, '3' => 2000, _ => 0 };
        if (century == 0)
            return false;

        if (!DateOnly.TryParseExact(
                $"{century + int.Parse(nationalId.Substring(1, 2), CultureInfo.InvariantCulture):D4}{nationalId.Substring(3, 4)}",
                "yyyyMMdd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var embedded))
            return false;

        return embedded == dateOfBirth &&
               embedded <= DateOnly.FromDateTime(DateTime.UtcNow) &&
               GovernorateCodes.Contains(nationalId.Substring(7, 2));
    }

    // Phones are stored as typed at registration (E.164 such as +2012...); local Egyptian numbers (01...) are searched in
    // both forms.
    public static IReadOnlyList<string> PhoneCandidates(string raw)
    {
        var trimmed = raw.Trim().Replace(" ", string.Empty).Replace("-", string.Empty);
        var digits = DigitsOnly(trimmed);
        var candidates = new List<string> { trimmed };
        if (digits.StartsWith("01", StringComparison.Ordinal) && digits.Length == 11)
            candidates.Add("+2" + digits);
        if (digits.StartsWith("201", StringComparison.Ordinal) && digits.Length == 12)
        {
            candidates.Add("+" + digits);
            candidates.Add("0" + digits[2..]);
        }

        return candidates.Distinct().ToList();
    }

    public static string MaskPhone(string phone)
        => phone.Length <= 4 ? new string('*', phone.Length) : string.Concat(phone.AsSpan(0, Math.Min(4, phone.Length - 4)), new string('*', Math.Max(0, phone.Length - 7)), phone.AsSpan(phone.Length - 3));

    // Comparison key for duplicate detection: case, spacing, Arabic letter variants (alef forms, teh marbuta, alef
    // maksura) and diacritics are ignored.
    public static string NormalizeName(string name)
    {
        var builder = new StringBuilder(name.Length);
        var lastWasSpace = true;
        foreach (var raw in name.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark)
                continue;

            var c = raw switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                'ـ' => '\0',
                _ => char.ToLowerInvariant(raw)
            };
            if (c == '\0')
                continue;

            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace)
                    builder.Append(' ');
                lastWasSpace = true;
                continue;
            }

            builder.Append(c);
            lastWasSpace = false;
        }

        return builder.ToString().Trim();
    }
}

public static class TenantBrandingScopes
{
    public const string TenantBranding = "TenantBranding";
    public const string UserPhoto = "UserPhoto";

    public static MediaScope BrandingOf(Guid tenantId) => new(TenantBranding, tenantId);

    public static MediaScope PhotoOf(Guid userId) => new(UserPhoto, userId);
}

public sealed class TenantBrandingReader : ITenantBrandingReader
{
    private readonly CoreDbContext _db;
    private readonly IMediaFileService _media;

    public TenantBrandingReader(CoreDbContext db, IMediaFileService media)
    {
        _db = db;
        _media = media;
    }

    public async Task<TenantLetterhead?> GetLetterheadAsync(Guid tenantId, bool includeLogoLink, CancellationToken ct = default)
    {
        var tenantName = await _db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Name).FirstOrDefaultAsync(ct);
        if (tenantName is null)
            return null;

        var branding = await _db.TenantBrandings.AsNoTracking().FirstOrDefaultAsync(b => b.TenantId == tenantId, ct);
        string? logoUrl = null;
        DateTimeOffset? logoExpires = null;
        if (includeLogoLink && branding?.LogoFileId is { } logoFileId)
        {
            // A storage outage leaves the letterhead without its logo instead of failing the printout.
            var links = await _media.CreateLinksAsync(TenantBrandingScopes.BrandingOf(tenantId), logoFileId, ct);
            if (links.Succeeded)
            {
                logoUrl = links.Value!.Url;
                logoExpires = links.Value.ExpiresAtUtc;
            }
        }

        return new TenantLetterhead(
            tenantId,
            branding?.DisplayName ?? tenantName,
            branding?.LegalName,
            branding?.Address,
            branding?.Phone,
            branding?.Email,
            branding?.TaxRegistrationNumber,
            branding?.CommercialRegistrationNumber,
            branding?.FooterText,
            branding?.LogoFileId,
            logoUrl,
            logoExpires,
            branding is not null);
    }
}
