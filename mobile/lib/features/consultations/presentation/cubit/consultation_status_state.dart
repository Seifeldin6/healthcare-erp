import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';

enum ConsultationStatusView { loading, loaded, failure }

class ConsultationStatusState {
  final ConsultationStatusView view;
  final ConsultationEntity? consultation;

  /// Shown when the first load fails.
  final String? errorMessage;

  const ConsultationStatusState({
    this.view = ConsultationStatusView.loading,
    this.consultation,
    this.errorMessage,
  });

  ConsultationStatusState copyWith({
    ConsultationStatusView? view,
    ConsultationEntity? consultation,
    String? errorMessage,
  }) {
    return ConsultationStatusState(
      view: view ?? this.view,
      consultation: consultation ?? this.consultation,
      errorMessage: errorMessage ?? this.errorMessage,
    );
  }
}
