import 'package:healthcare_app/features/consultations/domain/entities/payment_receipt_entity.dart';

class PaymentReceiptModel extends PaymentReceiptEntity {
  const PaymentReceiptModel({
    required super.paymentId,
    required super.status,
    required super.transactionId,
    required super.paidAt,
  });

  /// The key lookup ignores letter case, so it works with any JSON casing.
  factory PaymentReceiptModel.fromJson(Map<dynamic, dynamic> json) {
    final map = <String, Object?>{
      for (final entry in json.entries)
        entry.key.toString().toLowerCase(): entry.value,
    };
    return PaymentReceiptModel(
      paymentId: map['paymentid']?.toString() ?? '',
      status: map['status']?.toString() ?? 'Paid',
      transactionId: map['gatewaytransactionid']?.toString(),
      paidAt: DateTime.now(),
    );
  }
}
