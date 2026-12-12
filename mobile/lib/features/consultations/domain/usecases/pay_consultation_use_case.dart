import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/payment_receipt_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultation_repo.dart';

class PayConsultationUseCase {
  final ConsultationRepo _consultationRepo;

  PayConsultationUseCase(this._consultationRepo);

  Future<ApiResult<PaymentReceiptEntity>> call({
    required String consultationId,
    required double amount,
  }) {
    return _consultationRepo.payConsultation(
      consultationId: consultationId,
      amount: amount,
    );
  }
}
