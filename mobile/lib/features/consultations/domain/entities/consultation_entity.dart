enum ConsultationStatus {
  pending,
  acceptedAwaitingPayment,
  activeChat,
  completed,
  rejected,
  expired,
  cancelled,
  unknown,
}

class ConsultationEntity {
  final String id;
  final String consultantProfileId;
  final String? consultantName;
  final String symptoms;
  final ConsultationStatus status;
  final String rawStatus;
  final double fee;
  final DateTime? requestedAt;

  const ConsultationEntity({
    required this.id,
    required this.consultantProfileId,
    required this.symptoms,
    required this.status,
    required this.rawStatus,
    required this.fee,
    this.consultantName,
    this.requestedAt,
  });
}
