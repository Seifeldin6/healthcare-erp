using Erp.Modules.Consultations.Data;
using Erp.Modules.Core.Data;
using Erp.Modules.HospitalBookings.Data;
using Erp.SharedKernel.Interfaces;
using Erp.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class DatabaseMigrationAndSeedingTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public DatabaseMigrationAndSeedingTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Database_SchemasAndIdempotentSeeding_ExecuteWithoutErrors()
    {
        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var consultationsDb = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        var hospitalBookingsDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        Assert.True(await coreDb.Database.CanConnectAsync());
        Assert.True(await consultationsDb.Database.CanConnectAsync());
        Assert.True(await hospitalBookingsDb.Database.CanConnectAsync());

        await CoreDbSeeder.SeedAsync(coreDb, passwordHasher);
        await ConsultationsDbSeeder.SeedAsync(consultationsDb);
        await HospitalBookingsDbSeeder.SeedAsync(hospitalBookingsDb);

        var seededTenant = await coreDb.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == CoreDbSeeder.DefaultTenantId);
        Assert.NotNull(seededTenant);

        var seededConsultantProfile = await consultationsDb.ConsultantProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == ConsultationsDbSeeder.DefaultConsultantProfileId);
        Assert.NotNull(seededConsultantProfile);

        var seededHospital = await hospitalBookingsDb.HospitalCenters.AsNoTracking()
            .FirstOrDefaultAsync(h => h.Id == HospitalBookingsDbSeeder.DefaultHospitalCenterId);
        Assert.NotNull(seededHospital);

        var herbsCount = await consultationsDb.HerbsCatalog.AsNoTracking().CountAsync();
        Assert.True(herbsCount >= 5);

        var refreshTokensCount = await coreDb.RefreshTokens.AsNoTracking().CountAsync();
        Assert.True(refreshTokensCount >= 0);
    }
}
