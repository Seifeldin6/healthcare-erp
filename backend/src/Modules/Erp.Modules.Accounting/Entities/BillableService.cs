using Erp.SharedKernel.Entities;

namespace Erp.Modules.Accounting.Entities;

// Tenant catalog entry (reference data). Code, service type and the examination qualifiers define what the service is and
// never change; a different service gets a new code.
public class BillableService : BaseEntity
{
    public Guid TenantId { get; private set; }
    public string ServiceType { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? NameAr { get; private set; }
    public BillingUnit Unit { get; private set; }
    public Guid? DoctorUserId { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public string? TaxCategory { get; private set; }
    public bool IsActive { get; private set; } = true;

    private BillableService() { }

    public static BillableService Create(
        Guid? id,
        Guid tenantId,
        string serviceType,
        string code,
        string name,
        string? nameAr,
        BillingUnit unit,
        Guid? doctorUserId,
        Guid? departmentId,
        string? taxCategory,
        Guid createdByUserId)
    {
        var service = new BillableService
        {
            TenantId = tenantId,
            ServiceType = serviceType,
            Code = NormalizeCode(code),
            Name = name.Trim(),
            NameAr = string.IsNullOrWhiteSpace(nameAr) ? null : nameAr.Trim(),
            Unit = unit,
            DoctorUserId = doctorUserId,
            DepartmentId = departmentId,
            TaxCategory = string.IsNullOrWhiteSpace(taxCategory) ? null : taxCategory.Trim(),
            IsActive = true,
            CreatedBy = createdByUserId.ToString()
        };
        if (id is { } clientId)
            service.Id = clientId;
        return service;
    }

    public void Update(string name, string? nameAr, BillingUnit unit, string? taxCategory, bool isActive, Guid byUserId, DateTimeOffset now)
    {
        Name = name.Trim();
        NameAr = string.IsNullOrWhiteSpace(nameAr) ? null : nameAr.Trim();
        Unit = unit;
        TaxCategory = string.IsNullOrWhiteSpace(taxCategory) ? null : taxCategory.Trim();
        IsActive = isActive;
        UpdatedBy = byUserId.ToString();
        UpdatedAt = now;
    }

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
}
