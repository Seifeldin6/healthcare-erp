using System.Text.Json;
using FluentValidation;

namespace Erp.SharedKernel.Validation;

public static class CommonRules
{
    public const int MaxEmailLength = 320;
    public const int MaxPhoneLength = 32;
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;
    public const int MaxNameLength = 256;
    public const int MaxReasonLength = 1000;

    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule)
        => rule
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Email is required.")
            .MaximumLength(MaxEmailLength).WithMessage($"Email must be at most {MaxEmailLength} characters.")
            .EmailAddress().WithMessage("Email address is not valid.");

    public static IRuleBuilderOptions<T, string> ValidPhone<T>(this IRuleBuilder<T, string> rule)
        => rule
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Phone number is required.")
            .Matches(@"^\s*\+?[0-9]{7,15}\s*$").WithMessage("Phone number must contain 7 to 15 digits, optionally starting with +.");

    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule)
        => rule
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Password is required.")
            .Length(MinPasswordLength, MaxPasswordLength).WithMessage($"Password must be {MinPasswordLength} to {MaxPasswordLength} characters.")
            .Must(v => v is not null && v.Any(char.IsLetter) && v.Any(char.IsDigit)).WithMessage("Password must contain at least one letter and one digit.");

    public static IRuleBuilderOptions<T, string> RequiredText<T>(this IRuleBuilder<T, string> rule, string label, int maxLength = MaxNameLength)
        => rule
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage($"{label} is required.")
            .MaximumLength(maxLength).WithMessage($"{label} must be at most {maxLength} characters.");

    public static IRuleBuilderOptions<T, string?> OptionalText<T>(this IRuleBuilder<T, string?> rule, string label, int maxLength)
        => rule.MaximumLength(maxLength).WithMessage($"{label} must be at most {maxLength} characters.");

    // Audited administrative actions need a reason; the shared error code keeps the existing contract.
    public static IRuleBuilderOptions<T, string> RequiredReason<T>(this IRuleBuilder<T, string> rule, string message)
        => rule
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(message)
            .MaximumLength(MaxReasonLength).WithMessage($"Reason must be at most {MaxReasonLength} characters.");

    public static IRuleBuilderOptions<T, string?> OptionalReason<T>(this IRuleBuilder<T, string?> rule)
        => rule.MaximumLength(MaxReasonLength).WithMessage($"Reason must be at most {MaxReasonLength} characters.");

    public static bool IsJsonOrEmpty(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        try
        {
            using var _ = JsonDocument.Parse(value);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
