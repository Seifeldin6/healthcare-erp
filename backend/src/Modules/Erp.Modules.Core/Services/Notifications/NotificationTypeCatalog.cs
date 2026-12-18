using Erp.Modules.Core.Enums;

namespace Erp.Modules.Core.Services.Notifications;

public static class NotificationCategories
{
    public const string Security = "Security";
    public const string PaymentIssues = "PaymentIssues";
    public const string Payments = "Payments";
    public const string Bookings = "Bookings";
    public const string Consultations = "Consultations";
    public const string Inpatient = "Inpatient";
    public const string ClinicalAlerts = "ClinicalAlerts";
    public const string Subscription = "Subscription";
    public const string Legal = "Legal";
    public const string Account = "Account";
    public const string General = "General";

    // Security and payment problems, and clinical alerts for staff on duty, cannot be switched off by the user.
    public static readonly IReadOnlyList<string> All =
        [Security, PaymentIssues, Payments, Bookings, Consultations, Inpatient, ClinicalAlerts, Subscription, Legal, Account, General];

    public static bool IsMandatory(string category) => category is Security or PaymentIssues or ClinicalAlerts;
}

// Sensitive types (the existence of a booking or consultation says something about a person's care) never go out as
// SMS or WhatsApp; everything external carries only a generic template, never the in-app title or message.
public sealed record NotificationTypeInfo(string Type, string Category, bool Sensitive)
{
    public bool Mandatory => NotificationCategories.IsMandatory(Category);
}

// Per type: category, whether it is sensitive, and so which external channels it may use. Channel defaults per user live
// in NotificationPreferencePolicy.
public static class NotificationTypeCatalog
{
    private static readonly Dictionary<string, NotificationTypeInfo> Types = new[]
    {
        new NotificationTypeInfo("PAYMENT_REQUIRES_MANUAL_REVIEW", NotificationCategories.PaymentIssues, false),
        new NotificationTypeInfo("REFUND_STUCK", NotificationCategories.PaymentIssues, false),
        new NotificationTypeInfo("PAYOUT_FAILED", NotificationCategories.PaymentIssues, false),
        new NotificationTypeInfo("PAYOUT_ACCOUNT_CHANGED", NotificationCategories.Security, false),
        new NotificationTypeInfo(SessionSignedOutRemotely, NotificationCategories.Security, false),
        new NotificationTypeInfo("REFUND_PENDING", NotificationCategories.Payments, false),
        new NotificationTypeInfo("REFUND_APPROVED", NotificationCategories.Payments, false),
        new NotificationTypeInfo("PAYOUT_PAID", NotificationCategories.Payments, false),
        new NotificationTypeInfo("BOOKING_CONFIRMED", NotificationCategories.Bookings, true),
        new NotificationTypeInfo("BOOKING_RESCHEDULED", NotificationCategories.Bookings, true),
        new NotificationTypeInfo("BOOKINGS_SWAPPED", NotificationCategories.Bookings, true),
        new NotificationTypeInfo("BOOKING_CANCELLED", NotificationCategories.Bookings, true),
        new NotificationTypeInfo("BOOKING_NO_SHOW", NotificationCategories.Bookings, true),
        new NotificationTypeInfo(NotificationTemplateSeeder.BookingReminderType, NotificationCategories.Bookings, true),
        new NotificationTypeInfo("WAITLIST_SLOT_OFFERED", NotificationCategories.Bookings, true),
        new NotificationTypeInfo("FEEDBACK_REQUESTED", NotificationCategories.Bookings, true),
        new NotificationTypeInfo("SCHEDULE_BLOCK_CONFLICT", NotificationCategories.Bookings, true),
        new NotificationTypeInfo("CONSULTATION_REQUESTED", NotificationCategories.Consultations, true),
        new NotificationTypeInfo("CONSULTATION_ACCEPTED", NotificationCategories.Consultations, true),
        new NotificationTypeInfo("CONSULTATION_REJECTED", NotificationCategories.Consultations, true),
        new NotificationTypeInfo("CONSULTATION_CONFIRMED", NotificationCategories.Consultations, true),
        new NotificationTypeInfo("CONSULTATION_CANCELLED", NotificationCategories.Consultations, true),
        new NotificationTypeInfo("CONSULTATION_EXPIRED", NotificationCategories.Consultations, true),
        new NotificationTypeInfo("CONSULTATION_FEE_CHANGED", NotificationCategories.Consultations, true),
        new NotificationTypeInfo("ADMISSION_REQUESTED", NotificationCategories.Inpatient, true),
        new NotificationTypeInfo("PATIENT_ADMITTED", NotificationCategories.Inpatient, true),
        new NotificationTypeInfo("DISCHARGE_ORDERED", NotificationCategories.Inpatient, true),
        new NotificationTypeInfo("PATIENT_DISCHARGED", NotificationCategories.Inpatient, true),
        new NotificationTypeInfo("DISCHARGE_SUMMARY_PENDING", NotificationCategories.Inpatient, true),
        new NotificationTypeInfo("HANDOVER_PENDING_ACK", NotificationCategories.Inpatient, true),
        new NotificationTypeInfo("EWS_ESCALATION", NotificationCategories.ClinicalAlerts, true),
        new NotificationTypeInfo("MEDICATION_DUPLICATE_FLAGGED", NotificationCategories.ClinicalAlerts, true),
        new NotificationTypeInfo("SUBSCRIPTION_EXPIRED", NotificationCategories.Subscription, false),
        new NotificationTypeInfo("SUBSCRIPTION_UPDATED", NotificationCategories.Subscription, false),
        new NotificationTypeInfo("SUBSCRIPTION_RENEWAL_DUE", NotificationCategories.Subscription, false),
        new NotificationTypeInfo("CONSULTANT_STATUS_UPDATED", NotificationCategories.Account, false),
        // Names the hospital that saw the patient, so it never goes out as SMS or WhatsApp.
        new NotificationTypeInfo(HistoryAccessApprovalAvailable, NotificationCategories.Account, true),
        // Business data may sit behind the link, so it never goes out as SMS or WhatsApp; the email carries the generic text only.
        new NotificationTypeInfo("REPORT_READY", NotificationCategories.General, true),
        new NotificationTypeInfo(LegalDocumentUpdated, NotificationCategories.Legal, false)
    }.ToDictionary(t => t.Type, StringComparer.Ordinal);

    public const string LegalDocumentUpdated = "LEGAL_DOCUMENT_UPDATED";
    public const string SessionSignedOutRemotely = "SESSION_SIGNED_OUT_REMOTELY";
    public const string HistoryAccessApprovalAvailable = "HISTORY_ACCESS_APPROVAL_AVAILABLE";

    // A type that is not listed is treated as sensitive and general: push and email only, switchable by the user.
    public static NotificationTypeInfo Resolve(string type)
        => Types.GetValueOrDefault(type) ?? new NotificationTypeInfo(type, NotificationCategories.General, true);

    public static IReadOnlyCollection<NotificationTypeInfo> Known => Types.Values;

    // Clinical alerts are meant for staff on duty: in-app and push only, never email, SMS or WhatsApp.
    public static IReadOnlyList<NotificationChannel> AllowedExternalChannels(NotificationTypeInfo info)
        => info.Category == NotificationCategories.ClinicalAlerts
            ? [NotificationChannel.Push]
            : info.Sensitive
                ? [NotificationChannel.Push, NotificationChannel.Email]
                : [NotificationChannel.Push, NotificationChannel.Email, NotificationChannel.Sms, NotificationChannel.WhatsApp];

    // Without a stored choice, push and email are on and the paid text channels are opt-in.
    public static bool DefaultEnabled(NotificationChannel channel) => channel is NotificationChannel.Push or NotificationChannel.Email;
}
