import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';

enum PharmacistsStatus { loading, success, failure }

/// Plain immutable state (no freezed), so no code generation is needed.
class PharmacistsState {
  final PharmacistsStatus status;
  final List<PharmacistEntity> items;
  final int pageNumber;
  final int totalCount;
  final bool hasNextPage;
  final bool isLoadingMore;

  /// Selected filter. Null means "All".
  final String? specialization;

  /// Error text when [status] is failure.
  final String? message;

  const PharmacistsState({
    this.status = PharmacistsStatus.loading,
    this.items = const [],
    this.pageNumber = 1,
    this.totalCount = 0,
    this.hasNextPage = false,
    this.isLoadingMore = false,
    this.specialization,
    this.message,
  });

  /// Never changes [specialization]; a new filter always starts a new
  /// [PharmacistsState] from the cubit.
  PharmacistsState copyWith({
    List<PharmacistEntity>? items,
    int? pageNumber,
    int? totalCount,
    bool? hasNextPage,
    bool? isLoadingMore,
  }) {
    return PharmacistsState(
      status: status,
      items: items ?? this.items,
      pageNumber: pageNumber ?? this.pageNumber,
      totalCount: totalCount ?? this.totalCount,
      hasNextPage: hasNextPage ?? this.hasNextPage,
      isLoadingMore: isLoadingMore ?? this.isLoadingMore,
      specialization: specialization,
      message: message,
    );
  }
}
