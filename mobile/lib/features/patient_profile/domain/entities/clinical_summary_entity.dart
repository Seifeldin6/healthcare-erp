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
}