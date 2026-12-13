import 'package:freezed_annotation/freezed_annotation.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';

part 'consultations_state.freezed.dart';

enum ConsultationFilter {
  all,
  active,
  pending,
  completed;

  bool matches(ConsultationStatus status) => switch (this) {
    all => true,
    active => status == ConsultationStatus.activeChat,
    pending => status == ConsultationStatus.pending || status == ConsultationStatus.acceptedAwaitingPayment,
    completed => status == ConsultationStatus.completed,
  };
}

@freezed
class ConsultationsState with _$ConsultationsState {
  const factory ConsultationsState.initial() = ConsultationsInitial;
  const factory ConsultationsState.loading() = ConsultationsLoading;
  const factory ConsultationsState.success({
    required List<ConsultationEntity> items,
    required ConsultationFilter filter,
    required int pageNumber,
    required bool hasNextPage,
    @Default(false) bool isLoadingMore,
    String? loadMoreError,
    String? refreshError,
  }) = ConsultationsSuccess;
  const factory ConsultationsState.failure(String error) = ConsultationsFailure;
}
