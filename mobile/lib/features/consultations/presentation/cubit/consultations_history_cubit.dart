import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_my_consultations_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultations_history_state.dart';

class ConsultationsHistoryCubit extends Cubit<ConsultationsHistoryState> {
  final GetMyConsultationsUseCase _getMyConsultations;

  ConsultationsHistoryCubit(this._getMyConsultations)
    : super(const ConsultationsHistoryState());

  static const int _pageSize = 10;

  /// Ignores the answer of an older request when a newer one started.
  int _requestId = 0;

  /// Loads the first page. With [silent] the current list stays on screen
  /// (used when coming back from a consultation).
  Future<void> load({bool silent = false}) async {
    final requestId = ++_requestId;
    if (!silent || state.status != ConsultationsHistoryStatus.success) {
      emit(const ConsultationsHistoryState());
    }

    final result = await _getMyConsultations(
      pageNumber: 1,
      pageSize: _pageSize,
    );
    if (isClosed || requestId != _requestId) return;

    switch (result) {
      case Success(:final data):
        emit(
          ConsultationsHistoryState(
            status: ConsultationsHistoryStatus.success,
            items: data.items,
            pageNumber: data.pageNumber,
            hasNextPage: data.hasNextPage,
          ),
        );
      case Failure(:final errorHandler):
        if (silent && state.status == ConsultationsHistoryStatus.success) {
          return;
        }
        emit(
          ConsultationsHistoryState(
            status: ConsultationsHistoryStatus.failure,
            message: errorHandler.message,
          ),
        );
    }
  }

  Future<void> loadMore() async {
    if (state.status != ConsultationsHistoryStatus.success ||
        !state.hasNextPage ||
        state.isLoadingMore) {
      return;
    }

    final requestId = _requestId;
    emit(state.copyWith(isLoadingMore: true));

    final result = await _getMyConsultations(
      pageNumber: state.pageNumber + 1,
      pageSize: _pageSize,
    );
    if (isClosed || requestId != _requestId) return;

    switch (result) {
      case Success(:final data):
        emit(
          state.copyWith(
            items: [...state.items, ...data.items],
            pageNumber: data.pageNumber,
            hasNextPage: data.hasNextPage,
            isLoadingMore: false,
          ),
        );
      case Failure():
        emit(state.copyWith(isLoadingMore: false));
    }
  }
}
