namespace Erp.SharedKernel.Interfaces;

// The running bill of an encounter as Accounting holds it, for modules that settle money against it (deposit refunds).
public interface IRunningBillReader
{
    // Active on-account charges of the encounter: owed by the patient until a final invoice settles them.
    Task<decimal> GetUnpaidOnAccountTotalAsync(Guid tenantId, string encounterType, Guid encounterId, CancellationToken ct);
}
