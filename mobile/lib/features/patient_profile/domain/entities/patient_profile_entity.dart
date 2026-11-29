class PatientProfileEntity {
  final String id;
  final String userId;
  final String fullName;
  final String email;
  final String nationalId;
  final DateTime dateOfBirth;
  final String gender;
  final String? bloodType;
  final double? weightKg;
  final double? heightCm;
  final String? emergencyContactName;
  final String? emergencyContactPhone;

  const PatientProfileEntity({
    required this.id,
    required this.userId,
    required this.fullName,
    required this.email,
    required this.nationalId,
    required this.dateOfBirth,
    required this.gender,
    this.bloodType,
    this.weightKg,
    this.heightCm,
    this.emergencyContactName,
    this.emergencyContactPhone,
  });

  int get age {
    final now = DateTime.now();
    int years = now.year - dateOfBirth.year;
    if (now.month < dateOfBirth.month ||
        (now.month == dateOfBirth.month && now.day < dateOfBirth.day)) {
      years--;
    }
    return years < 0 ? 0 : years;
  }

  String get maskedNationalId {
    if (nationalId.length < 9) return nationalId;
    final start = nationalId.substring(0, 7);
    final end = nationalId.substring(nationalId.length - 2);
    return '$start••••••$end';
  }
}
