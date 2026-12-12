using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Erp.SharedKernel.Configuration;

public static class DatabaseConnection
{
    // The committed connection string carries no password; Database:Password (environment or user-secrets) supplies it.
    // Shared by the API and the media worker.
    public static void ApplyPassword(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        var password = configuration["Database:Password"];
        if (string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrEmpty(password))
            return;

        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (!string.IsNullOrEmpty(builder.Password))
            return;

        builder.Password = password;
        configuration["ConnectionStrings:DefaultConnection"] = builder.ConnectionString;
    }
}
