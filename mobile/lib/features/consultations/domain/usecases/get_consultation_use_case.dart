import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultation_repo.dart';

class GetConsultationUseCase {
  final ConsultationRepo _consultationRepo;

  GetConsultationUseCase(this._consultationRepo);

  Future<ApiResult<ConsultationEntity>> call(String id) {
    return _consultationRepo.getConsultation(id);
  }
}
