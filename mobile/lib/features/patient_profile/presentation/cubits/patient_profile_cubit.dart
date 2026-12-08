import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/clinical_summary_entity.dart';
import 'package:healthcare_app/features/patient_profile/domain/usecases/get_patient_clinical_profile_use_case.dart';
import 'package:healthcare_app/features/patient_profile/domain/usecases/update_clinical_summary_usecase.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_state.dart';
import 'package:healthcare_app/features/patient_profile/presentation/models/clinical_category_type.dart';

class PatientProfileCubit extends Cubit<PatientProfileState> {
  final GetPatientClinicalProfileUseCase _getPatientClinicalProfileUseCase;
  final UpdateClinicalSummaryUseCase _updateClinicalSummaryUseCase;

  PatientProfileCubit(
    this._getPatientClinicalProfileUseCase,
    this._updateClinicalSummaryUseCase,
  ) : super(const PatientProfileState.initial());

  Future<void> getPatientProfile() async {
    emit(const PatientProfileState.loading());

    final result = await _getPatientClinicalProfileUseCase();

    switch (result) {
      case Success(:final data):
        emit(PatientProfileState.success(data));
      case Failure(:final errorHandler):
        emit(PatientProfileState.failure(errorHandler.message));
    }
  }

  Future<bool> updateCategoryItems({
    required ClinicalCategoryType category,
    required List<String> updatedItems,
  }) async {
    final currentState = state;
    if (currentState is! PatientProfileSuccess) return false;

    emit(
      currentState.copyWith(
        isUpdating: true,
        updateError: null,
        updateFieldErrors: null,
      ),
    );

    final baseSummary =
        currentState.profile.clinicalSummary ??
        ClinicalSummaryEntity(
          id: '',
          patientId: currentState.profile.patient.id,
        );

    final updatedSummary = _applyCategoryUpdate(
      baseSummary,
      category,
      updatedItems,
    );

    final result = await _updateClinicalSummaryUseCase(updatedSummary);

    switch (result) {
      case Success(:final data):
        emit(
          currentState.copyWith(
            profile: currentState.profile.copyWith(clinicalSummary: data),
            isUpdating: false,
            updateError: null,
            updateFieldErrors: null,
          ),
        );
        return true;
      case Failure(:final errorHandler):
        emit(
          currentState.copyWith(
            isUpdating: false,
            updateError: errorHandler.message,
            updateFieldErrors: errorHandler.fieldErrors,
          ),
        );
        return false;
    }
  }

  ClinicalSummaryEntity _applyCategoryUpdate(
    ClinicalSummaryEntity summary,
    ClinicalCategoryType category,
    List<String> items,
  ) {
    switch (category) {
      case ClinicalCategoryType.allergies:
        return summary.copyWith(allergies: items);
      case ClinicalCategoryType.chronicConditions:
        return summary.copyWith(chronicConditions: items);
      case ClinicalCategoryType.activeMedications:
        return summary.copyWith(activeMedications: items);
      case ClinicalCategoryType.majorSurgeries:
        return summary.copyWith(majorSurgeries: items);
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return summary.copyWith(activeHerbalPrescriptions: items);
    }
  }
}
