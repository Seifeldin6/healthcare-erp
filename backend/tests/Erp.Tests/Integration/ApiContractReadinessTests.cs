using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Erp.Api.Sync;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Printing;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public partial class ApiContractReadinessTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ApiContractReadinessTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task VersionedAndUnversionedRoutes_AreTheSameApi_WithIdempotencySharedBetweenThem()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();

        var login = await s.Root.PostAsJsonAsync("/api/v1/core/auth/login", new AuthEndpoints.LoginRequest("superadmin@erp.local", "Password123!"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("v1", login.Headers.GetValues("Api-Version").Single());
        var legacy = await s.Root.PostAsJsonAsync("/api/core/auth/login", new AuthEndpoints.LoginRequest("superadmin@erp.local", "Password123!"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, legacy.StatusCode);
        Assert.Equal("v1", legacy.Headers.GetValues("Api-Version").Single());

        var unsupported = await s.Root.PostAsJsonAsync("/api/v2/core/auth/login", new AuthEndpoints.LoginRequest("superadmin@erp.local", "Password123!"), TestAuthHelper.JsonOptions);
        await ScenarioHelper.AssertErrorAsync(unsupported, HttpStatusCode.NotFound, "API_VERSION_UNSUPPORTED");
        await ScenarioHelper.AssertErrorAsync(await s.Root.GetAsync("/api/v10/core/auth/login"), HttpStatusCode.NotFound, "API_VERSION_UNSUPPORTED");
        await ScenarioHelper.AssertErrorAsync(await s.Root.GetAsync("/api/v1x/anything"), HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");

        var feed = await tenant.Reception.Client.GetAsync("/api/v1/hospital-bookings/sync/hospital-centers");
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);

        var key = $"contract-{Guid.NewGuid():N}";
        var body = new CreateDepartmentRequest($"Cardiology {Guid.NewGuid():N}"[..20], "Cardiology", "Room 9");
        var created = await PostWithKeyAsync(tenant.TenantAdmin.Client, $"/api/v1/hospital-bookings/hospitals/{tenant.CenterId}/departments", body, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var replay = await PostWithKeyAsync(tenant.TenantAdmin.Client, $"/api/hospital-bookings/hospitals/{tenant.CenterId}/departments", body, key);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
    }

    [Fact]
    public async Task SyncBatch_AcceptsVersionedPaths_AndStillRefusesAuthAndBatchRoutesInEitherForm()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();

        var department = JsonSerializer.SerializeToElement(new CreateDepartmentRequest($"Neurology {Guid.NewGuid():N}"[..20], "Neurology", "Room 5"), TestAuthHelper.JsonOptions);
        var request = new SyncBatchRequest(
        [
            new SyncBatchOperation(Guid.NewGuid(), $"batch-v1-{Guid.NewGuid():N}", "POST", $"/api/v1/hospital-bookings/hospitals/{tenant.CenterId}/departments", department)
        ]);
        var response = await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/v1/sync/batch", request, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<SyncBatchResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(SyncBatchOperationStatus.Applied, Assert.Single(result.Results).Status);

        foreach (var forbidden in new[] { "/api/v1/core/auth/login", "/api/v1/sync/batch", "/api/core/auth/login" })
        {
            var refused = await tenant.TenantAdmin.Client.PostAsJsonAsync("/api/sync/batch", new SyncBatchRequest(
                [new SyncBatchOperation(Guid.NewGuid(), $"batch-bad-{Guid.NewGuid():N}", "POST", forbidden, null)]), TestAuthHelper.JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }
    }

    [Fact]
    public async Task WebClients_GetCorsExposedHeaders_AndRefreshTokensWorkWithoutCookies()
    {
        var s = new ScenarioHelper(_factory);

        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/core/auth/refresh");
        preflight.Headers.Add("Origin", "https://desk.example.test");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,idempotency-key");
        var preflightResponse = await s.Root.SendAsync(preflight);
        Assert.True(preflightResponse.IsSuccessStatusCode);
        Assert.Equal("https://desk.example.test", preflightResponse.Headers.GetValues("Access-Control-Allow-Origin").Single());

        var loginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/auth/login")
        {
            Content = JsonContent.Create(new AuthEndpoints.LoginRequest("patient@erp.local", "Password123!"), options: TestAuthHelper.JsonOptions)
        };
        loginRequest.Headers.Add("Origin", "https://desk.example.test");
        var login = await s.Root.SendAsync(loginRequest);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var exposed = string.Join(",", login.Headers.GetValues("Access-Control-Expose-Headers"));
        Assert.Contains("Idempotent-Replayed", exposed);
        Assert.Contains("Content-Disposition", exposed);
        Assert.False(login.Headers.Contains("Set-Cookie"));

        var tokens = (await login.Content.ReadFromJsonAsync<AuthEndpoints.LoginResponse>(TestAuthHelper.JsonOptions))!;
        var refresh = await s.Root.PostAsJsonAsync("/api/v1/core/auth/refresh", new AuthEndpoints.RefreshRequest(tokens.RefreshToken), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.False(refresh.Headers.Contains("Set-Cookie"));
        var rotated = (await refresh.Content.ReadFromJsonAsync<AuthEndpoints.RefreshResponse>(TestAuthHelper.JsonOptions))!;
        Assert.False(string.IsNullOrWhiteSpace(rotated.AccessToken));

        await ScenarioHelper.AssertErrorAsync(
            await s.Root.PostAsJsonAsync("/api/v1/core/auth/refresh", new AuthEndpoints.RefreshRequest(tokens.RefreshToken), TestAuthHelper.JsonOptions),
            HttpStatusCode.Unauthorized, "INVALID_REFRESH_TOKEN");
    }

    [Fact]
    public void OpenApiDocument_DescribesEveryOperation_WithAuthorizationErrorsAndExamples()
    {
        var document = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");

        Assert.NotEmpty(document.Paths);
        Assert.All(document.Paths.Keys.Where(p => p.StartsWith("/api", StringComparison.Ordinal)), p => Assert.StartsWith("/api/v1/", p));

        var operations = document.Paths.SelectMany(p => p.Value.Operations!.Select(o => (Path: p.Key, Method: o.Key, Operation: o.Value))).ToList();
        Assert.True(operations.Count > 100);

        foreach (var (path, method, operation) in operations)
        {
            var name = $"{method} {path}";
            Assert.False(string.IsNullOrWhiteSpace(operation.Summary), $"{name} has no summary");
            Assert.Contains("Authorization:", operation.Description ?? string.Empty);
            Assert.True(operation.Responses!.ContainsKey("500"), $"{name} lists no 500 response");
            if (!(operation.Description ?? string.Empty).Contains("none (public endpoint)"))
            {
                Assert.True(operation.Responses.ContainsKey("401"), $"{name} lists no 401 response");
                Assert.True(operation.Responses.ContainsKey("403"), $"{name} lists no 403 response");
            }

            foreach (var response in operation.Responses.Where(r => r.Key.Length == 3 && r.Key[0] is '4' or '5'))
                Assert.Contains("`", response.Value.Description ?? string.Empty);
        }

        string Describe(string path, HttpMethod method) => document.Paths[path].Operations![method].Responses!.Values
            .Select(r => r.Description).Aggregate(string.Empty, (a, b) => a + "\n" + b);

        var login = Describe("/api/v1/core/auth/login", HttpMethod.Post);
        Assert.Contains("INVALID_CREDENTIALS", login);
        Assert.Contains("LOGIN_LOCKED", login);
        Assert.Contains("none (public endpoint)", document.Paths["/api/v1/core/auth/login"].Operations![HttpMethod.Post].Description);

        var checkout = Describe("/api/v1/core/payments/checkout", HttpMethod.Post);
        Assert.Contains("AMOUNT_MISMATCH", checkout);
        Assert.Contains("FEE_APPROVAL_REQUIRED", checkout);

        var walkIn = document.Paths["/api/v1/hospital-bookings/bookings/walk-in"].Operations![HttpMethod.Post];
        Assert.Contains("HospitalFrontDeskWrite", walkIn.Description);
        Assert.Contains("Reception", walkIn.Description);
        Assert.Contains(walkIn.Parameters!, p => p.Name == "Idempotency-Key");
        Assert.DoesNotContain(document.Paths["/api/v1/core/auth/login"].Operations![HttpMethod.Post].Parameters ?? [], p => p.Name == "Idempotency-Key");

        Assert.Contains("/api/v1/hospital-bookings/bookings/{id}/receipt.pdf", document.Paths.Keys);
        Assert.Contains("/api/v1/hospital-bookings/visits/{visitId}/prescription/print", document.Paths.Keys);

        var schemas = document.Components!.Schemas!;
        var loginRequest = Assert.IsType<OpenApiSchema>(schemas["LoginRequest"]);
        Assert.NotNull(loginRequest.Example);
        var error = Assert.IsType<OpenApiSchema>(schemas["ErrorResponse"]);
        Assert.Contains("code", error.Example!.ToJsonString());
    }

    [Fact]
    public void ErrorCatalog_CoversEveryCodeInTheSource_AndTheDocumentListsEveryCatalogCode()
    {
        var root = RepositoryRoot();
        var known = ErrorCatalog.Entries.Select(e => e.Code).ToHashSet();
        Assert.Equal(known.Count, ErrorCatalog.Entries.Count);
        Assert.All(known, code => Assert.Matches("^[A-Z][A-Z0-9]*(_[A-Z0-9]+)*$", code));

        var patterns = new[]
        {
            CodeArgument(), DomainExceptionCode(), ValidatorCode(), RangeConstant(), PositionalCode()
        };
        var missing = new SortedSet<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "backend", "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}"))
                continue;

            var text = File.ReadAllText(file);
            foreach (var match in patterns.SelectMany(p => p.Matches(text).Cast<Match>()))
            {
                var code = match.Groups[1].Value;
                if (!known.Contains(code))
                    missing.Add(code);
            }
        }

        Assert.Empty(missing);

        var catalogDocument = File.ReadAllText(Path.Combine(root, "docs", "API_Error_Catalog.md"));
        foreach (var entry in ErrorCatalog.Entries)
        {
            var row = $"| `{entry.Code}` | {string.Join(", ", entry.Statuses)} |";
            Assert.True(catalogDocument.Contains(row, StringComparison.Ordinal), $"docs/API_Error_Catalog.md is missing the row '{row}'");
        }
    }

    [Fact]
    public async Task QueueTicketAndReceipt_AreAvailableAsJsonWithThermalLayout_AndAsPdf_ToTheRightCallersOnly()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var otherTenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var otherPatient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        var basePath = $"/api/v1/hospital-bookings/bookings/{booking.Id}";

        var ticket = await patient.Client.GetFromJsonAsync<PrintableDocument>($"{basePath}/queue-ticket", TestAuthHelper.JsonOptions);
        Assert.NotNull(ticket);
        Assert.Equal("QueueTicket", ticket.DocumentType);
        Assert.Equal(booking.BookingNumber, ticket.DocumentNumber);
        Assert.Equal(48, ticket.ThermalColumns);
        Assert.NotEmpty(ticket.ThermalLines);
        Assert.All(ticket.ThermalLines, l => Assert.True(l.Text.Length <= 48));
        Assert.Contains(ticket.ThermalLines, l => l.Text.Contains("Batch3 Patient"));
        Assert.Contains(ticket.Sections.SelectMany(x => x.Fields), f => f.Label == "Queue number");

        var narrow = await tenant.Reception.Client.GetFromJsonAsync<PrintableDocument>($"{basePath}/queue-ticket?columns=32", TestAuthHelper.JsonOptions);
        Assert.Equal(32, narrow!.ThermalColumns);
        Assert.All(narrow.ThermalLines, l => Assert.True(l.Text.Length <= 32));
        var clamped = await tenant.Reception.Client.GetFromJsonAsync<PrintableDocument>($"{basePath}/queue-ticket?columns=5", TestAuthHelper.JsonOptions);
        Assert.Equal(PrintableDocumentBuilder.MinThermalColumns, clamped!.ThermalColumns);

        var ticketPdf = await patient.Client.GetAsync($"{basePath}/queue-ticket.pdf");
        await AssertPdfAsync(ticketPdf);

        var receipt = await patient.Client.GetFromJsonAsync<PrintableDocument>($"{basePath}/receipt", TestAuthHelper.JsonOptions);
        Assert.Equal("Receipt", receipt!.DocumentType);
        Assert.Contains(receipt.Sections.SelectMany(x => x.Fields), f => f.Label == "Amount paid" && f.Value.StartsWith("120.00 "));
        await AssertPdfAsync(await tenant.Reception.Client.GetAsync($"{basePath}/receipt.pdf"));
        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.GetAsync($"{basePath}/receipt")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await otherPatient.Client.GetAsync($"{basePath}/queue-ticket")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherPatient.Client.GetAsync($"{basePath}/receipt.pdf")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await otherTenant.Reception.Client.GetAsync($"{basePath}/queue-ticket"), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await otherTenant.TenantAdmin.Client.GetAsync($"{basePath}/receipt.pdf"), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Doctor.Client.GetAsync($"{basePath}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.GetAsync($"{basePath}/queue-ticket")).StatusCode);

        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await superAdmin.GetAsync($"{basePath}/queue-ticket")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await superAdmin.GetAsync($"{basePath}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Root.GetAsync($"{basePath}/queue-ticket")).StatusCode);
    }

    [Fact]
    public async Task Receipt_IsRefusedForAnUnpaidHold()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);

        var hold = await patient.Client.PostAsync($"/api/hospital-bookings/schedules/slots/{slots[0].Id}/hold", null);
        Assert.Equal(HttpStatusCode.OK, hold.StatusCode);
        var list = await patient.Client.GetAsync("/api/hospital-bookings/bookings?pageNumber=1&pageSize=20");
        Assert.True(list.IsSuccessStatusCode, await list.Content.ReadAsStringAsync());
        var pending = await list.Content.ReadFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<BookingResponse>>(TestAuthHelper.JsonOptions);
        var held = Assert.Single(pending!.Items, b => b.ScheduleSlotId == slots[0].Id);

        await ScenarioHelper.AssertErrorAsync(await patient.Client.GetAsync($"/api/hospital-bookings/bookings/{held.Id}/receipt"), HttpStatusCode.Conflict, "RECEIPT_NOT_AVAILABLE");
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.GetAsync($"/api/hospital-bookings/bookings/{held.Id}/queue-ticket")).StatusCode);
    }

    [Fact]
    public async Task VisitReportAndPrescription_AreAvailableAsJsonAndPdf_ToTheTreatingDoctorAndThePatientOnly()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var otherPatient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{booking.Id}/check-in", null)).StatusCode);

        var visitRes = await tenant.Doctor.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/visit",
            new CompleteVisitRequest("Tension headache", "Headache", "Rest and fluids", null, null, null,
                [new PrescriptionItemInput("Paracetamol 500mg", "1 tablet", "Every 8 hours", "3 days", "After food")], "G44.2"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, visitRes.StatusCode);
        var visit = (await visitRes.Content.ReadFromJsonAsync<ClinicalVisitResponse>(TestAuthHelper.JsonOptions))!;
        var visitPath = $"/api/v1/hospital-bookings/visits/{visit.Id}";

        var prescription = await patient.Client.GetFromJsonAsync<PrintableDocument>($"{visitPath}/prescription/print?columns=40", TestAuthHelper.JsonOptions);
        Assert.Equal("Prescription", prescription!.DocumentType);
        Assert.Equal(40, prescription.ThermalColumns);
        Assert.Contains(prescription.Sections.SelectMany(x => x.Fields), f => f.Label == "Paracetamol 500mg" && f.Value.Contains("1 tablet"));
        await AssertPdfAsync(await tenant.Doctor.Client.GetAsync($"{visitPath}/prescription/print.pdf"));
        await AssertPdfAsync(await patient.Client.GetAsync($"{visitPath}/print.pdf"));
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.GetAsync($"{visitPath}/print")).StatusCode);

        // The visit report and prescription are clinical: nobody else reads them, and staff reads are audited like the JSON print
        Assert.Equal(HttpStatusCode.Forbidden, (await otherPatient.Client.GetAsync($"{visitPath}/print.pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherPatient.Client.GetAsync($"{visitPath}/prescription/print")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Reception.Client.GetAsync($"{visitPath}/prescription/print")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.TenantAdmin.Client.GetAsync($"{visitPath}/print.pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tenant.Nurse.Client.GetAsync($"{visitPath}/prescription/print.pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tenant.SecondDoctor.Client.GetAsync($"{visitPath}/prescription/print")).StatusCode);
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await superAdmin.GetAsync($"{visitPath}/print.pdf")).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<Erp.Modules.Core.Data.CoreDbContext>();
        Assert.True(coreDb.AuditLogs.Any(a => a.EntityId == visit.Id.ToString() && a.ActionType == Erp.Modules.Core.Enums.AuditActionType.PrintVisitPrescription && a.UserId == tenant.Doctor.UserId));
    }

    [Fact]
    public void PdfWriter_ProducesAStructurallyValidDocument_AndNeverBreaksOnSpecialCharacters()
    {
        var sections = new List<PrintSection>
        {
            new("Items", Enumerable.Range(0, 120).Select(i => new PrintField($"Item {i} (a) \\ b", "Value with arabic مرحبا and a long sentence that must wrap across the page width because it is lengthy")).ToList())
        };
        var document = PrintableDocumentBuilder.Create("Test", "T-1", "Test document", DateTimeOffset.UtcNow, "Clinic (Main)", "1 Street", "+20100", sections, "Footer", 48);
        var bytes = SimplePdfWriter.Render(document);
        var text = Encoding.Latin1.GetString(bytes);

        Assert.StartsWith("%PDF-1.4", text);
        Assert.EndsWith("%%EOF\n", text);
        var pageCount = Regex.Matches(text, "/Type /Page /Parent").Count;
        Assert.True(pageCount > 1);
        Assert.Contains($"/Count {pageCount}", text);
        Assert.DoesNotContain('م', text);

        var xref = int.Parse(Regex.Match(text, @"startxref\n(\d+)").Groups[1].Value);
        Assert.StartsWith("xref", text[xref..]);
        foreach (Match entry in Regex.Matches(text, @"(\d{10}) 00000 n"))
            Assert.Matches(@"^\d+ 0 obj", text[int.Parse(entry.Groups[1].Value)..]);
    }

    private static async Task AssertPdfAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(".pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 300);
        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(bytes, 0, 5));
        Assert.EndsWith("%%EOF\n", Encoding.Latin1.GetString(bytes));
    }

    private static async Task<HttpResponseMessage> PostWithKeyAsync<T>(HttpClient client, string path, T body, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, options: TestAuthHelper.JsonOptions) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "backend", "src", "Erp.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [GeneratedRegex(@"code:\s*""([A-Z][A-Z0-9_]+)""")]
    private static partial Regex CodeArgument();

    [GeneratedRegex(@"DomainException\(\s*""([A-Z][A-Z0-9_]+)""")]
    private static partial Regex DomainExceptionCode();

    [GeneratedRegex(@"WithErrorCode\(""([A-Z][A-Z0-9_]+)""")]
    private static partial Regex ValidatorCode();

    [GeneratedRegex(@"RangeCode\s*=\s*""([A-Z][A-Z0-9_]+)""")]
    private static partial Regex RangeConstant();

    [GeneratedRegex(@"new ErrorResponse\(\s*false,\s*[\w.]+,\s*""([A-Z][A-Z0-9_]+)""")]
    private static partial Regex PositionalCode();
}
