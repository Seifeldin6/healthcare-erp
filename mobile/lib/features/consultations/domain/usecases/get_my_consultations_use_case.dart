import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultation_repo.dart';

class GetMyConsultationsUseCase {
  final ConsultationRepo _consultationRepo;

  GetMyConsultationsUseCase(this._consultationRepo);

  Future<ApiResult<PagedConsultationsEntity>> call({
    required int pageNumber,
    required int pageSize,
  }) {
    return _consultationRepo.getMyConsultations(
      pageNumber: pageNumber,
      pageSize: pageSize,
    );
  }
}
