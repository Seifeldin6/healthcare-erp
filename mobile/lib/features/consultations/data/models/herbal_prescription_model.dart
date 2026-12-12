import 'dart:convert';

import 'package:healthcare_app/features/consultations/domain/entities/herbal_prescription_entity.dart';

Map<String, Object?> _lowerKeys(Map<dynamic, dynamic> json) {
  return <String, Object?>{
    for (final entry in json.entries)
      entry.key.toString().toLowerCase(): entry.value,
  };
}

String? _text(Object? value) {
  final text = value?.toString().trim();
  return (text == null || text.isEmpty) ? null : text;
}

class PrescribedHerbModel extends PrescribedHerbEntity {
  const PrescribedHerbModel({
    required super.name,
    required super.dosage,
    required super.preparation,
    required super.frequency,
    required super.duration,
  });

  /// One prescription item. The key lookup ignores letter case.
  factory PrescribedHerbModel.fromJson(Map<dynamic, dynamic> json) {
    final map = _lowerKeys(json);
    return PrescribedHerbModel(
      name: _text(map['name']) ?? _text(map['herbname']) ?? '',
      dosage: _text(map['dosage']) ?? '',
      preparation:
          _text(map['instructions']) ??
          _text(map['preparationinstructions']) ??
          '',
      frequency: _text(map['frequency']),
      duration: _text(map['duration']) ?? _text(map['durationdays']),
    );
  }
}

class HerbalPrescriptionModel extends HerbalPrescriptionEntity {
  const HerbalPrescriptionModel({
    required super.id,
    required super.number,
    required super.diagnosis,
    required super.herbs,
    required super.interactionWarnings,
    required super.lifestyleInstructions,
    required super.durationDays,
    required super.issuedAtUtc,
  });

  factory HerbalPrescriptionModel.fromJson(Map<dynamic, dynamic> json) {
    final map = _lowerKeys(json);
    final issuedAt = map['issuedatutc'];
    return HerbalPrescriptionModel(
      id: map['id']?.toString() ?? '',
      number: _text(map['prescriptionnumber']) ?? '',
      diagnosis: _text(map['clinicaldiagnosissummary']),
      herbs: _parseHerbs(map['items'] ?? map['prescribedherbsjson']),
      interactionWarnings:
          _text(map['interactionwarnings']) ??
          _text(map['drugherbinteractionwarnings']),
      lifestyleInstructions: _text(map['dietaryandlifestyleinstructions']),
      durationDays: (map['durationdays'] as num?)?.toInt() ?? 0,
      issuedAtUtc: issuedAt is String ? DateTime.tryParse(issuedAt) : null,
    );
  }

  static List<PrescribedHerbModel> _parseHerbs(Object? raw) {
    try {
      final decoded = raw is String ? jsonDecode(raw) : raw;
      if (decoded is List) {
        return decoded
            .whereType<Map>()
            .map(PrescribedHerbModel.fromJson)
            .toList();
      }
    } catch (_) {
      // A malformed list just shows no items.
    }
    return const [];
  }
}
