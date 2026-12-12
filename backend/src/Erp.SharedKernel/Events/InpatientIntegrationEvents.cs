using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// Inpatient lifecycle events (task 17). Only Inpatient knows care teams and ward shifts, so each event names the staff
// who are told (RecipientUserIds); Core adds the tenant's Reception and TenantAdmin users where the type says so and
// the patient's own account for a discharge. None of them carries clinical content (no diagnosis, reason or summary).

public sealed record AdmissionRequestedIntegrationEvent(
    Guid AdmissionRequestId,
    Guid TenantId,
    Guid BranchId,
    Guid PatientId,
    string AdmissionType,
    IReadOnlyList<Guid> RecipientUserIds,
    DateTimeOffset RequestedAtUtc) : IntegrationEvent;

// Also opens the patient's file at the tenant (Core), as the first chargeable service does.
public sealed record PatientAdmittedIntegrationEvent(
    Guid AdmissionId,
    string AdmissionNumber,
    Guid TenantId,
    Guid BranchId,
    Guid PatientId,
    Guid WardId,
    Guid AttendingDoctorUserId,
    Guid AdmittedByUserId,
    IReadOnlyList<Guid> RecipientUserIds,
    DateTimeOffset AdmittedAtUtc) : IntegrationEvent;

// Core tells the tenant's Reception users that a discharge was ordered, so the desk prepares the bill and the bed.
public sealed record DischargeOrderedIntegrationEvent(
    Guid AdmissionId,
    string AdmissionNumber,
    Guid TenantId,
    Guid BranchId,
    DateTimeOffset OrderedAtUtc) : IntegrationEvent;

// NotifyPatient is false for a Death discharge: the hospital informs the family in person, and no app is told.
// SummaryPending is true when the patient left without a discharge order (against medical advice recorded by a nurse, or
// a death recorded directly), so the attending doctor is reminded to complete the summary.
public sealed record InpatientDischargedIntegrationEvent(
    Guid AdmissionId,
    string AdmissionNumber,
    Guid TenantId,
    Guid BranchId,
    Guid PatientId,
    string DischargeType,
    bool NotifyPatient,
    bool SummaryPending,
    Guid AttendingDoctorUserId,
    IReadOnlyList<Guid> RecipientUserIds,
    DateTimeOffset DischargedAtUtc) : IntegrationEvent;

// Desk deposits and their refunds, stored by the Accounting foundation in patient_account_entries (the running bill).
// The deposit or refund id is the entry id, so a redelivery adds nothing.
public sealed record PatientDepositRecordedIntegrationEvent(
    Guid DepositId,
    Guid TenantId,
    Guid BranchId,
    Guid PatientId,
    Guid AdmissionId,
    decimal Amount,
    string Currency,
    string Method,
    string ReceiptNumber,
    Guid ReceivedByUserId,
    DateTimeOffset ReceivedAtUtc) : IntegrationEvent;

public sealed record PatientDepositRefundedIntegrationEvent(
    Guid RefundId,
    Guid TenantId,
    Guid BranchId,
    Guid PatientId,
    Guid AdmissionId,
    decimal Amount,
    string Currency,
    string Method,
    Guid RefundedByUserId,
    DateTimeOffset RefundedAtUtc) : IntegrationEvent;

// Clinical alerts (task 18, notification category ClinicalAlerts: in-app and push only). They carry ids, the ward and the
// band name only: never a score value, a drug, a vital sign or a note.
public sealed record EarlyWarningEscalatedIntegrationEvent(
    Guid AlertId,
    Guid AdmissionId,
    string AdmissionNumber,
    Guid TenantId,
    Guid WardId,
    string Band,
    IReadOnlyList<Guid> RecipientUserIds,
    DateTimeOffset OpenedAtUtc) : IntegrationEvent;

// The receiving nurse is reminded to acknowledge a handover (category Inpatient).
public sealed record HandoverPendingIntegrationEvent(
    Guid HandoverSessionId,
    Guid TenantId,
    Guid WardId,
    Guid ReceivingNurseUserId,
    DateTimeOffset GivenAtUtc) : IntegrationEvent;

public sealed record MedicationDuplicateFlaggedIntegrationEvent(
    Guid FlagId,
    Guid AdmissionId,
    string AdmissionNumber,
    Guid TenantId,
    Guid WardId,
    IReadOnlyList<Guid> RecipientUserIds,
    DateTimeOffset RaisedAtUtc) : IntegrationEvent;
