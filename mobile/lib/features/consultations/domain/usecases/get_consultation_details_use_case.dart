import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultations_repo.dart';

class GetConsultationDetailsUseCase {
  final ConsultationsRepo _repo;

  GetConsultationDetailsUseCase(this._repo);

  Future<ApiResult<ConsultationDetailsEntity>> call(String id) =>
      _repo.getConsultationById(id);
}