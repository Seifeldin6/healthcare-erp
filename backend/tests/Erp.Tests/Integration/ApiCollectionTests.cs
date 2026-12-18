using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

// Replays docs/api-collection/Healthcare-ERP.postman_collection.json against the test server, request by request, the
// way Postman or Newman would: same variables, same Authorization and Idempotency-Key rules, same expected statuses. It
// proves the collection stays in step with the API. Only the script forms the collection uses are interpreted: the
// expected status in `to.have.status(N)` and captures written as `pm.collectionVariables.set("name", pm.response.json()...)`.
[Collection("IntegrationTests")]
public partial class ApiCollectionTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ApiCollectionTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Collection_ReplaysEveryMainFlow_WithTheExpectedStatuses()
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(CollectionPath()));
        var root = document.RootElement;

        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var variable in root.GetProperty("variable").EnumerateArray())
            variables[variable.GetProperty("key").GetString()!] = variable.GetProperty("value").GetString()!;
        variables["baseUrl"] = string.Empty;
        SetPreRequestVariables(variables);

        var folders = root.GetProperty("item").EnumerateArray().Select(f => f.GetProperty("name").GetString()!).ToList();
        foreach (var required in new[]
                 {
                     "Platform setup", "Authentication", "Online booking", "Walk-in", "three approval modes",
                     "Consultations", "Notifications", "Offline sync", "Legal documents", "Platform billing", "Platform owner console",
                     "Consultant commission", "Registered devices, branch sessions and notification channels", "Reporting engine",
                     "Front desk basics and patient experience", "Identity documents, family links and the queue display device",
                     "Price lists, chargeable items and running bills", "Inpatient core"
                 })
            Assert.Contains(folders, f => f.Contains(required, StringComparison.OrdinalIgnoreCase));

        var requests = Flatten(root.GetProperty("item")).ToList();
        Assert.True(requests.Count >= 70);

        foreach (var item in requests)
        {
            var name = item.GetProperty("name").GetString()!;
            var request = item.GetProperty("request");
            var method = new HttpMethod(request.GetProperty("method").GetString()!);

            var url = Substitute(request.GetProperty("url").GetString()!, variables, name);
            var message = new HttpRequestMessage(method, url);
            if (request.TryGetProperty("body", out var body))
            {
                var contentType = request.TryGetProperty("header", out var headers)
                    ? headers.EnumerateArray().Where(h => h.GetProperty("key").GetString() == "Content-Type").Select(h => h.GetProperty("value").GetString()).FirstOrDefault()
                    : null;
                message.Content = new StringContent(Substitute(body.GetProperty("raw").GetString()!, variables, name), Encoding.UTF8);
                message.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType ?? "application/json");
            }

            // Postman runs against a real media worker; the replay runs one worker pass for the file in the URL.
            if (name.Contains("(after media worker)", StringComparison.Ordinal))
                await MediaTestHelper.ProcessAsync(_factory.Services, Guid.Parse(url.Split('?')[0].Split('/')[^1]));

            var actor = Regex.Match(name, @"^\[(\w+)\]");
            Assert.True(actor.Success, $"'{name}' has no [actor] prefix");
            if (actor.Groups[1].Value != "none")
            {
                Assert.True(variables.TryGetValue($"{actor.Groups[1].Value}_token", out var token), $"'{name}' runs before {actor.Groups[1].Value} signed in");
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            // Other request headers of the collection (for example X-Display-Key) are sent as Postman sends them.
            if (request.TryGetProperty("header", out var requestHeaders))
            {
                foreach (var header in requestHeaders.EnumerateArray())
                {
                    var key = header.GetProperty("key").GetString()!;
                    if (!string.Equals(key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                        message.Headers.TryAddWithoutValidation(key, Substitute(header.GetProperty("value").GetString()!, variables, name));
                }
            }

            if (method != HttpMethod.Get)
                message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

            var script = string.Join("\n", item.GetProperty("event").EnumerateArray()
                .Where(e => e.GetProperty("listen").GetString() == "test")
                .SelectMany(e => e.GetProperty("script").GetProperty("exec").EnumerateArray().Select(l => l.GetString()!)));

            var expected = int.Parse(ExpectedStatus().Match(script).Groups[1].Value, CultureInfo.InvariantCulture);
            using var response = await _factory.CreateClient().SendAsync(message);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True((int)response.StatusCode == expected, $"'{name}' answered {(int)response.StatusCode}, the collection expects {expected}: {Truncate(text)}");

            foreach (Match capture in Capture().Matches(script))
            {
                using var json = JsonDocument.Parse(text);
                var value = Navigate(json.RootElement, capture.Groups[2].Value, name);
                variables[capture.Groups[1].Value] = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
            }
        }
    }

    [Fact]
    public void Collection_OnlyCallsRoutesThatExist_AndCoversTheMainEndpointsOfEveryFlow()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(CollectionPath()));
        var routes = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(e => (Pattern: e.RoutePattern, Methods: e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? (IReadOnlyList<string>)Array.Empty<string>()))
            .ToList();

        var covered = new HashSet<string>();
        foreach (var item in Flatten(document.RootElement.GetProperty("item")))
        {
            var request = item.GetProperty("request");
            var method = request.GetProperty("method").GetString()!;
            var rawUrl = request.GetProperty("url").GetString()!;

            // A signed storage link (direct upload or download) points at the storage server, not at an API route.
            if (!rawUrl.StartsWith("{{baseUrl}}", StringComparison.Ordinal))
                continue;

            var url = rawUrl.Replace("{{baseUrl}}", string.Empty);
            var path = url.Split('?')[0];
            var normalized = ApiVersionPrefix().Replace(path, "/api");

            var match = routes.FirstOrDefault(r => (r.Methods.Count == 0 || r.Methods.Contains(method, StringComparer.OrdinalIgnoreCase)) && Matches(r.Pattern, normalized));
            if (match.Pattern is null && normalized.StartsWith("/api/v2", StringComparison.Ordinal))
                continue;

            Assert.True(match.Pattern is not null, $"{method} {path} is not a route of the API");
            covered.Add($"{method} {match.Pattern.RawText!.TrimEnd('/')}");
        }

        foreach (var main in new[]
                 {
                     "POST /api/core/auth/login", "POST /api/core/auth/refresh", "POST /api/hospital-bookings/bookings/online",
                     "POST /api/hospital-bookings/bookings/walk-in", "POST /api/hospital-bookings/schedules/slots/{slotId:guid}/hold",
                     "POST /api/hospital-bookings/bookings/{id:guid}/cancel", "POST /api/hospital-bookings/bookings/{id:guid}/desk-refund",
                     "POST /api/hospital-bookings/bookings/{id:guid}/desk-refund/approval-codes",
                     "POST /api/tenant/payments/{paymentId:guid}/approve-refund", "POST /api/tenant/payments/{paymentId:guid}/approval-codes",
                     "POST /api/consultations", "POST /api/consultations/{id:guid}/accept", "POST /api/consultations/{id:guid}/approve-fee",
                     "POST /api/core/payments/checkout", "POST /api/consultations/{id:guid}/start-video", "POST /api/consultations/{id:guid}/join-video", "POST /api/consultations/{id:guid}/prescriptions",
                     "POST /api/consultations/payments/{paymentId:guid}/approve-refund", "POST /api/hospital-bookings/bookings/{bookingId:guid}/visit",
                     "GET /api/core/notifications", "POST /api/sync/batch", "GET /api/hospital-bookings/bookings/{id:guid}/receipt.pdf",
                     "POST /api/consultations/{id:guid}/attachments/uploads", "POST /api/consultations/{id:guid}/attachments/{fileId:guid}/confirm",
                     "GET /api/consultations/{id:guid}/attachments/{fileId:guid}", "POST /api/consultations/{id:guid}/messages",
                     "POST /api/consultations/{id:guid}/attachments/{fileId:guid}/save-to-documents",
                     "POST /api/legal/acceptances", "POST /api/admin/legal/versions/{versionId:guid}/publish", "POST /api/core/patients/me/consents",
                     "POST /api/tenant/patients/{patientId:guid}/consents", "POST /api/hospital-bookings/bookings/{id:guid}/care-team",
                     "POST /api/admin/billing/module-prices", "PUT /api/admin/tenants/{tenantId:guid}/plan",
                     "POST /api/admin/tenants/{tenantId:guid}/subscription/payments",
                     "POST /api/admin/tenants/{tenantId:guid}/subscription/payments/{paymentId:guid}/void",
                     "POST /api/admin/tenants/{tenantId:guid}/subscription/suspend", "GET /api/tenant/subscription",
                     "GET /api/admin/billing/reports/revenue", "DELETE /api/core/patients/me/documents/{documentId:guid}",
                     "GET /api/admin/console/summary", "GET /api/admin/console/subscribers", "GET /api/admin/console/tenants/{tenantId:guid}",
                     "POST /api/admin/console/tenants/{tenantId:guid}/contacts", "POST /api/admin/console/subscribers/{type}/{subscriberId:guid}/notes",
                     "GET /api/admin/console/reports/churn", "GET /api/admin/console/subscribers/export",
                     "PUT /api/admin/consultants/{consultantId:guid}/commission", "PATCH /api/admin/consultants/{consultantId:guid}/status",
                     "PUT /api/consultants/me/payout-account", "GET /api/consultants/me/earnings", "GET /api/consultants/me/statements",
                     "POST /api/admin/consultants/{consultantId:guid}/ledger-adjustments", "POST /api/admin/consultants/{consultantId:guid}/payout-hold",
                     "GET /api/admin/payouts", "POST /api/admin/payouts/{payoutId:guid}/resolve", "GET /api/admin/reports/commission",
                     "POST /api/tenant/devices", "POST /api/tenant/devices/{deviceId:guid}/rotate-key", "POST /api/tenant/devices/{deviceId:guid}/revoke",
                     "POST /api/core/auth/select-branch", "GET /api/core/me/sessions", "POST /api/tenant/staff/{userId:guid}/sessions/{sessionId:guid}/sign-out",
                     "GET /api/tenant/reports/branch-activity", "POST /api/core/me/push-tokens", "PUT /api/core/me/notification-preferences",
                     "PUT /api/admin/notifications/templates/{templateId:guid}", "GET /api/admin/notifications/deliveries/summary",
                     "GET /api/reports/catalog", "POST /api/reports/{reportKey}/run", "POST /api/reports/{reportKey}/drill-down",
                     "POST /api/reports/saved", "POST /api/reports/schedules", "POST /api/reports/{reportKey}/exports",
                     "GET /api/reports/exports/{exportId:guid}",
                     "GET /api/core/me", "PUT /api/tenant/branding", "GET /api/tenant/patients/search", "GET /api/tenant/patients/duplicates",
                     "PUT /api/hospital-bookings/doctors/{doctorUserId:guid}/follow-up-policy", "POST /api/hospital-bookings/schedule-blocks",
                     "POST /api/hospital-bookings/cash-drawer/shifts", "POST /api/hospital-bookings/cash-drawer/shifts/{shiftId:guid}/close",
                     "GET /api/hospital-bookings/sync/cash-drawer-shifts", "GET /api/hospital-bookings/queue-display",
                     "POST /api/hospital-bookings/check-in/qr", "POST /api/hospital-bookings/booking-links/confirm",
                     "POST /api/hospital-bookings/waitlist", "POST /api/hospital-bookings/bookings/{id:guid}/feedback",
                     "GET /api/hospital-bookings/queue-display/device", "POST /api/tenant/patients/{guardianPatientId:guid}/dependents",
                     "GET /api/tenant/patients/{guardianPatientId:guid}/dependents", "GET /api/core/patients/me/dependents",
                     "POST /api/billing/services", "POST /api/billing/price-lists", "PUT /api/billing/price-lists/{priceListId:guid}/items/{serviceId:guid}",
                     "GET /api/billing/price-quote", "GET /api/billing/running-bills/{encounterType}/{encounterId:guid}",
                     "GET /api/billing/me/running-bills/{encounterType}/{encounterId:guid}", "GET /api/billing/patients/{patientId:guid}/charges",
                     "GET /api/billing/sync/price-list-items",
                     "POST /api/inpatient/room-types", "POST /api/inpatient/wards", "POST /api/inpatient/admission-requests",
                     "POST /api/inpatient/admissions", "GET /api/inpatient/bed-board", "POST /api/inpatient/admissions/{admissionId:guid}/deposits",
                     "POST /api/inpatient/admissions/{admissionId:guid}/transfer", "POST /api/inpatient/admissions/{admissionId:guid}/discharge",
                     "POST /api/inpatient/admissions/{admissionId:guid}/deposit-refunds", "GET /api/inpatient/patients/me/admissions"
                 })
            Assert.Contains(main, covered);
    }

    private static bool Matches(RoutePattern pattern, string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != pattern.PathSegments.Count)
            return false;

        for (var i = 0; i < segments.Length; i++)
        {
            var part = pattern.PathSegments[i].Parts.Single();
            if (part is RoutePatternParameterPart)
                continue;
            if (part is RoutePatternLiteralPart literal && string.Equals(literal.Content, segments[i], StringComparison.OrdinalIgnoreCase))
                continue;
            if (part is RoutePatternSeparatorPart || part is RoutePatternLiteralPart)
                return false;
        }

        return true;
    }

    private static IEnumerable<JsonElement> Flatten(JsonElement items)
    {
        foreach (var item in items.EnumerateArray())
        {
            if (item.TryGetProperty("item", out var children))
            {
                foreach (var child in Flatten(children))
                    yield return child;
            }
            else
            {
                yield return item;
            }
        }
    }

    private static void SetPreRequestVariables(Dictionary<string, string> variables)
    {
        variables["runId"] = Guid.NewGuid().ToString("N")[..8];
        variables["runPhone"] = Random.Shared.Next(10000000, 99999999).ToString(CultureInfo.InvariantCulture);
        variables["batchOpId"] = Guid.NewGuid().ToString();
        variables["batchKey"] = $"offline-{Guid.NewGuid()}";
        variables["offlineBookingId"] = Guid.NewGuid().ToString();
        variables["subscriptionEnd"] = DateTimeOffset.UtcNow.AddDays(30).ToString("O", CultureInfo.InvariantCulture);
        variables["activityFrom"] = DateTimeOffset.UtcNow.AddDays(-1).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        variables["activityTo"] = DateTimeOffset.UtcNow.AddDays(1).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        variables["dateD5"] = DateTimeOffset.UtcNow.AddDays(5).UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var n in new[] { 3, 4, 5, 6, 7, 8 })
        {
            var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(n).AddHours(9);
            var start = new DateTimeOffset(day, TimeSpan.Zero);
            variables[$"slotStartD{n}"] = start.ToString("O", CultureInfo.InvariantCulture);
            variables[$"slotEndD{n}"] = start.AddHours(1).ToString("O", CultureInfo.InvariantCulture);
        }
    }

    private static string Substitute(string template, Dictionary<string, string> variables, string requestName)
        => Variable().Replace(template, m =>
        {
            var key = m.Groups[1].Value;
            if (key == "$guid")
                return Guid.NewGuid().ToString();
            Assert.True(variables.TryGetValue(key, out var value), $"'{requestName}' uses the variable {{{{{key}}}}} before it is set");
            return value!;
        });

    private static JsonElement Navigate(JsonElement element, string path, string requestName)
    {
        foreach (Match step in PathStep().Matches(path))
        {
            if (step.Groups[1].Success)
            {
                var property = element.ValueKind == JsonValueKind.Object
                    ? element.EnumerateObject().FirstOrDefault(p => string.Equals(p.Name, step.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                    : default;
                Assert.True(property.Value.ValueKind != JsonValueKind.Undefined, $"'{requestName}': the response has no property '{step.Groups[1].Value}'");
                element = property.Value;
            }
            else
            {
                var index = int.Parse(step.Groups[2].Value, CultureInfo.InvariantCulture);
                Assert.True(element.ValueKind == JsonValueKind.Array && element.GetArrayLength() > index, $"'{requestName}': the response has no element [{index}]");
                element = element[index];
            }
        }

        return element;
    }

    private static string Truncate(string text) => text.Length <= 400 ? text : text[..400];

    private static string CollectionPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "backend", "src", "Erp.slnx")))
            directory = directory.Parent;
        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("Repository root not found."), "docs", "api-collection", "Healthcare-ERP.postman_collection.json");
    }

    [GeneratedRegex(@"\{\{([^}]+)\}\}")]
    private static partial Regex Variable();

    [GeneratedRegex(@"to\.have\.status\((\d+)\)")]
    private static partial Regex ExpectedStatus();

    // Also matches JSON.stringify(pm.response.json()...), which stores an array or object as JSON text, as the replay does.
    [GeneratedRegex(@"pm\.collectionVariables\.set\(""(\w+)"",\s*(?:JSON\.stringify\()?pm\.response\.json\(\)((?:\.\w+|\[\d+\])*)\)")]
    private static partial Regex Capture();

    [GeneratedRegex(@"\.(\w+)|\[(\d+)\]")]
    private static partial Regex PathStep();

    [GeneratedRegex(@"^/api/v1(?=/|$)")]
    private static partial Regex ApiVersionPrefix();
}
