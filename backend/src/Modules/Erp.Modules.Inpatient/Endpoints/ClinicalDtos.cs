using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;

namespace Erp.Modules.Inpatient.Endpoints;

public sealed record RecordVitalsRequest(
    int? RespirationRate,
    int? SpO2,
    SpO2Scale? SpO2Scale,
    bool? OnOxygen,
    decimal? OxygenFlowLitresPerMinute,
    string? OxygenDevice,
    int? SystolicPressure,
    int? DiastolicPressure,
    int? Pulse,
    Consciousness? Consciousness,
    decimal? TemperatureCelsius,
    int? PainScore,
    decimal? BloodGlucose,
    decimal? WeightKg,
    DateTimeOffset? TakenAtUtc,
    DateTimeOffset? RecordedOnDeviceAtUtc,
    Guid? CorrectsRecordId,
    ClinicalCorrectionKind? CorrectionKind,
    string? CorrectionReason,
    Guid? Id = null);

public sealed record VitalSignsResponse(
    Guid Id,
    Guid AdmissionId,
    int? RespirationRate,
    int? SpO2,
    string SpO2Scale,
    bool? OnOxygen,
    decimal? OxygenFlowLitresPerMinute,
    string? OxygenDevice,
    int? SystolicPressure,
    int? DiastolicPressure,
    int? Pulse,
    string? Consciousness,
    decimal? TemperatureCelsius,
    int? PainScore,
    decimal? BloodGlucose,
    decimal? WeightKg,
    DateTimeOffset TakenAtUtc,
    int? EarlyWarningScore,
    string? EarlyWarningBand,
    bool? AnySingleParameterThree,
    string? ScoringScheme,
    string? PolicyVersion,
    bool EarlyWarningPolicyReviewed,
    string? NotScoredReason,
    DateTimeOffset? NextObservationDueAtUtc,
    Guid? AlertId,
    Guid AuthorUserId,
    string AuthorRole,
    DateTimeOffset? RecordedOnDeviceAtUtc,
    DateTimeOffset CreatedAtUtc,
    Guid? CorrectsRecordId,
    string? CorrectionKind,
    string? CorrectionReason,
    bool Superseded);

public sealed record EarlyWarningAlertResponse(
    Guid Id,
    Guid AdmissionId,
    Guid WardId,
    Guid VitalSignsRecordId,
    string Band,
    int Score,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? AcknowledgedAtUtc,
    Guid? AcknowledgedByUserId,
    string? ResponseNote);

public sealed record AcknowledgeAlertRequest(string? ResponseNote);

public sealed record EarlyWarningExclusionRequest(string? Reason);

public sealed record CreateMedicationOrderRequest(
    string DrugName,
    string? DrugCatalogCode,
    decimal DoseAmount,
    string DoseUnit,
    MedicationRoute Route,
    MedicationScheduleType ScheduleType,
    IReadOnlyList<string>? TimesOfDay,
    int? IntervalHours,
    int? PrnMinIntervalMinutes,
    int? PrnMaxDosesPer24Hours,
    DateTimeOffset? StartAtUtc,
    DateTimeOffset? EndAtUtc,
    string? Instructions,
    bool IsHighAlert,
    bool IsTimeCritical,
    string? PriceListCode,
    Guid? ReplacesOrderId,
    Guid? Id = null);

public sealed record DiscontinueOrderRequest(string Reason);

public sealed record MedicationOrderResponse(
    Guid Id,
    Guid AdmissionId,
    string DrugName,
    string? DrugCatalogCode,
    decimal DoseAmount,
    string DoseUnit,
    string Route,
    string ScheduleType,
    IReadOnlyList<string> TimesOfDay,
    int? IntervalHours,
    int? PrnMinIntervalMinutes,
    int? PrnMaxDosesPer24Hours,
    DateTimeOffset StartAtUtc,
    DateTimeOffset? EndAtUtc,
    string? Instructions,
    bool IsHighAlert,
    bool IsTimeCritical,
    string? PriceListCode,
    Guid? ReplacesOrderId,
    Guid OrderedByUserId,
    string Status,
    DateTimeOffset? DiscontinuedAtUtc,
    string? DiscontinueReason,
    DateTimeOffset CreatedAtUtc);

public sealed record RecordAdministrationRequest(
    Guid MedicationOrderId,
    DateTimeOffset? ScheduledForUtc,
    AdministrationOutcome Outcome,
    string? OutcomeReason,
    decimal? AmountGiven,
    string? Unit,
    MedicationRoute? Route,
    string? Site,
    DateTimeOffset? AdministeredAtUtc,
    bool PatientIdScanned,
    bool MedicationScanned,
    Guid? WitnessUserId,
    bool RecordedOffline,
    bool AcknowledgeDuplicate,
    string? DuplicateReason,
    Guid? CorrectsRecordId,
    ClinicalCorrectionKind? CorrectionKind,
    string? CorrectionReason,
    Guid? Id = null);

public sealed record MedicationAdministrationResponse(
    Guid Id,
    Guid AdmissionId,
    Guid MedicationOrderId,
    Guid? DoseId,
    DateTimeOffset? ScheduledForUtc,
    string Outcome,
    string? OutcomeReason,
    decimal? AmountGiven,
    string? Unit,
    string? Route,
    string? Site,
    DateTimeOffset AdministeredAtUtc,
    bool PatientIdScanned,
    bool MedicationScanned,
    Guid? WitnessUserId,
    bool RecordedOffline,
    bool PossibleDuplicate,
    bool DuplicateAcknowledged,
    string? DuplicateReason,
    Guid AuthorUserId,
    string AuthorRole,
    DateTimeOffset CreatedAtUtc,
    Guid? CorrectsRecordId,
    string? CorrectionKind,
    string? CorrectionReason,
    bool Superseded,
    Guid? SafetyFlagId);

public sealed record MedicationDoseResponse(
    Guid DoseId,
    Guid MedicationOrderId,
    string DrugName,
    decimal DoseAmount,
    string DoseUnit,
    string Route,
    bool IsHighAlert,
    bool IsTimeCritical,
    DateTimeOffset ScheduledForUtc,
    string Status,
    Guid? AdministrationId);

public sealed record MedicationScheduleResponse(
    Guid AdmissionId,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    IReadOnlyList<MedicationDoseResponse> Doses,
    IReadOnlyList<MedicationOrderResponse> PrnOrders);

public sealed record ReviewSafetyFlagRequest(string Outcome);

public sealed record MedicationSafetyFlagResponse(
    Guid Id,
    Guid AdmissionId,
    Guid MedicationOrderId,
    Guid AdministrationId,
    string Kind,
    DateTimeOffset RaisedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    Guid? ReviewedByUserId,
    string? ReviewOutcome);

internal static class ClinicalViews
{
    public static VitalSignsResponse ToResponse(VitalSignsRecord v, bool superseded, Guid? alertId, EarlyWarningResult? result)
        => new(v.Id, v.AdmissionId, v.RespirationRate, v.SpO2, v.SpO2Scale.ToString(), v.OnOxygen, v.OxygenFlowLitresPerMinute, v.OxygenDevice,
            v.SystolicPressure, v.DiastolicPressure, v.Pulse, v.Consciousness?.ToString(), v.TemperatureCelsius, v.PainScore, v.BloodGlucose, v.WeightKg,
            v.TakenAtUtc, v.EarlyWarningScore, v.EarlyWarningBand?.ToString(), v.AnySingleParameterThree, v.ScoringScheme, v.PolicyVersion,
            EarlyWarningScoring.DefaultPolicyReviewed, v.NotScoredReason,
            (result ?? (v.EarlyWarningBand is not null ? EarlyWarningScoring.Score(v.Values) : null)) is { } r ? v.TakenAtUtc.AddMinutes(r.NextObservationMinutes) : null,
            alertId, v.AuthorUserId, v.AuthorRole, v.RecordedOnDeviceAtUtc, v.CreatedAt, v.CorrectsRecordId, v.CorrectionKind?.ToString(), v.CorrectionReason, superseded);

    public static EarlyWarningAlertResponse ToResponse(EarlyWarningAlert a)
        => new(a.Id, a.AdmissionId, a.WardId, a.VitalSignsRecordId, a.Band.ToString(), a.Score, a.OpenedAtUtc, a.AcknowledgedAtUtc, a.AcknowledgedByUserId, a.ResponseNote);

    public static MedicationOrderResponse ToResponse(MedicationOrder o)
        => new(o.Id, o.AdmissionId, o.DrugName, o.DrugCatalogCode, o.DoseAmount, o.DoseUnit, o.Route.ToString(), o.ScheduleType.ToString(),
            o.TimesOfDay.Select(t => t.ToString("HH:mm")).ToList(), o.IntervalHours, o.PrnMinIntervalMinutes, o.PrnMaxDosesPer24Hours, o.StartAtUtc,
            o.EndAtUtc, o.Instructions, o.IsHighAlert, o.IsTimeCritical, o.PriceListCode, o.ReplacesOrderId, o.OrderedByUserId, o.Status.ToString(),
            o.DiscontinuedAtUtc, o.DiscontinueReason, o.CreatedAt);

    public static MedicationAdministrationResponse ToResponse(MedicationAdministration a, bool superseded, Guid? flagId)
        => new(a.Id, a.AdmissionId, a.MedicationOrderId, a.DoseId, a.ScheduledForUtc, a.Outcome.ToString(), a.OutcomeReason, a.AmountGiven, a.Unit,
            a.Route?.ToString(), a.Site, a.AdministeredAtUtc, a.PatientIdScanned, a.MedicationScanned, a.WitnessUserId, a.RecordedOffline,
            a.PossibleDuplicate, a.DuplicateAcknowledged, a.DuplicateReason, a.AuthorUserId, a.AuthorRole, a.CreatedAt, a.CorrectsRecordId,
            a.CorrectionKind?.ToString(), a.CorrectionReason, superseded, flagId);

    public static MedicationSafetyFlagResponse ToResponse(MedicationSafetyFlag f)
        => new(f.Id, f.AdmissionId, f.MedicationOrderId, f.AdministrationId, f.Kind, f.RaisedAtUtc, f.ReviewedAtUtc, f.ReviewedByUserId, f.ReviewOutcome);
}
