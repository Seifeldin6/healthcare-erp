import 'dart:convert';

import 'package:healthcare_app/features/patient_profile/domain/entities/clinical_summary_entity.dart';
import 'package:json_annotation/json_annotation.dart';

part 'update_clinical_summary_request_model.g.dart';

@JsonSerializable(createFactory: false)
class UpdateClinicalSummaryRequestModel {
  final String allergiesJson;
  final String chronicConditionsJson;
  final String activeMedicationsJson;
  final String majorSurgeriesJson;
  final String activeHerbalPrescriptionsJson;

  const UpdateClinicalSummaryRequestModel({
    required this.allergiesJson,
    required this.chronicConditionsJson,
    required this.activeMedicationsJson,
    required this.majorSurgeriesJson,
    required this.activeHerbalPrescriptionsJson,
  });

  factory UpdateClinicalSummaryRequestModel.fromEntity(
    ClinicalSummaryEntity entity,
  ) {
    return UpdateClinicalSummaryRequestModel(
      allergiesJson: jsonEncode(entity.allergies),
      chronicConditionsJson: jsonEncode(entity.chronicConditions),
      activeMedicationsJson: jsonEncode(entity.activeMedications),
      majorSurgeriesJson: jsonEncode(entity.majorSurgeries),
      activeHerbalPrescriptionsJson:
          jsonEncode(entity.activeHerbalPrescriptions),
    );
  }

  Map<String, dynamic> toJson() =>
      _$UpdateClinicalSummaryRequestModelToJson(this);
}