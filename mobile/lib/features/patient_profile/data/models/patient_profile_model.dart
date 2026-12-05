import 'package:healthcare_app/features/patient_profile/domain/entities/patient_profile_entity.dart';
import 'package:json_annotation/json_annotation.dart';

part 'patient_profile_model.g.dart';

@JsonSerializable()
class PatientProfileModel {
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

  const PatientProfileModel({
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

  factory PatientProfileModel.fromJson(Map<String, dynamic> json) =>
      _$PatientProfileModelFromJson(json);

  PatientProfileEntity toEntity() => PatientProfileEntity(
    id: id,
    userId: userId,
    fullName: fullName,
    email: email,
    nationalId: nationalId,
    dateOfBirth: dateOfBirth,
    gender: gender,
    bloodType: bloodType,
    weightKg: weightKg,
    heightCm: heightCm,
    emergencyContactName: emergencyContactName,
    emergencyContactPhone: emergencyContactPhone,
  );
}
