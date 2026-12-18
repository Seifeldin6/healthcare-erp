using System.Security.Cryptography;
using Erp.Modules.Consultations.Adapters.Video;
using Erp.Modules.Core.Media.Storage;
using Erp.Modules.Core.Services.Notifications;
using Erp.Modules.Core.Services.Payouts;
using Erp.Modules.Core.Services.Security;
using Erp.SharedKernel.Configuration;
using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Options;

namespace Erp.Api.Services;

public static class StartupSecrets
{
    public const int MinimumJwtKeyLength = 32;

    // The key that used to be committed in appsettings.json and docker-compose.yml; it must never sign tokens again.
    public const string RetiredSampleJwtKey = "healthcare-erp-super-secret-jwt-key-2026!";

    // Outside Development a missing, short or retired key stops startup. In Development a missing key is replaced by a
    // random per-process key, so tokens stop working after a restart but nothing secret has to be committed.
    public static string ResolveJwtKey(IConfiguration configuration, bool isDevelopment)
    {
        var key = configuration["Jwt:Key"];

        if (string.IsNullOrWhiteSpace(key))
        {
            if (!isDevelopment)
                throw new InvalidOperationException("Jwt:Key is required outside Development. Set it through the Jwt__Key environment variable or user-secrets.");

            key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            configuration["Jwt:Key"] = key;
            return key;
        }

        if (key.Length < MinimumJwtKeyLength)
            throw new InvalidOperationException($"Jwt:Key must be at least {MinimumJwtKeyLength} characters long.");

        if (!isDevelopment && string.Equals(key, RetiredSampleJwtKey, StringComparison.Ordinal))
            throw new InvalidOperationException("Jwt:Key is the retired sample value. Generate a new random key.");

        return key;
    }

    // Video tokens are real Jitsi JWTs: the selected mode (self-hosted Jitsi or JaaS) must have a valid signing key, and
    // outside Development a missing or short key, or public meet.jit.si, stops startup. In Development a missing
    // Jitsi:AppSecret is replaced by a random per-process secret.
    public static void ValidateVideoConfiguration(IConfiguration configuration, bool isDevelopment)
        => VideoConfiguration.Validate(configuration, isDevelopment);

    // Outside Development files go to S3-compatible storage with a real secret; the local disk adapter is refused.
    public static void ValidateFileStorage(IConfiguration configuration, bool isDevelopment)
        => MediaStorageRegistration.Validate(configuration, isDevelopment);

    public const int MinimumSuperAdminPasswordLength = 12;

    private static readonly HashSet<string> SampleSuperAdminPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password123!", "Password1234", "Admin123!", "Admin@12345", "SuperAdmin123!", "ChangeMe123!", "P@ssw0rd1234", "Qwerty123456"
    };

    // Outside Development the bootstrap SuperAdmin password (SUPERADMIN_PASSWORD) must be long, mixed and not a sample value.
    public static void ValidateSuperAdminPassword(string? email, string? password, bool isDevelopment)
    {
        if (isDevelopment || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        if (password.Length < MinimumSuperAdminPasswordLength ||
            !password.Any(char.IsLetter) ||
            !password.Any(char.IsDigit) ||
            SampleSuperAdminPasswords.Contains(password))
        {
            throw new InvalidOperationException(
                $"SUPERADMIN_PASSWORD must be at least {MinimumSuperAdminPasswordLength} characters, contain letters and digits, and not be a sample value.");
        }
    }

    // Each notification channel is a real provider or explicitly Disabled; the development adapters are refused outside
    // Development, and a real provider with missing settings stops startup.
    public static void ValidateNotificationChannels(IConfiguration configuration, bool isDevelopment, ILogger logger)
        => NotificationChannelRegistry.Validate(configuration, isDevelopment, logger);

    public static void ApplyDatabasePassword(IConfiguration configuration)
        => DatabaseConnection.ApplyPassword(configuration);

    // Payout account details are encrypted at rest: outside Development Encryption:FieldKey must be a random base64 32-byte
    // key (Development without one gets a random per-process key).
    public static void ResolveFieldEncryptionKey(IConfiguration configuration, bool isDevelopment)
        => FieldEncryptor.ResolveKey(configuration, isDevelopment);

    // National IDs and passport numbers are searched through a keyed hash: outside Development Encryption:LookupHashKey must
    // be a random base64 32-byte key different from the field encryption key (Development without one gets a random
    // per-process key).
    public static void ResolveLookupHashKey(IConfiguration configuration, bool isDevelopment)
        => LookupHasher.ResolveKey(configuration, isDevelopment);

    // The payout schedule must be valid, and enabling payouts without a registered payout provider stops startup: the
    // payout job never pretends to pay (only Development and tests register the mock adapter).
    public static void ValidatePayouts(IServiceProvider services, bool isDevelopment)
    {
        var options = services.GetRequiredService<IOptions<PayoutOptions>>().Value;
        options.Validate();
        if (options.IsEnabled(isDevelopment) && !services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(IPayoutGateway)))
            throw new InvalidOperationException("Payouts:Enabled is true but no payout provider (IPayoutGateway) is registered. Register a real adapter or leave payouts disabled.");
    }
}
