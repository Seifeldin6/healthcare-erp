import 'package:healthcare_app/features/consultations/domain/entities/herbal_prescription_entity.dart';

/// Status values sent by the API.
abstract final class ConsultationStatuses {
  static const String pending = 'Pending';
  static const String rejected = 'Rejected';
  static const String expired = 'Expired';
  static const String acceptedAwaitingPayment = 'AcceptedAwaitingPayment';
  static const String activeChat = 'ActiveChat';
  static const String inVideoCall = 'InVideoCall';
  static const String completed = 'Completed';
}

class ConsultationEntity {
  final String id;
  final String pharmacistProfileId;
  final double agreedFeeAmount;

  /// The pharmacist's display name, when the API sends it.
  final String? pharmacistName;

  /// One of [ConsultationStatuses].
  final String status;
  final String? rejectionReason;
  final String symptoms;

  /// Set once the consultation is paid and the chat room was opened.
  final String? chatRoomId;
  final bool isChatReadOnly;

  /// The pharmacist's prescription, once issued.
  final HerbalPrescriptionEntity? prescription;

  /// Link to the video call, only while the pharmacist has it open.
  final String? videoJoinUrl;
  final DateTime? requestedAtUtc;
  final DateTime? expiresAtUtc;

  const ConsultationEntity({
    required this.id,
    required this.pharmacistProfileId,
    required this.agreedFeeAmount,
    required this.status,
    required this.rejectionReason,
    required this.symptoms,
    required this.chatRoomId,
    required this.isChatReadOnly,
    required this.prescription,
    required this.videoJoinUrl,
    required this.requestedAtUtc,
    required this.expiresAtUtc,
    this.pharmacistName,
  });

  /// The patient is still waiting for something to happen (so we keep
  /// refreshing the status).
  bool get canOpenChat =>
      chatRoomId != null &&
      (status == ConsultationStatuses.activeChat ||
          status == ConsultationStatuses.inVideoCall ||
          status == ConsultationStatuses.completed);

  /// Keep refreshing: waiting for the pharmacist or for payment, and while the
  /// consultation is active (a prescription or a video call can show up).
  bool get shouldRefresh =>
      isWaiting ||
      status == ConsultationStatuses.activeChat ||
      status == ConsultationStatuses.inVideoCall;

  bool get isWaiting =>
      status == ConsultationStatuses.pending ||
      status == ConsultationStatuses.acceptedAwaitingPayment;
}

class PagedConsultationsEntity {
  final List<ConsultationEntity> items;
  final int pageNumber;
  final int totalCount;
  final bool hasNextPage;

  const PagedConsultationsEntity({
    required this.items,
    required this.pageNumber,
    required this.totalCount,
    required this.hasNextPage,
  });
}