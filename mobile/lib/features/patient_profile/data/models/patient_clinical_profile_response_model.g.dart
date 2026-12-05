// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'patient_clinical_profile_response_model.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PatientClinicalProfileResponseModel
_$PatientClinicalProfileResponseModelFromJson(Map<String, dynamic> json) =>
    PatientClinicalProfileResponseModel(
      patient: PatientProfileModel.fromJson(
        json['patient'] as Map<String, dynamic>,
      ),
      clinicalSummary: json['clinicalSummary'] == null
          ? null
          : ClinicalSummaryModel.fromJson(
              json['clinicalSummary'] as Map<String, dynamic>,
            ),
    );

Map<String, dynamic> _$PatientClinicalProfileResponseModelToJson(
  PatientClinicalProfileResponseModel instance,
) => <String, dynamic>{
  'patient': instance.patient,
  'clinicalSummary': instance.clinicalSummary,
};
