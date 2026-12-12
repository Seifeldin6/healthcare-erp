namespace Erp.SharedKernel.Billing;

// Code null asks for any service of the type that fits the qualifiers (an examination by doctor and department); a code
// names one service of the tenant's catalog (a room type code for stays). AtUtc null means now.
public sealed record PriceQuery(
    Guid TenantId,
    Guid? BranchId,
    string ServiceType,
    string? Code = null,
    Guid? DoctorUserId = null,
    Guid? DepartmentId = null,
    Guid? PayerId = null,
    DateTimeOffset? AtUtc = null);

public sealed record PriceQuote(
    Guid PriceListItemId,
    Guid PriceListId,
    Guid BillableServiceId,
    string ServiceType,
    string Code,
    string Name,
    string Unit,
    decimal UnitPrice,
    string Currency,
    bool IsPayerPrice,
    Guid? PayerId);

// Implemented by the Accounting module. Resolution order: the payer's default list for the branch, the payer's tenant-wide
// default list, the self-pay default list for the branch, the tenant-wide self-pay default list; the first list with a
// fitting item wins, and inside it the most specific item (doctor and department, doctor, department, neither).
public interface IPriceListReader
{
    Task<PriceQuote?> GetPriceAsync(PriceQuery query, CancellationToken ct = default);

    Task<IReadOnlyList<PriceQuote?>> GetPricesAsync(IReadOnlyList<PriceQuery> queries, CancellationToken ct = default);

    Task<bool> PayerExistsAsync(Guid tenantId, Guid payerId, CancellationToken ct = default);
}
