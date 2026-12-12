namespace Erp.Modules.Accounting.Entities;

public enum BillingUnit
{
    PerVisit,
    PerDay,
    PerProcedure,
    PerUnit,
    PerDose
}

public enum PriceListKind
{
    SelfPay,
    Payer
}

public enum PriceListStatus
{
    Active,
    Archived
}

public enum PayerType
{
    Insurance,
    Corporate,
    Government
}

public enum ChargeItemStatus
{
    Active,
    Voided
}

public enum AccountEntryType
{
    Deposit,
    DepositRefund
}
