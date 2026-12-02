import 'dart:convert';

import 'package:healthcare_app/features/patient_profile/domain/entities/clinical_summary_entity.dart';
import 'package:json_annotation/json_annotation.dart';

part 'clinical_summary_model.g.dart';

@JsonSerializable()
class ClinicalSummaryModel {
  final String id;
  final String patientId;
  final String? allergiesJson;
  final String? chronicConditionsJson;
  final String? activeMedicationsJson;
  final String? activeHerbalPrescriptionsJson;
  final String? majorSurgeriesJson;
  final DateTime? lastUpdatedAtUtc;

  const ClinicalSummaryModel({
    required this.id,
    required this.patientId,
    this.allergiesJson,
    this.chronicConditionsJson,
    this.activeMedicationsJson,
    this.activeHerbalPrescriptionsJson,
    this.majorSurgeriesJson,
    this.lastUpdatedAtUtc,
  });

  factory ClinicalSummaryModel.fromJson(Map<String, dynamic> json) =>
      _$ClinicalSummaryModelFromJson(json);

  ClinicalSummaryEntity toEntity() => ClinicalSummaryEntity(
    id: id,
    patientId: patientId,
    allergies: _parseList(allergiesJson),
    chronicConditions: _parseList(chronicConditionsJson),
    activeMedications: _parseList(activeMedicationsJson),
    activeHerbalPrescriptions: _parseList(activeHerbalPrescriptionsJson),
    majorSurgeries: _parseList(majorSurgeriesJson),
    lastUpdatedAtUtc: lastUpdatedAtUtc,
  );

  static List<String> _parseList(String? raw) {
    if (raw == null || raw.trim().isEmpty) return const [];
    try {
      final decoded = jsonDecode(raw);
      if (decoded is List) return decoded.map((e) => e.toString()).toList();
    } catch (_) {
      return [raw];
    }
    return const [];
  }
}
