using Erp.Modules.Inpatient.Entities;

namespace Erp.Modules.Inpatient.Services;

// NEWS2 (Royal College of Physicians, 2017) with its published thresholds as the default policy. The defaults are advisory
// until the tenant's clinical lead signs off a policy (rules.md INPATIENT CLINICAL DEFAULTS); tenant policy versions are a
// follow-up, so every score carries the default policy version and PolicyReviewed = false.
public static class EarlyWarningScoring
{
    public const string Scheme = "NEWS2";
    public const string DefaultPolicyVersion = "NEWS2-default-1";
    public const bool DefaultPolicyReviewed = false;
    public const int MinimumAgeYears = 16;

    // Null when the set is incomplete: a partial set is stored but not scored.
    public static EarlyWarningResult? Score(VitalSignsValues v)
    {
        if (v.RespirationRate is not { } rr || v.SpO2 is not { } spo2 || v.OnOxygen is not { } onOxygen || v.SystolicPressure is not { } sbp ||
            v.Pulse is not { } pulse || v.Consciousness is not { } avpu || v.TemperatureCelsius is not { } temp)
            return null;

        int[] points =
        [
            RespirationPoints(rr),
            v.SpO2Scale == SpO2Scale.Scale2 ? SpO2Scale2Points(spo2, onOxygen) : SpO2Scale1Points(spo2),
            onOxygen ? 2 : 0,
            SystolicPoints(sbp),
            PulsePoints(pulse),
            avpu == Consciousness.Alert ? 0 : 3,
            TemperaturePoints(temp)
        ];

        var total = points.Sum();
        var anyThree = points.Any(p => p == 3);
        var band = total >= 7 ? EarlyWarningBand.High
            : total >= 5 ? EarlyWarningBand.Medium
            : anyThree ? EarlyWarningBand.LowMedium
            : EarlyWarningBand.Low;
        return new EarlyWarningResult(total, band, anyThree, Scheme, DefaultPolicyVersion, NextObservationMinutes(total, band));
    }

    public static bool Escalates(EarlyWarningBand band) => band is not EarlyWarningBand.Low;

    // Minimum monitoring frequency of the default policy: 12 hours at 0, 4 hours at 1 to 4, 1 hour for a single 3 or 5 to 6,
    // continuous at 7 or more (shown as 15 minutes).
    private static int NextObservationMinutes(int total, EarlyWarningBand band)
        => band switch
        {
            EarlyWarningBand.High => 15,
            EarlyWarningBand.Medium or EarlyWarningBand.LowMedium => 60,
            _ => total == 0 ? 720 : 240
        };

    private static int RespirationPoints(int rr)
        => rr <= 8 ? 3 : rr <= 11 ? 1 : rr <= 20 ? 0 : rr <= 24 ? 2 : 3;

    private static int SpO2Scale1Points(int spo2)
        => spo2 <= 91 ? 3 : spo2 <= 93 ? 2 : spo2 <= 95 ? 1 : 0;

    // Scale 2 (confirmed hypercapnic respiratory failure): 88 to 92 scores 0, and so does 93 or more on air.
    private static int SpO2Scale2Points(int spo2, bool onOxygen)
    {
        if (spo2 <= 83) return 3;
        if (spo2 <= 85) return 2;
        if (spo2 <= 87) return 1;
        if (spo2 <= 92 || !onOxygen) return 0;
        return spo2 <= 94 ? 1 : spo2 <= 96 ? 2 : 3;
    }

    private static int SystolicPoints(int sbp)
        => sbp <= 90 ? 3 : sbp <= 100 ? 2 : sbp <= 110 ? 1 : sbp <= 219 ? 0 : 3;

    private static int PulsePoints(int pulse)
        => pulse <= 40 ? 3 : pulse <= 50 ? 1 : pulse <= 90 ? 0 : pulse <= 110 ? 1 : pulse <= 130 ? 2 : 3;

    private static int TemperaturePoints(decimal temp)
        => temp <= 35.0m ? 3 : temp <= 36.0m ? 1 : temp <= 38.0m ? 0 : temp <= 39.0m ? 1 : 2;
}
