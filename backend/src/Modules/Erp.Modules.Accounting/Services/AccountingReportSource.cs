using Erp.Modules.Accounting.Data;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Reporting;

namespace Erp.Modules.Accounting.Services;

// Report catalog of the Accounting foundation. It belongs to the HospitalBookings package (every provider tenant prices
// its services), so the engine gates it by that module. Accrual basis: a charge counts when the service was rendered;
// voided items are reported apart and never subtracted from another period. Labels are identifiers where the name lives
// in another module (branch, department, doctor), because a report never joins another module's schema.
public sealed class AccountingReportSource : SqlReportSource<AccountingDbContext>
{
    public const string Charges = "billing.charges";

    public AccountingReportSource(IReportingDbContextFactory<AccountingDbContext> factory)
        : base(factory)
    {
    }

    protected override IReadOnlyList<SqlReportSpec> Specs => All;

    private static readonly IReadOnlyList<SqlReportSpec> All =
    [
        new SqlReportSpec
        {
            Key = Charges,
            Module = ModuleNames.HospitalBookings,
            Title = "Charges rendered",
            Description = "Billable services rendered (accrual basis): count, quantity and gross amount of active items, and voided items, by service type, branch, department or ward, doctor, payer, price source or time.",
            RoleScopes = new Dictionary<string, ReportScope> { [Roles.TenantAdmin] = ReportScope.Tenant },
            PrivacyClass = ReportPrivacyClass.Financial,
            DateBasis = "Time the service was rendered.",
            Dimensions =
            [
                new("serviceType", "Service type", "c.\"ServiceType\""),
                new("branch", "Branch", "c.\"BranchId\""),
                new("serviceUnit", "Department or ward", "c.\"ServiceUnitId\""),
                new("doctor", "Performed by", "c.\"PerformedByUserId\""),
                new("payer", "Payer", "c.\"PayerId\"", "COALESCE(p.\"Name\", 'Self-pay')"),
                new("priceSource", "Price source", "COALESCE(c.\"PriceSource\", 'NotRecorded')"),
                new("settlement", "Settlement", "c.\"SettlementStatus\""),
                new("encounterType", "Encounter type", "c.\"EncounterType\"")
            ],
            Measures =
            [
                new("charges", "Charges", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Active')"),
                new("quantity", "Quantity", ReportValueKind.Count, "COALESCE(SUM(quantity) FILTER (WHERE status = 'Active'), 0)"),
                new("gross", "Gross amount", ReportValueKind.Money, "COALESCE(SUM(amount) FILTER (WHERE status = 'Active'), 0)", Definition: "Line totals of active items (quantity times unit price)."),
                new("unpriced", "Unpriced items", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Active' AND price_source = 'Unpriced')"),
                new("overrides", "Fee overrides", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Active' AND price_source = 'Override')"),
                new("voided", "Voided items", ReportValueKind.Count, "COUNT(*) FILTER (WHERE status = 'Voided')"),
                new("voidedAmount", "Voided amount", ReportValueKind.Money, "COALESCE(SUM(amount) FILTER (WHERE status = 'Voided'), 0)")
            ],
            Filters =
            [
                new("serviceType", "Service type", ReportFilterType.Choice, "c.\"ServiceType\" = {0}", ChargeableServiceTypes.All),
                new("branchId", "Branch", ReportFilterType.Guid, "c.\"BranchId\" = {0}"),
                new("payerId", "Payer", ReportFilterType.Guid, "c.\"PayerId\" = {0}"),
                new("priceSource", "Price source", ReportFilterType.Choice, "c.\"PriceSource\" = {0}", ChargePriceSources.All),
                new("encounterType", "Encounter type", ReportFilterType.Choice, "c.\"EncounterType\" = {0}", EncounterTypes.All)
            ],
            DefaultGroupBy = ["serviceType"],
            DefaultMeasures = ["charges", "quantity", "gross", "voided"],
            DrillDown =
            [
                new("chargeItemId", "Charge item id", "c.\"Id\""),
                new("renderedAtUtc", "Rendered at (UTC)", "c.\"RenderedAtUtc\""),
                new("serviceType", "Service type", "c.\"ServiceType\""),
                new("encounterType", "Encounter type", "c.\"EncounterType\""),
                new("quantity", "Quantity", "c.\"Quantity\""),
                new("unitPrice", "Unit price", "c.\"UnitPrice\""),
                new("amount", "Amount", "c.\"Amount\""),
                new("priceSource", "Price source", "c.\"PriceSource\""),
                new("status", "Status", "c.\"Status\"")
            ],
            FromSql = """
                accounting.charge_items c
                LEFT JOIN accounting.payers p ON p."Id" = c."PayerId"
                """,
            TimestampSql = "c.\"RenderedAtUtc\"",
            TenantSql = "c.\"TenantId\"",
            Columns =
            [
                new("status", "c.\"Status\""),
                new("quantity", "c.\"Quantity\""),
                new("amount", "c.\"Amount\""),
                new("price_source", "c.\"PriceSource\"")
            ]
        }
    ];
}
