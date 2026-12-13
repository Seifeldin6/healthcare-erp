import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';

class ConsultationDetailsEntity {
  final String id;
  final String consultantProfileId;
  final String? consultantName;
  final String? consultantSpecialization;
  final String symptoms;
  final bool clinicalSummaryShared;
  final ConsultationStatus status;
  final String rawStatus;
  final double? agreedFee;
  final String? rejectionReason;
  final String? cancellationReason;
  final DateTime? requestedAt;
  final DateTime? expiresAt;
  final DateTime? acceptedAt;
  final DateTime? completedAt;
  final DateTime? cancelledAt;
  final String? chatRoomId;
  final bool isChatReadOnly;

  const ConsultationDetailsEntity({
    required this.id,
    required this.consultantProfileId,
    required this.symptoms,
    required this.clinicalSummaryShared,
    required this.status,
    required this.rawStatus,
    this.consultantName,
    this.consultantSpecialization,
    this.agreedFee,
    this.rejectionReason,
    this.cancellationReason,
    this.requestedAt,
    this.expiresAt,
    this.acceptedAt,
    this.completedAt,
    this.cancelledAt,
    this.chatRoomId,
    this.isChatReadOnly = false,
  });
}