import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/payment_receipt_entity.dart';

abstract class ConsultationRepo {
  Future<ApiResult<ConsultationEntity>> createConsultation({
    required String pharmacistProfileId,
    required String symptoms,
    required bool clinicalSummaryConsentGranted,
  });

  Future<ApiResult<ConsultationEntity>> getConsultation(String id);

  Future<ApiResult<PagedConsultationsEntity>> getMyConsultations({
    required int pageNumber,
    required int pageSize,
  });

  /// Mock payment of the agreed fee.
  Future<ApiResult<PaymentReceiptEntity>> payConsultation({
    required String consultationId,
    required double amount,
  });
}
