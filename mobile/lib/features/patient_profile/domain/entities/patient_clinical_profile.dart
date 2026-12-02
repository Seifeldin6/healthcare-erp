import 'clinical_summary_entity.dart';
import 'patient_profile_entity.dart';

class PatientClinicalProfileEntity {
  final PatientProfileEntity patient;
  final ClinicalSummaryEntity? clinicalSummary;

  const PatientClinicalProfileEntity({
    required this.patient,
    this.clinicalSummary,
  });

  PatientClinicalProfileEntity copyWith({
    PatientProfileEntity? patient,
    ClinicalSummaryEntity? clinicalSummary,
  }) {
    return PatientClinicalProfileEntity(
      patient: patient ?? this.patient,
      clinicalSummary: clinicalSummary ?? this.clinicalSummary,
    );
  }
}
