namespace Erp.SharedKernel.Constants;

public static class ModuleNames
{
    public const string Core = "Core";
    public const string Consultations = "Consultations";
    public const string HospitalBookings = "HospitalBookings";
    public const string Inpatient = "Inpatient";

    // Sellable but not built yet (Accounting has its foundation built, gated by HospitalBookings); prices and payments
    // may be recorded ahead of the module.
    public const string Surgery = "Surgery";
    public const string Pharmacy = "Pharmacy";
    public const string Accounting = "Accounting";
    public const string HR = "HR";
    public const string Laboratory = "Laboratory";
}
