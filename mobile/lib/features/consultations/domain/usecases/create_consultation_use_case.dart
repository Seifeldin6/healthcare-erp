import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultation_repo.dart';

class CreateConsultationUseCase {
  final ConsultationRepo _consultationRepo;

  CreateConsultationUseCase(this._consultationRepo);

  Future<ApiResult<ConsultationEntity>> call({
    required String pharmacistProfileId,
    required String symptoms,
    required bool clinicalSummaryConsentGranted,
  }) {
    return _consultationRepo.createConsultation(
      pharmacistProfileId: pharmacistProfileId,
      symptoms: symptoms,
      clinicalSummaryConsentGranted: clinicalSummaryConsentGranted,
    );
  }
}
