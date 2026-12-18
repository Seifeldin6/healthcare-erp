using System.Security.Cryptography;
using Erp.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Erp.Tests.Fixtures;

// Every test run gets its own database (HealthcareErp_test_{guid}), created from template0 before the host starts and
// dropped when the run ends, so tests never read or write the developer database.
public class ErpTestWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Not public meet.jit.si, which is refused outside Development (several tests start Production or Staging hosts).
    public const string DefaultVideoServerUrl = "https://video.erp-tests.example";

    // Server coordinates come from ERP_TEST_DB_CONNECTION, or from the API's own configuration
    // (appsettings.json, user-secrets, environment) with Database:Password; only host, port and credentials are used.
    public const string ServerConnectionVariable = "ERP_TEST_DB_CONNECTION";

    private readonly string _adminConnectionString;

    public ErpTestWebApplicationFactory()
    {
        var server = new NpgsqlConnectionStringBuilder(ResolveServerConnectionString());

        DatabaseName = $"HealthcareErp_test_{Guid.NewGuid():N}";
        server.Database = "postgres";
        server.Pooling = false;
        _adminConnectionString = server.ConnectionString;

        server.Database = DatabaseName;
        server.Pooling = true;
        ConnectionString = server.ConnectionString;
    }

    public string DatabaseName { get; }

    public string ConnectionString { get; }

    public string JwtKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public string FieldKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public string LookupHashKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public string VideoServerUrl => DefaultVideoServerUrl;

    public async Task InitializeAsync()
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{DatabaseName}\" TEMPLATE template0", connection);
        await command.ExecuteNonQueryAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();

        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        var testUploadsRoot = Path.Combine(Path.GetTempPath(), "healthcare-erp-test-uploads");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ConnectionString,
                ["Database:MigrateOnStartup"] = "true",
                // Tests deliver events through the immediate post-commit dispatch and drive retries explicitly, so
                // several test hosts sharing one database never compete for the same outbox messages.
                ["Outbox:BackgroundDispatchEnabled"] = "false",
                ["Outbox:RetentionEnabled"] = "false",
                ["Jwt:Key"] = JwtKey,
                ["Video:ServerUrl"] = DefaultVideoServerUrl,
                ["Jitsi:AppSecret"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
                ["RateLimiting:AuthPermitLimit"] = "1000",
                ["FileStorage:RootPath"] = testUploadsRoot,
                // Development hosts use the local storage adapter; hosts started as Production or Staging resolve the
                // S3 adapter, which needs complete settings but never connects during these tests.
                ["FileStorage:S3:ServiceUrl"] = "http://127.0.0.1:1",
                ["FileStorage:S3:AccessKey"] = "erp-tests",
                ["FileStorage:S3:SecretKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["FileStorage:S3:CreateBucketIfMissing"] = "false",
                // Many tests upload under the seeded consultant's partition within a minute; the limits themselves are
                // tested on a host with small values.
                ["Media:UploadRequestsPerMinutePerPartition"] = "100000",
                ["Media:UploadRequestsPerMinutePerUser"] = "100000",
                // One key for every host of the run (several hosts share the database), so payout accounts stay readable.
                ["Encryption:FieldKey"] = FieldKey,
                // National ids and passport numbers are searched through this keyed hash, shared by every host of the run.
                ["Encryption:LookupHashKey"] = LookupHashKey,
                // Tests drive the weekly payout run themselves, with chosen clocks.
                ["Payouts:BackgroundEnabled"] = "false",
                // Tests run the delivery worker and the idle session sweep themselves, so nothing sends or ends behind them.
                ["Notifications:BackgroundDeliveryEnabled"] = "false",
                ["Sessions:BackgroundEnabled"] = "false",
                // Tests run report schedules, exports and the purge themselves.
                ["Reporting:BackgroundEnabled"] = "false",
                // Tests run the appointment reminder sweep themselves.
                ["HospitalBookings:RemindersBackgroundEnabled"] = "false",
                // Tests run the legal version notifier themselves.
                ["Legal:NotificationsBackgroundEnabled"] = "false",
                // Every test client shares one address; the limit itself is tested on a host with a small value.
                ["RateLimiting:BookingLinkPermitLimit"] = "100000",
                ["RateLimiting:QueueDisplayPermitLimit"] = "100000",
                // The per-tenant API limit is tested with a plan of its own; scenario tenants keep this high default.
                ["RateLimiting:TenantRequestsPerMinute"] = "1000000",
                // Tests run the delivery retention themselves.
                ["Notifications:DeliveryRetentionEnabled"] = "false",
                // The shared database keeps the seeded legal placeholders as drafts, so tests of other features are not
                // blocked by pending acceptances; LegalTestWebApplicationFactory publishes them on its own database.
                ["Legal:PublishPlaceholdersInDevelopment"] = PublishLegalPlaceholders ? "true" : "false"
            });
        });
    }

    protected virtual bool PublishLegalPlaceholders => false;

    private static string ResolveServerConnectionString()
    {
        var explicitConnection = Environment.GetEnvironmentVariable(ServerConnectionVariable);
        if (!string.IsNullOrWhiteSpace(explicitConnection))
            return explicitConnection;

        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddUserSecrets<Program>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connection = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException($"Set {ServerConnectionVariable} or ConnectionStrings:DefaultConnection for the test database server."));
        if (string.IsNullOrEmpty(connection.Password) && configuration["Database:Password"] is { Length: > 0 } password)
            connection.Password = password;
        return connection.ConnectionString;
    }
}
