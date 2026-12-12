namespace Erp.Modules.Core.Entities;

// One clinical summary list element a patient merge copied from the source's summary to the target's, so an undo removes
// exactly what the merge added (entries recorded for the target after the merge stay). The source's summary is kept.
public class PatientSummaryMergeEntry
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid MergeId { get; private set; }
    public Guid TargetPatientId { get; private set; }
    public string ListName { get; private set; } = string.Empty;
    public string ElementJson { get; private set; } = string.Empty;
    public DateTimeOffset AddedAtUtc { get; private set; }
    public DateTimeOffset? RevertedAtUtc { get; private set; }

    private PatientSummaryMergeEntry() { }

    public static PatientSummaryMergeEntry Record(Guid mergeId, Guid targetPatientId, string listName, string elementJson, DateTimeOffset now)
        => new() { MergeId = mergeId, TargetPatientId = targetPatientId, ListName = listName, ElementJson = elementJson, AddedAtUtc = now };

    public void Revert(DateTimeOffset now) => RevertedAtUtc = now;
}
