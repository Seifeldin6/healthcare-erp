using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Inpatient.Entities;

public enum ClinicalCorrectionKind
{
    EnteredInError,
    Amended
}

public enum SpO2Scale
{
    Scale1,
    Scale2
}

public enum Consciousness
{
    Alert,
    NewConfusion,
    Voice,
    Pain,
    Unresponsive
}

public enum EarlyWarningBand
{
    Low,
    LowMedium,
    Medium,
    High
}

public enum MedicationRoute
{
    Oral,
    Intravenous,
    Intramuscular,
    Subcutaneous,
    Topical,
    Inhaled,
    Rectal,
    Sublingual,
    Other
}

public enum MedicationScheduleType
{
    Scheduled,
    Prn,
    Once
}

public enum MedicationOrderStatus
{
    Active,
    Discontinued
}

public enum AdministrationOutcome
{
    Given,
    Held,
    Refused,
    NotAvailable
}

// The common shape of an append-only clinical record: a correction is a new record of the same kind naming the record it
// corrects; the database refuses UPDATE and DELETE on these tables.
public abstract class ClinicalRecord : BaseEntity
{
    public Guid TenantId { get; protected set; }
    public Guid AdmissionId { get; protected set; }
    public Guid PatientId { get; protected set; }
    public Guid AuthorUserId { get; protected set; }
    public string AuthorRole { get; protected set; } = string.Empty;
    public Guid? DeviceId { get; protected set; }
    public DateTimeOffset? RecordedOnDeviceAtUtc { get; protected set; }
    public Guid? CorrectsRecordId { get; protected set; }
    public ClinicalCorrectionKind? CorrectionKind { get; protected set; }
    public string? CorrectionReason { get; protected set; }

    protected void Stamp(Guid? id, Admission admission, Guid byUserId, string byRole, Guid? deviceId, DateTimeOffset? onDeviceAt, DateTimeOffset now)
    {
        Id = id ?? Guid.NewGuid();
        TenantId = admission.TenantId;
        AdmissionId = admission.Id;
        PatientId = admission.PatientId;
        AuthorUserId = byUserId;
        AuthorRole = byRole;
        DeviceId = deviceId;
        RecordedOnDeviceAtUtc = onDeviceAt?.ToUniversalTime();
        CreatedAt = now;
        UpdatedAt = now;
        CreatedBy = byUserId.ToString();
        UpdatedBy = byUserId.ToString();
    }

    protected void MarkCorrection(Guid? correctsRecordId, ClinicalCorrectionKind? kind, string? reason)
    {
        if (correctsRecordId is null)
            return;
        if (kind is null || string.IsNullOrWhiteSpace(reason))
            throw new DomainException("VALIDATION_ERROR", "A correction needs correctionKind and correctionReason.", 400);
        CorrectsRecordId = correctsRecordId;
        CorrectionKind = kind;
        CorrectionReason = reason.Trim();
    }

    public bool IsEnteredInError => CorrectionKind == ClinicalCorrectionKind.EnteredInError;
}

public sealed record VitalSignsValues(
    int? RespirationRate,
    int? SpO2,
    SpO2Scale SpO2Scale,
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
    decimal? WeightKg);

// One set of observations. The server scores a complete set (all seven NEWS2 parameters) when the admission is scored;
// the stored score, band and policy version are authoritative over any value the device computed.
public class VitalSignsRecord : ClinicalRecord
{
    public int? RespirationRate { get; private set; }
    public int? SpO2 { get; private set; }
    public SpO2Scale SpO2Scale { get; private set; }
    public bool? OnOxygen { get; private set; }
    public decimal? OxygenFlowLitresPerMinute { get; private set; }
    public string? OxygenDevice { get; private set; }
    public int? SystolicPressure { get; private set; }
    public int? DiastolicPressure { get; private set; }
    public int? Pulse { get; private set; }
    public Consciousness? Consciousness { get; private set; }
    public decimal? TemperatureCelsius { get; private set; }
    public int? PainScore { get; private set; }
    public decimal? BloodGlucose { get; private set; }
    public decimal? WeightKg { get; private set; }
    public DateTimeOffset TakenAtUtc { get; private set; }
    public int? EarlyWarningScore { get; private set; }
    public EarlyWarningBand? EarlyWarningBand { get; private set; }
    public bool? AnySingleParameterThree { get; private set; }
    public string? ScoringScheme { get; private set; }
    public string? PolicyVersion { get; private set; }
    public string? NotScoredReason { get; private set; }

    private VitalSignsRecord() { }

    public static VitalSignsRecord Record(
        Guid? id, Admission admission, VitalSignsValues v, DateTimeOffset takenAtUtc, Guid byUserId, string byRole, Guid? deviceId,
        DateTimeOffset? onDeviceAt, Guid? correctsRecordId, ClinicalCorrectionKind? kind, string? reason, DateTimeOffset now)
    {
        var record = new VitalSignsRecord
        {
            RespirationRate = v.RespirationRate,
            SpO2 = v.SpO2,
            SpO2Scale = v.SpO2Scale,
            OnOxygen = v.OnOxygen,
            OxygenFlowLitresPerMinute = v.OxygenFlowLitresPerMinute,
            OxygenDevice = string.IsNullOrWhiteSpace(v.OxygenDevice) ? null : v.OxygenDevice.Trim(),
            SystolicPressure = v.SystolicPressure,
            DiastolicPressure = v.DiastolicPressure,
            Pulse = v.Pulse,
            Consciousness = v.Consciousness,
            TemperatureCelsius = v.TemperatureCelsius,
            PainScore = v.PainScore,
            BloodGlucose = v.BloodGlucose,
            WeightKg = v.WeightKg,
            TakenAtUtc = takenAtUtc.ToUniversalTime()
        };
        record.Stamp(id, admission, byUserId, byRole, deviceId, onDeviceAt, now);
        record.MarkCorrection(correctsRecordId, kind, reason);
        return record;
    }

    public VitalSignsValues Values => new(RespirationRate, SpO2, SpO2Scale, OnOxygen, OxygenFlowLitresPerMinute, OxygenDevice,
        SystolicPressure, DiastolicPressure, Pulse, Consciousness, TemperatureCelsius, PainScore, BloodGlucose, WeightKg);

    public void ApplyScore(EarlyWarningResult result)
    {
        EarlyWarningScore = result.Total;
        EarlyWarningBand = result.Band;
        AnySingleParameterThree = result.AnySingleParameterThree;
        ScoringScheme = result.Scheme;
        PolicyVersion = result.PolicyVersion;
    }

    public void NotScored(string reason) => NotScoredReason = reason;
}

public sealed record EarlyWarningResult(int Total, EarlyWarningBand Band, bool AnySingleParameterThree, string Scheme, string PolicyVersion, int NextObservationMinutes);

// Opened by a scored set in LowMedium, Medium or High. A doctor acknowledges it once; the time to acknowledgment is a
// quality measure.
public class EarlyWarningAlert : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid WardId { get; private set; }
    public Guid VitalSignsRecordId { get; private set; }
    public EarlyWarningBand Band { get; private set; }
    public int Score { get; private set; }
    public DateTimeOffset OpenedAtUtc { get; private set; }
    public DateTimeOffset? AcknowledgedAtUtc { get; private set; }
    public Guid? AcknowledgedByUserId { get; private set; }
    public string? ResponseNote { get; private set; }
    public uint RowVersion { get; private set; }

    private EarlyWarningAlert() { }

    public static EarlyWarningAlert Open(Admission admission, VitalSignsRecord vitals, EarlyWarningResult result, DateTimeOffset now)
        => new()
        {
            Id = Guid.NewGuid(),
            TenantId = admission.TenantId,
            AdmissionId = admission.Id,
            PatientId = admission.PatientId,
            WardId = admission.CurrentWardId,
            VitalSignsRecordId = vitals.Id,
            Band = result.Band,
            Score = result.Total,
            OpenedAtUtc = now,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = vitals.AuthorUserId.ToString(),
            UpdatedBy = vitals.AuthorUserId.ToString()
        };

    public void Acknowledge(Guid byUserId, string? note, DateTimeOffset now)
    {
        if (AcknowledgedAtUtc is not null)
            throw new DomainException("ALERT_ALREADY_ACKNOWLEDGED", "The alert was already acknowledged.", 409);
        AcknowledgedAtUtc = now;
        AcknowledgedByUserId = byUserId;
        ResponseNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        UpdatedAt = now;
        UpdatedBy = byUserId.ToString();
    }
}

// A medication order is never edited: a change discontinues it and creates a new order with ReplacesOrderId.
// Discontinuation is the order's only state change. Saved with the xmin token.
public class MedicationOrder : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid PatientId { get; private set; }
    public string DrugName { get; private set; } = string.Empty;
    public string? DrugCatalogCode { get; private set; }
    public decimal DoseAmount { get; private set; }
    public string DoseUnit { get; private set; } = string.Empty;
    public MedicationRoute Route { get; private set; }
    public MedicationScheduleType ScheduleType { get; private set; }
    public string TimesOfDayCsv { get; private set; } = string.Empty;
    public int? IntervalHours { get; private set; }
    public int? PrnMinIntervalMinutes { get; private set; }
    public int? PrnMaxDosesPer24Hours { get; private set; }
    public DateTimeOffset StartAtUtc { get; private set; }
    public DateTimeOffset? EndAtUtc { get; private set; }
    public string? Instructions { get; private set; }
    public bool IsHighAlert { get; private set; }
    public bool IsTimeCritical { get; private set; }
    public string? PriceListCode { get; private set; }
    public Guid? ReplacesOrderId { get; private set; }
    public Guid OrderedByUserId { get; private set; }
    public MedicationOrderStatus Status { get; private set; } = MedicationOrderStatus.Active;
    public DateTimeOffset? DiscontinuedAtUtc { get; private set; }
    public Guid? DiscontinuedByUserId { get; private set; }
    public string? DiscontinueReason { get; private set; }
    public uint RowVersion { get; private set; }

    private MedicationOrder() { }

    public static MedicationOrder Create(
        Guid? id, Admission admission, string drugName, string? drugCatalogCode, decimal doseAmount, string doseUnit, MedicationRoute route,
        MedicationScheduleType scheduleType, IReadOnlyList<TimeOnly> timesOfDay, int? intervalHours, int? prnMinIntervalMinutes, int? prnMaxDosesPer24Hours,
        DateTimeOffset startAtUtc, DateTimeOffset? endAtUtc, string? instructions, bool isHighAlert, bool isTimeCritical, string? priceListCode,
        Guid? replacesOrderId, Guid byUserId, DateTimeOffset now)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = admission.TenantId,
            AdmissionId = admission.Id,
            PatientId = admission.PatientId,
            DrugName = drugName.Trim(),
            DrugCatalogCode = string.IsNullOrWhiteSpace(drugCatalogCode) ? null : drugCatalogCode.Trim(),
            DoseAmount = doseAmount,
            DoseUnit = doseUnit.Trim(),
            Route = route,
            ScheduleType = scheduleType,
            TimesOfDayCsv = string.Join(',', timesOfDay.Distinct().Order().Select(t => t.ToString("HH:mm"))),
            IntervalHours = intervalHours,
            PrnMinIntervalMinutes = prnMinIntervalMinutes,
            PrnMaxDosesPer24Hours = prnMaxDosesPer24Hours,
            StartAtUtc = ToMinute(startAtUtc),
            EndAtUtc = endAtUtc is { } end ? ToMinute(end) : null,
            Instructions = string.IsNullOrWhiteSpace(instructions) ? null : instructions.Trim(),
            IsHighAlert = isHighAlert,
            IsTimeCritical = isTimeCritical,
            PriceListCode = string.IsNullOrWhiteSpace(priceListCode) ? null : priceListCode.Trim(),
            ReplacesOrderId = replacesOrderId,
            OrderedByUserId = byUserId,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = byUserId.ToString(),
            UpdatedBy = byUserId.ToString()
        };

    // Order times are whole minutes, so dose instants (and their ids) are identical in memory, in the database and on devices.
    private static DateTimeOffset ToMinute(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMinute, TimeSpan.Zero);
    }

    public IReadOnlyList<TimeOnly> TimesOfDay
        => string.IsNullOrEmpty(TimesOfDayCsv) ? [] : TimesOfDayCsv.Split(',').Select(TimeOnly.Parse).ToList();

    // The end of the period in which doses are due: the planned end or the discontinuation, whichever comes first.
    public DateTimeOffset? EffectiveEndUtc
        => (EndAtUtc, DiscontinuedAtUtc) switch
        {
            ({ } end, { } stop) => end < stop ? end : stop,
            ({ } end, null) => end,
            (null, { } stop) => stop,
            _ => null
        };

    public void Discontinue(Guid? byUserId, string reason, DateTimeOffset now)
    {
        if (Status == MedicationOrderStatus.Discontinued)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The medication order is already discontinued.", 409);
        Status = MedicationOrderStatus.Discontinued;
        DiscontinuedAtUtc = now;
        DiscontinuedByUserId = byUserId;
        DiscontinueReason = reason.Trim();
        UpdatedAt = now;
        UpdatedBy = (byUserId ?? Erp.SharedKernel.Constants.SystemActor.UserId).ToString();
    }
}

// One record on the medication administration record. DoseId and ScheduledForUtc name the scheduled dose (null for PRN).
// PossibleDuplicate marks an offline record that repeats a given dose or breaks a PRN limit; it is stored anyway, because
// it describes what already happened to the patient, and a safety flag sends it for review.
public class MedicationAdministration : ClinicalRecord
{
    public Guid MedicationOrderId { get; private set; }
    public Guid? DoseId { get; private set; }
    public DateTimeOffset? ScheduledForUtc { get; private set; }
    public AdministrationOutcome Outcome { get; private set; }
    public string? OutcomeReason { get; private set; }
    public decimal? AmountGiven { get; private set; }
    public string? Unit { get; private set; }
    public MedicationRoute? Route { get; private set; }
    public string? Site { get; private set; }
    public DateTimeOffset AdministeredAtUtc { get; private set; }
    public bool PatientIdScanned { get; private set; }
    public bool MedicationScanned { get; private set; }
    public Guid? WitnessUserId { get; private set; }
    public bool RecordedOffline { get; private set; }
    public bool PossibleDuplicate { get; private set; }
    public bool DuplicateAcknowledged { get; private set; }
    public string? DuplicateReason { get; private set; }

    private MedicationAdministration() { }

    public static MedicationAdministration Record(
        Guid? id, Admission admission, MedicationOrder order, Guid? doseId, DateTimeOffset? scheduledForUtc, AdministrationOutcome outcome,
        string? outcomeReason, decimal? amountGiven, string? unit, MedicationRoute? route, string? site, DateTimeOffset administeredAtUtc,
        bool patientIdScanned, bool medicationScanned, Guid? witnessUserId, bool recordedOffline, bool possibleDuplicate, bool duplicateAcknowledged,
        string? duplicateReason, Guid byUserId, string byRole, Guid? deviceId, Guid? correctsRecordId, ClinicalCorrectionKind? kind, string? reason, DateTimeOffset now)
    {
        var record = new MedicationAdministration
        {
            MedicationOrderId = order.Id,
            DoseId = doseId,
            ScheduledForUtc = scheduledForUtc?.ToUniversalTime(),
            Outcome = outcome,
            OutcomeReason = string.IsNullOrWhiteSpace(outcomeReason) ? null : outcomeReason.Trim(),
            AmountGiven = amountGiven,
            Unit = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim(),
            Route = route,
            Site = string.IsNullOrWhiteSpace(site) ? null : site.Trim(),
            AdministeredAtUtc = administeredAtUtc.ToUniversalTime(),
            PatientIdScanned = patientIdScanned,
            MedicationScanned = medicationScanned,
            WitnessUserId = witnessUserId,
            RecordedOffline = recordedOffline,
            PossibleDuplicate = possibleDuplicate,
            DuplicateAcknowledged = duplicateAcknowledged,
            DuplicateReason = string.IsNullOrWhiteSpace(duplicateReason) ? null : duplicateReason.Trim()
        };
        record.Stamp(id, admission, byUserId, byRole, deviceId, administeredAtUtc, now);
        record.MarkCorrection(correctsRecordId, kind, reason);
        return record;
    }

    // A Given record that is not a tombstone counts as a dose the patient received.
    public bool CountsAsGiven => Outcome == AdministrationOutcome.Given && !IsEnteredInError;
}

// Review item for a possible duplicate dose. Closed once by a doctor or nurse with an outcome note.
public class MedicationSafetyFlag : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid MedicationOrderId { get; private set; }
    public Guid AdministrationId { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public DateTimeOffset RaisedAtUtc { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public string? ReviewOutcome { get; private set; }
    public uint RowVersion { get; private set; }

    private MedicationSafetyFlag() { }

    public static MedicationSafetyFlag Raise(MedicationAdministration administration, string kind, DateTimeOffset now)
        => new()
        {
            Id = Guid.NewGuid(),
            TenantId = administration.TenantId,
            AdmissionId = administration.AdmissionId,
            PatientId = administration.PatientId,
            MedicationOrderId = administration.MedicationOrderId,
            AdministrationId = administration.Id,
            Kind = kind,
            RaisedAtUtc = now,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = administration.AuthorUserId.ToString(),
            UpdatedBy = administration.AuthorUserId.ToString()
        };

    public void Review(Guid byUserId, string outcome, DateTimeOffset now)
    {
        if (ReviewedAtUtc is not null)
            throw new DomainException("SAFETY_FLAG_ALREADY_REVIEWED", "The safety flag was already reviewed.", 409);
        ReviewedAtUtc = now;
        ReviewedByUserId = byUserId;
        ReviewOutcome = outcome.Trim();
        UpdatedAt = now;
        UpdatedBy = byUserId.ToString();
    }
}
