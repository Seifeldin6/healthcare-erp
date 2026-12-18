namespace Erp.SharedKernel.Interfaces;

// The tenant's letterhead for printed documents (receipts, tickets, visit reports). LogoUrl is a short-lived signed link
// to a Ready image in the tenant's storage partition; clients download it again instead of storing it.
public sealed record TenantLetterhead(
    Guid TenantId,
    string DisplayName,
    string? LegalName,
    string? Address,
    string? Phone,
    string? Email,
    string? TaxRegistrationNumber,
    string? CommercialRegistrationNumber,
    string? FooterText,
    Guid? LogoFileId,
    string? LogoUrl,
    DateTimeOffset? LogoUrlExpiresAtUtc,
    bool IsConfigured = false);

public interface ITenantBrandingReader
{
    // Null when the tenant does not exist. A tenant that never set a letterhead gets its name and empty fields.
    Task<TenantLetterhead?> GetLetterheadAsync(Guid tenantId, bool includeLogoLink, CancellationToken ct = default);
}
