import 'package:healthcare_app/core/networking/api_error_handler.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/data/datasources/consultation_remote_data_source.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultations_page_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultations_repo.dart';

class ConsultationsRepoImpl implements ConsultationsRepo {
  final ConsultationApiService _apiService;

  ConsultationsRepoImpl(this._apiService);

  @override
  Future<ApiResult<ConsultationsPageEntity>> getMyConsultations({
    required int pageNumber,
    required int pageSize,
  }) async {
    try {
      final response = await _apiService.getMyConsultations(
        pageNumber,
        pageSize,
      );
      return ApiResult.success(response.toEntity());
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }

  @override
  Future<ApiResult<ConsultationDetailsEntity>> getConsultationById(
    String id,
  ) async {
    try {
      final response = await _apiService.getConsultationById(id);
      return ApiResult.success(response.toEntity());
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }
}

