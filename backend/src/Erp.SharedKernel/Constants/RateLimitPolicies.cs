namespace Erp.SharedKernel.Constants;

// Rate limiter policy names, registered in Erp.Api and referenced by module endpoints.
public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string PatientSearch = "patient-search";
    public const string BookingLinks = "booking-links";
    public const string QueueDisplay = "queue-display";
}
