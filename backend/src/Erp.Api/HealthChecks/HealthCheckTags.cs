namespace Erp.Api.HealthChecks;

public static class HealthCheckTags
{
    // /health: the process can serve (database reachable).
    public const string Live = "live";

    // /health/ready: every dependency the instance needs to take traffic.
    public const string Ready = "ready";
}
