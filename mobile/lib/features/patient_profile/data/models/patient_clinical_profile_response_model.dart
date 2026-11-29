import 'package:healthcare_app/features/patient_profile/data/models/clinical_summary_model.dart';
import 'package:healthcare_app/features/patient_profile/data/models/patient_profile_model.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/patient_clinical_profile.dart';
import 'package:json_annotation/json_annotation.dart';

part 'patient_clinical_profile_response_model.g.dart';

@JsonSerializable()
class PatientClinicalProfileResponseModel {
  final PatientProfileModel patient;
  final ClinicalSummaryModel? clinicalSummary;

  const PatientClinicalProfileResponseModel({
    required this.patient,
    this.clinicalSummary,
  });

  factory PatientClinicalProfileResponseModel.fromJson(
    Map<String, dynamic> json,
  ) => _$PatientClinicalProfileResponseModelFromJson(json);

  PatientClinicalProfileEntity toEntity() => PatientClinicalProfileEntity(
    patient: patient.toEntity(),
    clinicalSummary: clinicalSummary?.toEntity(),
  );
}
