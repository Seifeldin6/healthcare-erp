import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_consultation_details_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultation_details_state.dart';

class ConsultationDetailsCubit extends Cubit<ConsultationDetailsState> {
  final GetConsultationDetailsUseCase _getConsultationDetailsUseCase;

  int _generation = 0;

  ConsultationDetailsCubit(this._getConsultationDetailsUseCase)
    : super(const ConsultationDetailsState.initial());

  Future<void> load(String id) {
    emit(const ConsultationDetailsState.loading());
    return _fetchDetails(id);
  }

  Future<void> refresh(String id) {
    final current = state;
    if (current is ConsultationDetailsSuccess) {
      emit(current.copyWith(refreshError: null));
    }
    return _fetchDetails(id);
  }

  Future<void> _fetchDetails(String id) async {
    final generation = ++_generation;

    final result = await _getConsultationDetailsUseCase(id);

    if (isClosed || generation != _generation) return;

    switch (result) {
      case Success(:final data):
        emit(ConsultationDetailsState.success(details: data));
      case Failure(:final errorHandler):
        final current = state;
        emit(
          current is ConsultationDetailsSuccess
              ? current.copyWith(refreshError: errorHandler.message)
              : ConsultationDetailsState.failure(errorHandler.message),
        );
    }
  }
}
