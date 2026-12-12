import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';

enum ConsultationsHistoryStatus { loading, success, failure }

class ConsultationsHistoryState {
  final ConsultationsHistoryStatus status;
  final List<ConsultationEntity> items;
  final int pageNumber;
  final bool hasNextPage;
  final bool isLoadingMore;
  final String? message;

  const ConsultationsHistoryState({
    this.status = ConsultationsHistoryStatus.loading,
    this.items = const [],
    this.pageNumber = 1,
    this.hasNextPage = false,
    this.isLoadingMore = false,
    this.message,
  });

  ConsultationsHistoryState copyWith({
    List<ConsultationEntity>? items,
    int? pageNumber,
    bool? hasNextPage,
    bool? isLoadingMore,
  }) {
    return ConsultationsHistoryState(
      status: status,
      items: items ?? this.items,
      pageNumber: pageNumber ?? this.pageNumber,
      hasNextPage: hasNextPage ?? this.hasNextPage,
      isLoadingMore: isLoadingMore ?? this.isLoadingMore,
      message: message,
    );
  }
}
