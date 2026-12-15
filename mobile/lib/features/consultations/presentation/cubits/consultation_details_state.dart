import 'package:freezed_annotation/freezed_annotation.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';

part 'consultation_details_state.freezed.dart';

@freezed
class ConsultationDetailsState with _$ConsultationDetailsState {
  const factory ConsultationDetailsState.initial() =
      ConsultationDetailsInitial;
  const factory ConsultationDetailsState.loading() =
      ConsultationDetailsLoading;
  const factory ConsultationDetailsState.success({
    required ConsultationDetailsEntity details,
    String? refreshError,
  }) = ConsultationDetailsSuccess;
  const factory ConsultationDetailsState.failure(String error) =
      ConsultationDetailsFailure;
}