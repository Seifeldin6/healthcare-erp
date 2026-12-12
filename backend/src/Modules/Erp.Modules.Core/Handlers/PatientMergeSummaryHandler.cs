using System.Text.Json;
using System.Text.Json.Nodes;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

// Applies a patient merge to the clinical summary: every list element of the source's summary that the target's summary
// does not already hold is added to the target, and recorded, so treating clinicians reading the surviving record see the
// duplicate's medications, allergies, conditions and surgeries. An undo removes exactly the recorded elements again.
public sealed class PatientMergeSummaryHandler :
    INotificationHandler<PatientsMergedIntegrationEvent>,
    INotificationHandler<PatientMergeUndoneIntegrationEvent>
{
    private const string Allergies = "Allergies";
    private const string ChronicConditions = "ChronicConditions";
    private const string ActiveMedications = "ActiveMedications";
    private const string ActiveHerbalPrescriptions = "ActiveHerbalPrescriptions";
    private const string MajorSurgeries = "MajorSurgeries";
    private static readonly string[] ListNames = [Allergies, ChronicConditions, ActiveMedications, ActiveHerbalPrescriptions, MajorSurgeries];

    private readonly CoreDbContext _db;

    public PatientMergeSummaryHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(PatientsMergedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeSummaryHandler), async token =>
        {
            var (source, target) = (notification.SourcePatientId, notification.TargetPatientId);
            foreach (var patientId in new[] { source, target }.Order())
                await ClinicalSummaryLock.AcquireAsync(_db, patientId, token);

            // A merge retried after the TenantAdmin undid it adds nothing; the undo handler takes the target's lock too, so
            // it either sees the entries recorded here or the merge row is already undone when this runs.
            if (await _db.PatientMerges.AsNoTracking().AnyAsync(m => m.Id == notification.MergeId && m.UndoneAtUtc != null, token))
                return;

            var sourceSummary = await _db.PatientClinicalSummaries.AsNoTracking().FirstOrDefaultAsync(s => s.PatientId == source && !s.IsDeleted, token);
            if (sourceSummary is null)
                return;

            var targetSummary = await _db.PatientClinicalSummaries.FirstOrDefaultAsync(s => s.PatientId == target && !s.IsDeleted, token);
            if (targetSummary is null)
            {
                targetSummary = PatientClinicalSummary.Create(target);
                _db.PatientClinicalSummaries.Add(targetSummary);
            }

            var now = DateTimeOffset.UtcNow;
            var lists = Lists(targetSummary);
            var sourceLists = Lists(sourceSummary);
            foreach (var name in ListNames)
            {
                if (ParseArray(lists[name]) is not { } targetArray || ParseArray(sourceLists[name]) is not { } sourceArray)
                    continue;

                foreach (var element in sourceArray)
                {
                    if (element is null || targetArray.Any(t => JsonNode.DeepEquals(t, element)))
                        continue;
                    targetArray.Add(element.DeepClone());
                    _db.PatientSummaryMergeEntries.Add(PatientSummaryMergeEntry.Record(notification.MergeId, target, name, element.ToJsonString(), now));
                }

                lists[name] = targetArray.ToJsonString();
            }

            Apply(targetSummary, lists);
        }, ct);

    public Task Handle(PatientMergeUndoneIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeSummaryHandler), async token =>
        {
            await ClinicalSummaryLock.AcquireAsync(_db, notification.TargetPatientId, token);
            var entries = await _db.PatientSummaryMergeEntries.Where(e => e.MergeId == notification.MergeId && e.RevertedAtUtc == null).ToListAsync(token);
            if (entries.Count == 0)
                return;

            var now = DateTimeOffset.UtcNow;
            var targetSummary = await _db.PatientClinicalSummaries.FirstOrDefaultAsync(s => s.PatientId == notification.TargetPatientId && !s.IsDeleted, token);
            if (targetSummary is not null)
            {
                var lists = Lists(targetSummary);
                foreach (var group in entries.GroupBy(e => e.ListName))
                {
                    if (!lists.TryGetValue(group.Key, out var json) || ParseArray(json) is not { } targetArray)
                        continue;

                    foreach (var entry in group)
                    {
                        var added = JsonNode.Parse(entry.ElementJson);
                        var match = targetArray.FirstOrDefault(t => JsonNode.DeepEquals(t, added));
                        if (match is not null)
                            targetArray.Remove(match);
                    }

                    lists[group.Key] = targetArray.ToJsonString();
                }

                Apply(targetSummary, lists);
            }

            foreach (var entry in entries)
                entry.Revert(now);
        }, ct);

    private static Dictionary<string, string> Lists(PatientClinicalSummary s) => new()
    {
        [Allergies] = s.AllergiesJson,
        [ChronicConditions] = s.ChronicConditionsJson,
        [ActiveMedications] = s.ActiveMedicationsJson,
        [ActiveHerbalPrescriptions] = s.ActiveHerbalPrescriptionsJson,
        [MajorSurgeries] = s.MajorSurgeriesJson
    };

    private static void Apply(PatientClinicalSummary s, Dictionary<string, string> lists)
        => s.Update(lists[Allergies], lists[ChronicConditions], lists[ActiveMedications], lists[ActiveHerbalPrescriptions], lists[MajorSurgeries]);

    // A list that is not a JSON array is left untouched.
    private static JsonArray? ParseArray(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonArray;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
