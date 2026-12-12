import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultations_page_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultations_repo.dart';

class GetConsultationsUseCase {
  final ConsultationsRepo _repo;

  GetConsultationsUseCase(this._repo);

  Future<ApiResult<ConsultationsPageEntity>> call({
    required int pageNumber,
    required int pageSize,
  }) => _repo.getMyConsultations(pageNumber: pageNumber, pageSize: pageSize);
}
