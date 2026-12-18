namespace Erp.SharedKernel.Constants;

// Authorization policy names, registered in Erp.Api and referenced by every module's endpoints.
public static class Policies
{
    public const string PatientOnly = "PatientOnly";
    public const string PharmacistOnly = "PharmacistOnly";
    public const string ClinicalStaff = "ClinicalStaff";
    public const string ConsultantStaff = "ConsultantStaff";
    public const string SuperAdmin = "SuperAdmin";
    public const string TenantAdmin = "TenantAdmin";
    public const string HospitalAdmin = "HospitalAdmin";
    public const string HospitalStaffRead = "HospitalStaffRead";
    public const string HospitalBookingRead = "HospitalBookingRead";
    public const string HospitalAnalyticsRead = "HospitalAnalyticsRead";
    public const string HospitalClinicalRead = "HospitalClinicalRead";
    public const string HospitalVisitPrint = "HospitalVisitPrint";
    public const string PatientSummaryRead = "PatientSummaryRead";
    public const string HospitalFrontDeskWrite = "HospitalFrontDeskWrite";
    public const string HospitalBookingCancel = "HospitalBookingCancel";
    public const string HospitalSlotWrite = "HospitalSlotWrite";
    public const string HospitalClinicalWrite = "HospitalClinicalWrite";
    public const string HospitalSyncRead = "HospitalSyncRead";
    public const string HospitalTicketRead = "HospitalTicketRead";
    public const string HospitalReceiptRead = "HospitalReceiptRead";
    public const string TenantRefundApprove = "TenantRefundApprove";
    public const string RefundCodeIssuer = "RefundCodeIssuer";
    public const string PatientConsentDesk = "PatientConsentDesk";
    public const string HospitalCareTeamWrite = "HospitalCareTeamWrite";
    public const string ReportsRead = "ReportsRead";

    // Every staff role of a tenant (TenantAdmin, Reception, Doctor, Nurse); never SuperAdmin or patients.
    public const string TenantStaff = "TenantStaff";

    // Cash drawer shifts and closing reports: the front desk, and SuperAdmin read-only (no patient data in them).
    public const string CashDrawerRead = "CashDrawerRead";

    // Running bills and patient charge lists: the front desk and the TenantAdmin of the tenant; never SuperAdmin.
    public const string BillingDeskRead = "BillingDeskRead";

    // Inpatient (task 17): requests come from a Doctor, Reception or the TenantAdmin (the clinical reason only from a
    // doctor); Reception, Doctor, Nurse and TenantAdmin admit, transfer and discharge; bed status (cleaning, out of
    // service) is changed by Reception, Nurse and the TenantAdmin. Never SuperAdmin.
    public const string InpatientAdmissionRequestWrite = "InpatientAdmissionRequestWrite";
    public const string InpatientAdmissionWrite = "InpatientAdmissionWrite";
    public const string InpatientBedStatusWrite = "InpatientBedStatusWrite";
}
