import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/patient_profile/domain/usecases/get_patient_clinical_profile_use_case.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_state.dart';

class PatientProfileCubit extends Cubit<PatientProfileState> {
  final GetPatientClinicalProfileUseCase _getPatientClinicalProfileUseCase;

  PatientProfileCubit(this._getPatientClinicalProfileUseCase)
    : super(const PatientProfileState.initial());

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
}
