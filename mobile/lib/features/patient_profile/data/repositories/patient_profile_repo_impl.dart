import 'package:healthcare_app/core/networking/api_error_handler.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/patient_profile/data/datasources/patient_remote_data_source.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/patient_clinical_profile.dart';
import 'package:healthcare_app/features/patient_profile/domain/repositories/patient_profile_repo.dart';

class PatientProfileRepoImpl implements PatientProfileRepo {
  final PatientRemoteDataSource _remoteDataSource;

  PatientProfileRepoImpl(this._remoteDataSource);

  @override
  Future<ApiResult<PatientClinicalProfileEntity>>
  getPatientClinicalProfile() async {
    try {
      final response = await _remoteDataSource.getMyClinicalSummary();
      return ApiResult.success(response.toEntity());
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }
}
