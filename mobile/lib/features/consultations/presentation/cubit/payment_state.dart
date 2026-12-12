import 'package:healthcare_app/features/consultations/domain/entities/payment_receipt_entity.dart';

enum PaymentStatus { idle, paying, success, failure }

class PaymentState {
  final PaymentStatus status;
  final PaymentReceiptEntity? receipt;
  final String? errorMessage;

  /// When the last attempt was made (shown on the failure screen).
  final DateTime? attemptedAt;

  const PaymentState({
    this.status = PaymentStatus.idle,
    this.receipt,
    this.errorMessage,
    this.attemptedAt,
  });

  bool get isPaying => status == PaymentStatus.paying;
}
