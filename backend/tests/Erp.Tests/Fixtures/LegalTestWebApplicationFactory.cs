namespace Erp.Tests.Fixtures;

// Its own database (like every factory) with the seeded legal placeholders published, as a Development server has them,
// so acceptance, consent and history-sharing rules are exercised without affecting the shared test database.
public sealed class LegalTestWebApplicationFactory : ErpTestWebApplicationFactory
{
    protected override bool PublishLegalPlaceholders => true;
}
