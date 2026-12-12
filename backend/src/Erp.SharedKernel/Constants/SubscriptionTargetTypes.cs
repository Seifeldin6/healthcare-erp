namespace Erp.SharedKernel.Constants;

// targetType values in subscription notification metadata, shared by the publishing modules and Core's notifications.
// Consultants have no subscription (their account status travels in ConsultantStatusChangedIntegrationEvent).
public static class SubscriptionTargetTypes
{
    public const string Tenant = "Tenant";
}
