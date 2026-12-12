import 'package:healthcare_app/core/networking/api_error_handler.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/pharmacists/data/datasources/pharmacist_api_service.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/features/pharmacists/domain/repositories/pharmacist_repo.dart';

class PharmacistRepoImpl implements PharmacistRepo {
  final PharmacistApiService _apiService;

  PharmacistRepoImpl(this._apiService);

  @override
  Future<ApiResult<PagedPharmacistsEntity>> getPharmacists({
    required int pageNumber,
    required int pageSize,
    String? specialization,
  }) async {
    try {
      final response = await _apiService.getPharmacists(
        pageNumber,
        pageSize,
        specialization,
      );
      return ApiResult.success(response);
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }
}
