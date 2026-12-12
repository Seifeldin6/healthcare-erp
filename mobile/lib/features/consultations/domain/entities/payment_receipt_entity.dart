/// What the server returns after a successful payment.
class PaymentReceiptEntity {
  final String paymentId;
  final String status;
  final String? transactionId;

  /// When the app received the confirmation (the server does not send it).
  final DateTime paidAt;

  const PaymentReceiptEntity({
    required this.paymentId,
    required this.status,
    required this.transactionId,
    required this.paidAt,
  });
}
