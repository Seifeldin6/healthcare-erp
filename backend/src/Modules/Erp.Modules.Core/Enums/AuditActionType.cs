namespace Erp.Modules.Core.Enums;

public enum AuditActionType
{
    Create,
    Update,
    SoftDelete,
    AccessClinicalSummary,
    CreateSuperAdmin,
    UpdateSuperAdminStatus,
    CreateTenant,
    UpdateTenantSubscription,
    CreateUser,
    UpdateUserStatus,
    CreateConsultant,
    UpdateConsultantSubscription,
    UpdateHospitalSettings,
    CancelConsultation,
    CancelHospitalBooking,
    ApproveRefund,
    PaymentRequiresManualReview,
    NoRefundCancellation
}
