import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/pharmacists/domain/usecases/get_pharmacists_use_case.dart';
import 'package:healthcare_app/features/pharmacists/presentation/cubit/pharmacists_state.dart';

class PharmacistsCubit extends Cubit<PharmacistsState> {
  final GetPharmacistsUseCase _getPharmacists;

  PharmacistsCubit(this._getPharmacists) : super(const PharmacistsState());

  static const int _pageSize = 10;

  /// Used to ignore the answer of an older request when a newer one started
  /// (for example when the user taps another filter quickly).
  int _requestId = 0;

  /// Loads the first page. A null [specialization] means all pharmacists.
  Future<void> load({String? specialization}) async {
    final requestId = ++_requestId;
    emit(PharmacistsState(specialization: specialization));

    final result = await _getPharmacists(
      pageNumber: 1,
      pageSize: _pageSize,
      specialization: specialization,
    );

    if (isClosed || requestId != _requestId) return;

    switch (result) {
      case Success(:final data):
        emit(
          PharmacistsState(
            status: PharmacistsStatus.success,
            items: data.items,
            pageNumber: data.pageNumber,
            totalCount: data.totalCount,
            hasNextPage: data.hasNextPage,
            specialization: specialization,
          ),
        );
      case Failure(:final errorHandler):
        emit(
          PharmacistsState(
            status: PharmacistsStatus.failure,
            specialization: specialization,
            message: errorHandler.message,
          ),
        );
    }
  }

  /// Pull-to-refresh: reload with the current filter.
  Future<void> refresh() => load(specialization: state.specialization);

  /// Loads the next page and adds it to the end of the list.
  Future<void> loadMore() async {
    if (state.status != PharmacistsStatus.success ||
        !state.hasNextPage ||
        state.isLoadingMore) {
      return;
    }

    final requestId = _requestId;
    emit(state.copyWith(isLoadingMore: true));

    final result = await _getPharmacists(
      pageNumber: state.pageNumber + 1,
      pageSize: _pageSize,
      specialization: state.specialization,
    );

    if (isClosed || requestId != _requestId) return;

    switch (result) {
      case Success(:final data):
        emit(
          state.copyWith(
            items: [...state.items, ...data.items],
            pageNumber: data.pageNumber,
            totalCount: data.totalCount,
            hasNextPage: data.hasNextPage,
            isLoadingMore: false,
          ),
        );
      case Failure():
        // Keep what is already shown; the user can scroll again to retry.
        emit(state.copyWith(isLoadingMore: false));
    }
  }
}
