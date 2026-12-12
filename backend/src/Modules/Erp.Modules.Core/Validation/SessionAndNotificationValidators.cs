using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Notifications;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

public sealed class SelectBranchRequestValidator : AbstractValidator<AuthEndpoints.SelectBranchRequest>
{
    public SelectBranchRequestValidator()
    {
        RuleFor(r => r.BranchId).NotEmpty().WithMessage("Branch is required.");
    }
}

public sealed class RegisterDeviceRequestValidator : AbstractValidator<DeviceEndpoints.RegisterDeviceRequest>
{
    public RegisterDeviceRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Device name", 120);
        RuleFor(r => r.BranchId).NotEmpty().WithMessage("Branch is required.");
        RuleFor(r => r.Kind).IsInEnum().WithMessage("Device kind must be Workstation or QueueDisplay.");
    }
}

public sealed class UpdateDeviceRequestValidator : AbstractValidator<DeviceEndpoints.UpdateDeviceRequest>
{
    public UpdateDeviceRequestValidator()
    {
        RuleFor(r => r.Name).OptionalText("Device name", 120);
        RuleFor(r => r)
            .Must(r => !string.IsNullOrWhiteSpace(r.Name) || r.BranchId.HasValue)
            .WithMessage("Send a new name, a new branch, or both.")
            .OverridePropertyName("Name");
        RuleFor(r => r.BranchId!.Value).NotEmpty().When(r => r.BranchId.HasValue).WithMessage("Branch is not valid.");
    }
}

public sealed class RevokeDeviceRequestValidator : AbstractValidator<DeviceEndpoints.RevokeDeviceRequest>
{
    public RevokeDeviceRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to revoke a device.");
    }
}

public sealed class RegisterPushTokenRequestValidator : AbstractValidator<NotificationChannelEndpoints.RegisterPushTokenRequest>
{
    public RegisterPushTokenRequestValidator()
    {
        RuleFor(r => r.Platform).IsInEnum().WithMessage("Platform must be Android, iOS or Web.");
        RuleFor(r => r.Token).RequiredText("Push token", 1024);
        RuleFor(r => r.AppVersion).OptionalText("App version", 32);
    }
}

public sealed class UpdatePreferencesRequestValidator : AbstractValidator<NotificationChannelEndpoints.UpdatePreferencesRequest>
{
    public UpdatePreferencesRequestValidator()
    {
        RuleFor(r => r.PreferredLocale)
            .Must(l => string.IsNullOrWhiteSpace(l) || NotificationTemplateRules.IsLocale(l.Trim().ToLowerInvariant()))
            .WithMessage("Preferred locale must be ar or en.");
        RuleFor(r => r.Preferences)
            .Must(p => p is null || p.Count <= 100).WithMessage("At most 100 preferences per request.");
        RuleForEach(r => r.Preferences).ChildRules(item =>
        {
            item.RuleFor(i => i.Category)
                .Must(c => NotificationCategories.All.Contains(c)).WithMessage("Category is not a notification category.");
            item.RuleFor(i => i.Channel)
                .Must(c => NotificationChannelRegistry.ExternalChannels.Contains(c)).WithMessage("Channel must be Push, Sms, Email or WhatsApp.");
            // Security and payment problems always keep push and email on; only the paid text channels are optional there.
            // Clinical alerts never use email, so only their push is locked on.
            item.RuleFor(i => i.Enabled)
                .Must(enabled => enabled).When(i => NotificationCategories.IsMandatory(i.Category) &&
                    (i.Channel == NotificationChannel.Push || (i.Channel == NotificationChannel.Email && i.Category != NotificationCategories.ClinicalAlerts)))
                .WithMessage("This category is mandatory: push and email cannot be switched off.");
        }).When(r => r.Preferences is not null);
    }
}

public sealed class CreateTemplateRequestValidator : AbstractValidator<NotificationChannelEndpoints.CreateTemplateRequest>
{
    public CreateTemplateRequestValidator()
    {
        RuleFor(r => r.NotificationType)
            .Must(t => !string.IsNullOrWhiteSpace(t) && (t.Trim().ToUpperInvariant() == NotificationTemplate.DefaultType ||
                                                          NotificationTypeCatalog.Known.Any(k => k.Type == t.Trim().ToUpperInvariant())))
            .WithMessage("Notification type must be DEFAULT or a known notification type.");
        RuleFor(r => r.Channel)
            .Must(c => NotificationTemplateRules.TemplateChannels.Contains(c)).WithMessage("Templates exist for Email, Sms and WhatsApp only.");
        RuleFor(r => r.Locale).Must(NotificationTemplateRules.IsLocale).WithMessage("Locale must be ar or en.");
        RuleFor(r => r.Subject).OptionalText("Subject", 200);
        RuleFor(r => r.Subject)
            .Must(s => !string.IsNullOrWhiteSpace(s)).When(r => r.Channel == NotificationChannel.Email).WithMessage("An email template needs a subject.");
        RuleFor(r => r.Subject)
            .Must(s => string.IsNullOrWhiteSpace(s)).When(r => r.Channel != NotificationChannel.Email).WithMessage("Only email templates have a subject.");
        RuleFor(r => r.Body).TemplateBody();
        RuleFor(r => r.Subject!).TemplatePlaceholders("Subject").When(r => !string.IsNullOrWhiteSpace(r.Subject));
    }
}

public sealed class UpdateTemplateRequestValidator : AbstractValidator<NotificationChannelEndpoints.UpdateTemplateRequest>
{
    public UpdateTemplateRequestValidator()
    {
        RuleFor(r => r.Subject).OptionalText("Subject", 200);
        RuleFor(r => r.Body).TemplateBody();
        RuleFor(r => r.Subject!).TemplatePlaceholders("Subject").When(r => !string.IsNullOrWhiteSpace(r.Subject));
    }
}

internal static class TemplateRules
{
    public static IRuleBuilderOptions<T, string> TemplateBody<T>(this IRuleBuilder<T, string> rule)
        => rule
            .RequiredText("Body", 2000)
            .TemplatePlaceholders("Body");

    public static IRuleBuilderOptions<T, string> TemplatePlaceholders<T>(this IRuleBuilder<T, string> rule, string label)
        => rule.Must(text => string.IsNullOrEmpty(text) || NotificationTemplateRules.UnknownPlaceholders(text).Count == 0)
            .WithMessage($"{label} may only use the placeholders {{{{fullName}}}} and {{{{appName}}}}; templates never carry clinical data.");
}
