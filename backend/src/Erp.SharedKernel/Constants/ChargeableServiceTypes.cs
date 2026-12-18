namespace Erp.SharedKernel.Constants;

public static class ChargeableServiceTypes
{
    public const string OutpatientExamination = "OutpatientExamination";
    public const string InpatientAdmissionFee = "InpatientAdmissionFee";
    public const string InpatientStay = "InpatientStay";
    public const string InpatientProcedure = "InpatientProcedure";
    public const string InpatientMedication = "InpatientMedication";
    public const string Consumable = "Consumable";

    public static readonly IReadOnlyList<string> All =
    [
        OutpatientExamination, InpatientAdmissionFee, InpatientStay, InpatientProcedure, InpatientMedication, Consumable
    ];

    // Procedure and medication names are clinical information; front desk and admin views show them only as subtotals.
    public static bool IsClinicallyNamed(string serviceType)
        => serviceType is InpatientProcedure or InpatientMedication;
}
