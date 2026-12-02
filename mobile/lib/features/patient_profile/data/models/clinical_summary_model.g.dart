// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'clinical_summary_model.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ClinicalSummaryModel _$ClinicalSummaryModelFromJson(
  Map<String, dynamic> json,
) => ClinicalSummaryModel(
  id: json['id'] as String,
  patientId: json['patientId'] as String,
  allergiesJson: json['allergiesJson'] as String?,
  chronicConditionsJson: json['chronicConditionsJson'] as String?,
  activeMedicationsJson: json['activeMedicationsJson'] as String?,
  activeHerbalPrescriptionsJson:
      json['activeHerbalPrescriptionsJson'] as String?,
  majorSurgeriesJson: json['majorSurgeriesJson'] as String?,
  lastUpdatedAtUtc: json['lastUpdatedAtUtc'] == null
      ? null
      : DateTime.parse(json['lastUpdatedAtUtc'] as String),
);

Map<String, dynamic> _$ClinicalSummaryModelToJson(
  ClinicalSummaryModel instance,
) => <String, dynamic>{
  'id': instance.id,
  'patientId': instance.patientId,
  'allergiesJson': instance.allergiesJson,
  'chronicConditionsJson': instance.chronicConditionsJson,
  'activeMedicationsJson': instance.activeMedicationsJson,
  'activeHerbalPrescriptionsJson': instance.activeHerbalPrescriptionsJson,
  'majorSurgeriesJson': instance.majorSurgeriesJson,
  'lastUpdatedAtUtc': instance.lastUpdatedAtUtc?.toIso8601String(),
};
