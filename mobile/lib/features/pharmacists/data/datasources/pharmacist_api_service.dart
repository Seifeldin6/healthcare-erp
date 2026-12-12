import 'package:dio/dio.dart';
import 'package:healthcare_app/core/networking/api_constants.dart';
import 'package:healthcare_app/features/pharmacists/data/models/pharmacist_models.dart';

/// Plain Dio calls (no code generation), so nothing needs build_runner.
class PharmacistApiService {
  final Dio _dio;

  PharmacistApiService(this._dio);

  /// GET /api/consultations/consultants
  ///
  /// The consultants endpoint serves pharmacists, doctors and specialists, so
  /// this screen asks for pharmacists only. A null [specialization] means all
  /// pharmacists.
  Future<PagedPharmacistsModel> getPharmacists(
    int pageNumber,
    int pageSize,
    String? specialization,
  ) async {
    final response = await _dio.get<dynamic>(
      '${ApiConstants.baseUrl}${ApiConstants.consultants}',
      queryParameters: <String, dynamic>{
        'pageNumber': pageNumber,
        'pageSize': pageSize,
        'consultantType': 'Pharmacist',
        'specialization': ?specialization,
      },
    );
    return PagedPharmacistsModel.fromJson(
      Map<String, dynamic>.from(response.data as Map),
    );
  }
}
