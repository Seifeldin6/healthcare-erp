namespace Erp.Modules.HospitalBookings.Enums;

public enum BookingPaymentMethod
{
    OnlineGateway,
    Cash,
    Card,
    POS,

    // A free follow-up visit inside the doctor's follow-up window: nothing is charged and no gateway is called.
    FreeFollowUp
}
