import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_consultations_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultations_state.dart';

class ConsultationsCubit extends Cubit<ConsultationsState> {
  static const int pageSize = 20;

  static const int _minVisibleItems = 10;

  final GetConsultationsUseCase _getConsultationsUseCase;

  ConsultationFilter _filter = ConsultationFilter.all;
  bool _isRefreshing = false;

  int _generation = 0;

  ConsultationsCubit(this._getConsultationsUseCase)
    : super(const ConsultationsState.initial());

  Future<void> load() {
    emit(const ConsultationsState.loading());
    return _fetchFirstPage();
  }

  Future<void> refresh() {
    final current = state;
    if (current is ConsultationsSuccess) {
      emit(current.copyWith(refreshError: null));
    }
    return _fetchFirstPage();
  }

  void selectFilter(ConsultationFilter filter) {
    final current = state;
    if (current is! ConsultationsSuccess || current.filter == filter) return;
    _filter = filter;
    emit(current.copyWith(filter: filter, refreshError: null));
    _fillFilter();
  }

  Future<void> loadMore() async {
    final current = state;
    if (current is! ConsultationsSuccess ||
        current.isLoadingMore ||
        !current.hasNextPage ||
        _isRefreshing) {
      return;
    }

    final generation = _generation;
    emit(current.copyWith(isLoadingMore: true, loadMoreError: null));

    final result = await _getConsultationsUseCase(
      pageNumber: current.pageNumber + 1,
      pageSize: pageSize,
    );

    if (isClosed || generation != _generation) return;
    final latest = state;
    if (latest is! ConsultationsSuccess) return;

    switch (result) {
      case Success(:final data):
        final knownIds = latest.items.map((item) => item.id).toSet();
        emit(
          latest.copyWith(
            items: [
              ...latest.items,
              ...data.items.where((item) => !knownIds.contains(item.id)),
            ],
            pageNumber: data.pageNumber,
            hasNextPage: data.hasNextPage,
            isLoadingMore: false,
          ),
        );
        _fillFilter();
      case Failure(:final errorHandler):
        emit(
          latest.copyWith(
            isLoadingMore: false,
            loadMoreError: errorHandler.message,
          ),
        );
    }
  }

  Future<void> _fetchFirstPage() async {
    final generation = ++_generation;
    _isRefreshing = true;

    final result = await _getConsultationsUseCase(
      pageNumber: 1,
      pageSize: pageSize,
    );

    if (isClosed || generation != _generation) return;
    _isRefreshing = false;

    switch (result) {
      case Success(:final data):
        emit(
          ConsultationsState.success(
            items: data.items,
            filter: _filter,
            pageNumber: data.pageNumber,
            hasNextPage: data.hasNextPage,
          ),
        );
        _fillFilter();
      case Failure(:final errorHandler):
        final current = state;
        emit(
          current is ConsultationsSuccess
              ? current.copyWith(
                  isLoadingMore: false,
                  refreshError: errorHandler.message,
                )
              : ConsultationsState.failure(errorHandler.message),
        );
    }
  }

  void _fillFilter() {
    final current = state;
    if (current is! ConsultationsSuccess || current.loadMoreError != null) {
      return;
    }
    final visible = current.items
        .where((item) => current.filter.matches(item.status))
        .length;
    if (visible < _minVisibleItems) loadMore();
  }
}
