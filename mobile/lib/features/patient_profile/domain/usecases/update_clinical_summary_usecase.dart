import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/clinical_summary_entity.dart';
import 'package:healthcare_app/features/patient_profile/domain/repositories/patient_profile_repo.dart';

class UpdateClinicalSummaryUseCase {
  final PatientProfileRepo _repo;

  UpdateClinicalSummaryUseCase(this._repo);

  Future<ApiResult<ClinicalSummaryEntity>> call(
    ClinicalSummaryEntity request,
  ) async {
    return await _repo.updatePatientClinicalProfile(request);
  }
}
