import 'dart:async';

import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_consultation_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultation_status_state.dart';

/// Follows one consultation: loads it, refreshes it every few seconds while
/// the patient is waiting.
class ConsultationStatusCubit extends Cubit<ConsultationStatusState> {
  final GetConsultationUseCase _getConsultation;

  ConsultationStatusCubit(this._getConsultation)
    : super(const ConsultationStatusState());

  static const Duration _pollInterval = Duration(seconds: 5);

  Timer? _timer;
  String _consultationId = '';
  bool _isFetching = false;

  Future<void> start(String consultationId) async {
    _consultationId = consultationId;
    emit(const ConsultationStatusState());
    await _fetch(silent: false);
  }

  Future<void> retry() => start(_consultationId);

  /// Manual refresh that keeps the current screen on a failure.
  Future<void> refresh() => _fetch(silent: true);

  Future<void> _fetch({required bool silent}) async {
    if (_isFetching) return;
    _isFetching = true;
    final result = await _getConsultation(_consultationId);
    _isFetching = false;
    if (isClosed) return;

    switch (result) {
      case Success(:final data):
        emit(
          state.copyWith(
            view: ConsultationStatusView.loaded,
            consultation: data,
          ),
        );
        _schedulePolling(data.shouldRefresh);
      case Failure(:final errorHandler):
        // A failed background refresh keeps showing the last known status.
        if (!silent || state.consultation == null) {
          emit(
            state.copyWith(
              view: ConsultationStatusView.failure,
              errorMessage: errorHandler.message,
            ),
          );
        }
    }
  }

  void _schedulePolling(bool shouldPoll) {
    _timer?.cancel();
    _timer = null;
    if (!shouldPoll) return;
    _timer = Timer.periodic(_pollInterval, (_) => _fetch(silent: true));
  }

  @override
  Future<void> close() {
    _timer?.cancel();
    return super.close();
  }
}
