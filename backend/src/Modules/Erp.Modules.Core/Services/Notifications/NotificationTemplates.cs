using System.Text.RegularExpressions;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.Notifications;

public static partial class NotificationTemplateRules
{
    public const string Arabic = "ar";
    public const string English = "en";

    public static readonly IReadOnlyList<string> Locales = [Arabic, English];

    // Templates carry no clinical data: the only values they can use are the recipient's name, the platform name and, for
    // appointment reminders, the signed confirm and cancel links (empty for every other notification).
    public static readonly IReadOnlySet<string> Placeholders = new HashSet<string>(StringComparer.Ordinal) { "fullName", "appName", ConfirmLink, CancelLink };

    public const string ConfirmLink = "confirmLink";
    public const string CancelLink = "cancelLink";

    public static readonly IReadOnlyList<NotificationChannel> TemplateChannels =
        [NotificationChannel.Email, NotificationChannel.Sms, NotificationChannel.WhatsApp];

    public const int MaxSmsLength = 480;

    public static bool IsLocale(string? locale) => locale is Arabic or English;

    public static IReadOnlyList<string> UnknownPlaceholders(string text)
        => PlaceholderPattern().Matches(text).Select(m => m.Groups[1].Value).Where(p => !Placeholders.Contains(p)).Distinct().ToList();

    public static string Render(string text, string fullName, string appName, IReadOnlyDictionary<string, string>? links = null)
        => PlaceholderPattern().Replace(text, m => m.Groups[1].Value switch
        {
            "fullName" => fullName,
            "appName" => appName,
            ConfirmLink or CancelLink => links?.GetValueOrDefault(m.Groups[1].Value) ?? string.Empty,
            _ => string.Empty
        });

    // Reminder notifications carry their signed links in the metadata (confirmUrl, cancelUrl); nothing else does.
    public static IReadOnlyDictionary<string, string>? LinksFromMetadata(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
            return null;

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(metadataJson);
            if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
                return null;

            var links = new Dictionary<string, string>(StringComparer.Ordinal);
            if (document.RootElement.TryGetProperty("confirmUrl", out var confirm) && confirm.ValueKind == System.Text.Json.JsonValueKind.String)
                links[ConfirmLink] = confirm.GetString()!;
            if (document.RootElement.TryGetProperty("cancelUrl", out var cancel) && cancel.ValueKind == System.Text.Json.JsonValueKind.String)
                links[CancelLink] = cancel.GetString()!;
            return links.Count == 0 ? null : links;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"\{\{\s*(\w+)\s*\}\}")]
    private static partial Regex PlaceholderPattern();
}

public static class NotificationTemplateResolver
{
    // The template for the exact type and language wins, then the same type in the other language, then the default text
    // for the channel in the user's language, then the default in the other language.
    public static async Task<NotificationTemplate?> ResolveAsync(
        CoreDbContext db,
        string notificationType,
        NotificationChannel channel,
        string locale,
        CancellationToken ct)
    {
        var candidates = await db.NotificationTemplates.AsNoTracking()
            .Where(t => t.IsActive && t.Channel == channel &&
                        (t.NotificationType == notificationType || t.NotificationType == NotificationTemplate.DefaultType))
            .ToListAsync(ct);

        return candidates
            .OrderBy(t => t.NotificationType == notificationType ? 0 : 1)
            .ThenBy(t => t.Locale == locale ? 0 : 1)
            .FirstOrDefault();
    }
}

// Generic, clinical-data-free default wording per channel and language; the platform owner edits it afterwards.
public static class NotificationTemplateSeeder
{
    public const string BookingReminderType = "BOOKING_REMINDER";

    private static readonly (string Type, NotificationChannel Channel, string Locale, string? Subject, string Body)[] Defaults =
    [
        (NotificationTemplate.DefaultType, NotificationChannel.Email, "ar", "إشعار جديد في {{appName}}", "مرحباً {{fullName}}، لديك إشعار جديد في {{appName}}. افتح التطبيق للاطلاع على التفاصيل."),
        (NotificationTemplate.DefaultType, NotificationChannel.Email, "en", "New notification in {{appName}}", "Hello {{fullName}}, you have a new notification in {{appName}}. Open the app to see the details."),
        (NotificationTemplate.DefaultType, NotificationChannel.Sms, "ar", null, "{{appName}}: لديك إشعار جديد. افتح التطبيق للاطلاع على التفاصيل."),
        (NotificationTemplate.DefaultType, NotificationChannel.Sms, "en", null, "{{appName}}: you have a new notification. Open the app to see the details."),
        (NotificationTemplate.DefaultType, NotificationChannel.WhatsApp, "ar", null, "مرحباً {{fullName}}، لديك إشعار جديد في {{appName}}. افتح التطبيق للاطلاع على التفاصيل."),
        (NotificationTemplate.DefaultType, NotificationChannel.WhatsApp, "en", null, "Hello {{fullName}}, you have a new notification in {{appName}}. Open the app to see the details."),
        // No clinic, doctor, specialty or time: only that an appointment is coming, and the two signed links.
        (BookingReminderType, NotificationChannel.Email, "ar", "تذكير بموعدك في {{appName}}", "مرحباً {{fullName}}، لديك موعد قادم في {{appName}}. لتأكيد الحضور: {{confirmLink}} - للإلغاء: {{cancelLink}} - أو افتح التطبيق للاطلاع على التفاصيل."),
        (BookingReminderType, NotificationChannel.Email, "en", "Appointment reminder from {{appName}}", "Hello {{fullName}}, you have an upcoming appointment in {{appName}}. Confirm: {{confirmLink}} - Cancel: {{cancelLink}} - or open the app to see the details.")
    ];

    public static async Task SeedAsync(CoreDbContext db, CancellationToken ct = default)
    {
        var seededTypes = Defaults.Select(d => d.Type).Distinct().ToList();
        var existing = await db.NotificationTemplates.AsNoTracking()
            .Where(t => seededTypes.Contains(t.NotificationType))
            .Select(t => new { t.NotificationType, t.Channel, t.Locale })
            .ToListAsync(ct);

        var added = false;
        foreach (var (type, channel, locale, subject, body) in Defaults)
        {
            if (existing.Any(e => e.NotificationType == type && e.Channel == channel && e.Locale == locale))
                continue;

            db.NotificationTemplates.Add(NotificationTemplate.Create(type, channel, locale, 1, subject, body, null));
            added = true;
        }

        if (!added)
            return;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another instance seeded the same defaults first (unique index); nothing is lost.
            db.ChangeTracker.Clear();
        }
    }
}
