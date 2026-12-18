namespace Erp.Modules.Inpatient.Entities;

public enum WardType
{
    General,
    Surgical,
    Medical,
    Pediatric,
    Maternity,
    IntensiveCare,
    Isolation,
    Emergency,
    Other
}

public enum GenderPolicy
{
    Mixed,
    Male,
    Female
}

public enum BedStatus
{
    Available,
    Reserved,
    Occupied,
    Cleaning,
    OutOfService
}

public enum AdmissionSourceType
{
    OutpatientBooking,
    Direct
}

// Recorded by staff. Elective is a planned admission; Emergency is any unplanned one (urgent included). Only an elective
// admission can need a deposit, and only when the tenant turned that rule on.
public enum AdmissionType
{
    Elective,
    Emergency
}

public enum AdmissionRequestStatus
{
    Pending,
    BedReserved,
    Admitted,
    Cancelled,
    Expired
}

public enum AdmissionStatus
{
    Admitted,
    DischargeOrdered,
    Discharged,
    Cancelled
}

public enum DischargeType
{
    Routine,
    TransferToOtherFacility,
    AgainstMedicalAdvice,
    Death
}

public enum CareTeamRole
{
    Attending,
    Consulting,
    PrimaryNurse
}

public enum BedStayEndReason
{
    Transfer,
    Discharge,
    Cancelled
}

public enum DepositMethod
{
    Cash,
    Card,
    POS,
    BankTransfer
}

public enum AdmissionHistoryAction
{
    Admitted,
    Transferred,
    AttendingChanged,
    CareTeamChanged,
    DischargeOrdered,
    DischargeWithdrawn,
    DischargeSummaryUpdated,
    Discharged,
    Cancelled
}
