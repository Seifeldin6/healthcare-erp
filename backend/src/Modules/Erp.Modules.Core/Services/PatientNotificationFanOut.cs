using System.Text.Json.Nodes;
using Erp.Modules.Core.Data;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

// Booking notifications go to the patient of the booking and to every guardian with an open family link to that patient,
// each in the recipient's own inbox and channels (preferences and the type catalog apply per recipient). The guardian's copy
// names the dependent by first name in the in-app text only: titles stay generic, push carries a generic title and the
// external templates render only the recipient's own name. Callers run inside the event's inbox transaction, so a
// redelivered event never notifies a guardian twice, and a link ended by a desk stops delivery from the next event on.
public sealed class PatientNotificationFanOut
{
    public const string DependentMetadataKey = "dependentPatientId";

    private readonly CoreDbContext _db;
    private readonly NotificationDispatcher _dispatcher;
    private readonly IConsultantMetricsReader _consultations;

    public PatientNotificationFanOut(CoreDbContext db, NotificationDispatcher dispatcher, IConsultantMetricsReader consultations)
    {
        _db = db;
        _dispatcher = dispatcher;
        _consultations = consultations;
    }

    // Consultation notifications fan out only for a consultation a guardian requested for a dependent; an adult's own
    // consultation (even one with a guardian link) stays private to the patient. Free text written in the consultation (a
    // cancellation or expiry reason) goes only to the acting guardian: when otherGuardianMessage is given, every other
    // linked guardian gets that text and otherGuardianMetadataJson instead.
    public async Task DispatchConsultationAsync(
        Guid consultationId,
        Guid patientId,
        string type,
        string title,
        string message,
        Func<string, string> guardianMessage,
        string metadataJson,
        CancellationToken ct,
        Func<string, string>? otherGuardianMessage = null,
        string? otherGuardianMetadataJson = null)
    {
        var target = await _consultations.GetConsultationPaymentTargetAsync(consultationId, ct);
        if (target?.ActingGuardianPatientId is { } actingGuardianPatientId)
        {
            await DispatchAsync(patientId, type, title, message, guardianMessage, metadataJson, ct,
                otherGuardianMessage is null ? null : actingGuardianPatientId, otherGuardianMessage, otherGuardianMetadataJson);
            return;
        }

        if (patientId == Guid.Empty)
            return;

        var userId = await _db.Patients.AsNoTracking()
            .Where(p => p.Id == patientId && !p.IsDeleted)
            .Select(p => (Guid?)p.UserId)
            .FirstOrDefaultAsync(ct);
        if (userId.HasValue)
            await _dispatcher.DispatchAsync(userId.Value, type, title, message, metadataJson, ct);
    }

    // With fullTextGuardianPatientId set, only that guardian gets guardianMessage and metadataJson; every other linked
    // guardian gets otherGuardianMessage and otherGuardianMetadataJson.
    public async Task DispatchAsync(
        Guid patientId,
        string type,
        string title,
        string message,
        Func<string, string> guardianMessage,
        string metadataJson,
        CancellationToken ct,
        Guid? fullTextGuardianPatientId = null,
        Func<string, string>? otherGuardianMessage = null,
        string? otherGuardianMetadataJson = null)
    {
        if (patientId == Guid.Empty)
            return;

        var patient = await (from p in _db.Patients.AsNoTracking()
                             join u in _db.Users.AsNoTracking() on p.UserId equals u.Id
                             where p.Id == patientId && !p.IsDeleted
                             select new { p.UserId, u.FullName })
            .FirstOrDefaultAsync(ct);
        if (patient is null)
            return;

        await _dispatcher.DispatchAsync(patient.UserId, type, title, message, metadataJson, ct);

        var guardians = await (from g in _db.PatientGuardianships.AsNoTracking()
                               join p in _db.Patients.AsNoTracking() on g.GuardianPatientId equals p.Id
                               where g.DependentPatientId == patientId && g.EndedAtUtc == null && !p.IsDeleted && p.UserId != patient.UserId
                               select new { PatientId = p.Id, p.UserId })
            .Distinct()
            .ToListAsync(ct);
        if (guardians.Count == 0)
            return;

        var firstName = FirstName(patient.FullName);
        var guardianText = guardianMessage(firstName);
        var guardianMetadata = WithDependent(metadataJson, patientId);
        var redact = fullTextGuardianPatientId is not null && otherGuardianMessage is not null;
        var otherText = redact ? otherGuardianMessage!(firstName) : guardianText;
        var otherMetadata = redact ? WithDependent(otherGuardianMetadataJson ?? "{}", patientId) : guardianMetadata;
        foreach (var userId in guardians.GroupBy(g => g.UserId).Select(g => g.Key))
        {
            var fullText = !redact || guardians.Any(g => g.UserId == userId && g.PatientId == fullTextGuardianPatientId);
            await _dispatcher.DispatchAsync(userId, type, title, fullText ? guardianText : otherText, fullText ? guardianMetadata : otherMetadata, ct);
        }
    }

    public static Guid? DependentOf(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
            return null;

        try
        {
            return JsonNode.Parse(metadataJson) is JsonObject obj &&
                   obj[DependentMetadataKey]?.GetValue<string>() is { } raw &&
                   Guid.TryParse(raw, out var id)
                ? id
                : null;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static string WithDependent(string metadataJson, Guid dependentPatientId)
    {
        var node = JsonNode.Parse(metadataJson) as JsonObject ?? new JsonObject();
        node[DependentMetadataKey] = dependentPatientId.ToString();
        return node.ToJsonString();
    }

    private static string FirstName(string fullName)
    {
        var trimmed = fullName.Trim();
        var space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }
}
