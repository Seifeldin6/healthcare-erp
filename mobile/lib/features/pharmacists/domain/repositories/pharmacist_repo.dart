import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';

abstract class PharmacistRepo {
  Future<ApiResult<PagedPharmacistsEntity>> getPharmacists({
    required int pageNumber,
    required int pageSize,
    String? specialization,
  });
}
