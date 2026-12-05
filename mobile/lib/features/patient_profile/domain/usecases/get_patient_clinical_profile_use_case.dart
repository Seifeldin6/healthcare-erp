import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/patient_clinical_profile.dart';
import 'package:healthcare_app/features/patient_profile/domain/repositories/patient_profile_repo.dart';

class GetPatientClinicalProfileUseCase {
  final PatientProfileRepo _patientProfileRepo;

  GetPatientClinicalProfileUseCase(this._patientProfileRepo);

  Future<ApiResult<PatientClinicalProfileEntity>> call() {
    return _patientProfileRepo.getPatientClinicalProfile();
  }
}
