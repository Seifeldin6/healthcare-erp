namespace Erp.SharedKernel.Constants;

// Actor recorded on history rows and events produced by background jobs (for example hold expiry).
public static class SystemActor
{
    public static readonly Guid UserId = Guid.Empty;
    public const string Role = "System";

    // Recorded when an authenticated caller carries no role claim (not expected for issued tokens).
    public const string UnknownRole = "Unknown";
}
