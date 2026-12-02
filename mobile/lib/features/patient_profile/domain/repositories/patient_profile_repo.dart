import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/clinical_summary_entity.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/patient_clinical_profile.dart';

abstract class PatientProfileRepo {
  Future<ApiResult<PatientClinicalProfileEntity>> getPatientClinicalProfile();
  Future<ApiResult<ClinicalSummaryEntity>> updatePatientClinicalProfile(
    ClinicalSummaryEntity request,
  );
}
