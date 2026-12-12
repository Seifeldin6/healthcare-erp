using Erp.Modules.Inpatient.Entities;

namespace Erp.Modules.Inpatient.Services;

// Clinical relationship checks of the inpatient chart (Architecture 10.6), on top of the tenant guard. Doctors need an open
// Attending or Consulting care team row. Until ward shift assignments exist (owner note, rules.md INPATIENT CLINICAL
// DEFAULTS), every nurse of the tenant works on the chart of an open admission and reads it until the access window
// after discharge ends. Reception, TenantAdmin and SuperAdmin never reach the chart.
public static class InpatientCareAccess
{
    public static bool CanReadChart(Admission admission, InpatientAccessGuard guard, Guid userId, InpatientOptions options, DateTimeOffset now)
    {
        if (!WithinWindow(admission, options, now))
            return false;
        if (guard.IsDoctor)
            return admission.IsClinicianOnTeam(userId);
        return guard.IsNurse;
    }

    // Vitals and administrations: a doctor of the care team or a nurse of the tenant.
    public static bool CanRecordCare(Admission admission, InpatientAccessGuard guard, Guid userId)
        => guard.IsDoctor ? admission.IsClinicianOnTeam(userId) : guard.IsNurse;

    // Medication orders, discontinuation, alert acknowledgment and the scoring exclusion: a doctor of the care team.
    public static bool CanOrder(Admission admission, InpatientAccessGuard guard, Guid userId)
        => guard.IsDoctor && admission.IsClinicianOnTeam(userId);

    private static bool WithinWindow(Admission admission, InpatientOptions options, DateTimeOffset now)
    {
        if (admission.IsOpen)
            return true;
        var closedAt = admission.DischargedAtUtc ?? admission.CancelledAtUtc;
        return closedAt is { } at && now - at <= TimeSpan.FromDays(options.ChartAccessDaysAfterDischarge);
    }
}
