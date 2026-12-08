import 'package:freezed_annotation/freezed_annotation.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/patient_clinical_profile.dart';

part 'patient_profile_state.freezed.dart';

@freezed
class PatientProfileState with _$PatientProfileState {
  const factory PatientProfileState.initial() = PatientProfileInitial;
  const factory PatientProfileState.loading() = PatientProfileLoading;
  const factory PatientProfileState.success(
    PatientClinicalProfileEntity profile, {
    @Default(false) bool isUpdating,
    String? updateError,
    Map<String, List<String>>? updateFieldErrors,
  }) = PatientProfileSuccess;
  const factory PatientProfileState.failure(String error) =
      PatientProfileFailure;
}