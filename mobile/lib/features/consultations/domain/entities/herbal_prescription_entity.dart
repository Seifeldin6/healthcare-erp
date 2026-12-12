class PrescribedHerbEntity {
  final String name;
  final String dosage;
  final String preparation;
  final String? frequency;

  /// Free text from the prescriber, for example "7 days".
  final String? duration;

  const PrescribedHerbEntity({
    required this.name,
    required this.dosage,
    required this.preparation,
    required this.frequency,
    required this.duration,
  });
}

class HerbalPrescriptionEntity {
  final String id;
  final String number;
  final String? diagnosis;
  final List<PrescribedHerbEntity> herbs;
  final String? interactionWarnings;
  final String? lifestyleInstructions;
  final int durationDays;
  final DateTime? issuedAtUtc;

  const HerbalPrescriptionEntity({
    required this.id,
    required this.number,
    required this.diagnosis,
    required this.herbs,
    required this.interactionWarnings,
    required this.lifestyleInstructions,
    required this.durationDays,
    required this.issuedAtUtc,
  });
}
