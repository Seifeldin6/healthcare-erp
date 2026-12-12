import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/create_consultation_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/create_consultation_state.dart';

class CreateConsultationCubit extends Cubit<CreateConsultationState> {
  final CreateConsultationUseCase _createConsultation;

  CreateConsultationCubit(this._createConsultation)
    : super(const CreateConsultationInitial());

  Future<void> submit({
    required String pharmacistProfileId,
    required String symptoms,
    required bool clinicalSummaryConsentGranted,
  }) async {
    if (state is CreateConsultationLoading) return;
    emit(const CreateConsultationLoading());

    final result = await _createConsultation(
      pharmacistProfileId: pharmacistProfileId,
      symptoms: symptoms,
      clinicalSummaryConsentGranted: clinicalSummaryConsentGranted,
    );

    if (isClosed) return;

    switch (result) {
      case Success(:final data):
        emit(CreateConsultationSuccess(data));
      case Failure(:final errorHandler):
        emit(CreateConsultationFailure(errorHandler.message));
    }
  }
}
