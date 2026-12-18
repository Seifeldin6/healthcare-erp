using System.Security.Cryptography;
using System.Text;
using Erp.Modules.Inpatient.Entities;

namespace Erp.Modules.Inpatient.Services;

public enum DoseStatus
{
    Upcoming,
    Due,
    Overdue,
    Given,
    Held,
    Refused,
    NotAvailable
}

public sealed record ScheduledDose(Guid DoseId, Guid OrderId, DateTimeOffset ScheduledForUtc);

// Scheduled doses are computed from the order, never stored as a guess: local times of day in the tenant time zone, an
// interval from the start, or one dose for a Once order. A dose id is deterministic from (order id, scheduled instant), so
// every server and device derives the same id. Status comes from the administrations and the due window.
public static class MedicationSchedule
{
    public static IReadOnlyList<ScheduledDose> Doses(MedicationOrder order, DateTimeOffset fromUtc, DateTimeOffset toUtc, TimeZoneInfo zone)
    {
        var start = order.StartAtUtc;
        var end = order.EffectiveEndUtc;
        var result = new List<ScheduledDose>();

        void Add(DateTimeOffset at)
        {
            if (at < start || at < fromUtc || at > toUtc || (end is { } e && at >= e))
                return;
            result.Add(new ScheduledDose(DoseId(order.Id, at), order.Id, at));
        }

        switch (order.ScheduleType)
        {
            case MedicationScheduleType.Once:
                Add(start);
                break;
            case MedicationScheduleType.Scheduled when order.IntervalHours is { } hours && hours > 0:
                var first = start;
                if (fromUtc > start)
                    first = start.AddHours(Math.Floor((fromUtc - start).TotalHours / hours) * hours);
                for (var at = first; at <= toUtc; at = at.AddHours(hours))
                    Add(at);
                break;
            case MedicationScheduleType.Scheduled:
                var times = order.TimesOfDay;
                var fromDay = LocalTime.Today(zone, fromUtc > start ? fromUtc : start).AddDays(-1);
                var toDay = LocalTime.Today(zone, toUtc).AddDays(1);
                for (var day = fromDay; day <= toDay; day = day.AddDays(1))
                {
                    foreach (var time in times)
                        Add(LocalTime.ToUtc(day, time, zone));
                }
                break;
        }

        return result.DistinctBy(d => d.DoseId).OrderBy(d => d.ScheduledForUtc).ToList();
    }

    // The scheduled dose a client names; times match to the second (clients may round sub-second precision).
    public static ScheduledDose? FindDose(MedicationOrder order, DateTimeOffset scheduledForUtc, TimeZoneInfo zone)
    {
        var at = scheduledForUtc.ToUniversalTime();
        return Doses(order, at.AddMinutes(-1), at.AddMinutes(1), zone).FirstOrDefault(d => Math.Abs((d.ScheduledForUtc - at).TotalSeconds) < 1);
    }

    public static DoseStatus Status(DateTimeOffset scheduledForUtc, MedicationAdministration? latest, bool timeCritical, InpatientOptions options, DateTimeOffset now)
    {
        if (latest is not null && !latest.IsEnteredInError)
        {
            return latest.Outcome switch
            {
                AdministrationOutcome.Given => DoseStatus.Given,
                AdministrationOutcome.Held => DoseStatus.Held,
                AdministrationOutcome.Refused => DoseStatus.Refused,
                _ => DoseStatus.NotAvailable
            };
        }

        var late = timeCritical ? options.TimeCriticalDoseLateMinutes : options.DoseLateMinutes;
        if (now < scheduledForUtc.AddMinutes(-options.DoseEarlyMinutes))
            return DoseStatus.Upcoming;
        return now <= scheduledForUtc.AddMinutes(late) ? DoseStatus.Due : DoseStatus.Overdue;
    }

    public static Guid DoseId(Guid orderId, DateTimeOffset scheduledForUtc)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes($"{orderId:N}:{scheduledForUtc.ToUniversalTime().UtcTicks}"));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x30);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }
}
