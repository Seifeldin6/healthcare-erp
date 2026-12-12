import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';

sealed class CreateConsultationState {
  const CreateConsultationState();
}

class CreateConsultationInitial extends CreateConsultationState {
  const CreateConsultationInitial();
}

class CreateConsultationLoading extends CreateConsultationState {
  const CreateConsultationLoading();
}

class CreateConsultationSuccess extends CreateConsultationState {
  final ConsultationEntity consultation;

  const CreateConsultationSuccess(this.consultation);
}

class CreateConsultationFailure extends CreateConsultationState {
  final String message;

  const CreateConsultationFailure(this.message);
}
