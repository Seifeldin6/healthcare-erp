class ClinicalSummaryEntity {
  final String id;
  final String patientId;
  final List<String> allergies;
  final List<String> chronicConditions;
  final List<String> activeMedications;
  final List<String> activeHerbalPrescriptions;
  final List<String> majorSurgeries;
  final DateTime? lastUpdatedAtUtc;

  const ClinicalSummaryEntity({
    required this.id,
    required this.patientId,
    this.allergies = const [],
    this.chronicConditions = const [],
    this.activeMedications = const [],
    this.activeHerbalPrescriptions = const [],
    this.majorSurgeries = const [],
    this.lastUpdatedAtUtc,
  });

  ClinicalSummaryEntity copyWith({
    String? id,
    String? patientId,
    List<String>? allergies,
    List<String>? chronicConditions,
    List<String>? activeMedications,
    List<String>? activeHerbalPrescriptions,
    List<String>? majorSurgeries,
    DateTime? lastUpdatedAtUtc,
  }) {
    return ClinicalSummaryEntity(
      id: id ?? this.id,
      patientId: patientId ?? this.patientId,
      allergies: allergies ?? this.allergies,
      chronicConditions: chronicConditions ?? this.chronicConditions,
      activeMedications: activeMedications ?? this.activeMedications,
      activeHerbalPrescriptions:
          activeHerbalPrescriptions ?? this.activeHerbalPrescriptions,
      majorSurgeries: majorSurgeries ?? this.majorSurgeries,
      lastUpdatedAtUtc: lastUpdatedAtUtc ?? this.lastUpdatedAtUtc,
    );
  }
}
