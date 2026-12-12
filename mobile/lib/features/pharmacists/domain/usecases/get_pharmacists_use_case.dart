import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/features/pharmacists/domain/repositories/pharmacist_repo.dart';

class GetPharmacistsUseCase {
  final PharmacistRepo _pharmacistRepo;

  GetPharmacistsUseCase(this._pharmacistRepo);

  Future<ApiResult<PagedPharmacistsEntity>> call({
    required int pageNumber,
    required int pageSize,
    String? specialization,
  }) {
    return _pharmacistRepo.getPharmacists(
      pageNumber: pageNumber,
      pageSize: pageSize,
      specialization: specialization,
    );
  }
}
