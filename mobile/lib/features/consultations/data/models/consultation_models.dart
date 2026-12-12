import 'package:healthcare_app/features/consultations/data/models/herbal_prescription_model.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';

DateTime? _parseDate(Object? value) {
  return value is String ? DateTime.tryParse(value) : null;
}

/// The server also has the statuses PendingApproval and Confirmed (booked
/// time slots). For the patient they behave like Pending and ActiveChat.
String _normalizeStatus(Object? value) {
  final status = value is String ? value : '';
  switch (status) {
    case 'PendingApproval':
      return ConsultationStatuses.pending;
    case 'Confirmed':
      return ConsultationStatuses.activeChat;
    default:
      return status;
  }
}

String? _parseName(Object? value) {
  if (value is! String) return null;
  final name = value.trim();
  return name.isEmpty ? null : name;
}

class ConsultationModel extends ConsultationEntity {
  const ConsultationModel({
    required super.id,
    required super.pharmacistProfileId,
    required super.agreedFeeAmount,
    required super.status,
    required super.rejectionReason,
    required super.symptoms,
    required super.chatRoomId,
    required super.isChatReadOnly,
    required super.prescription,
    required super.videoJoinUrl,
    required super.requestedAtUtc,
    required super.expiresAtUtc,
    super.pharmacistName,
  });

  factory ConsultationModel.fromJson(Map<String, dynamic> json) {
    return ConsultationModel(
      id: json['id'] as String? ?? '',
      pharmacistProfileId:
          json['consultantProfileId'] as String? ??
          json['pharmacistProfileId'] as String? ??
          '',
      agreedFeeAmount: (json['agreedFeeAmount'] as num?)?.toDouble() ?? 0,
      pharmacistName: _parseName(
        json['consultantName'] ?? json['pharmacistName'],
      ),
      status: _normalizeStatus(json['status']),
      rejectionReason: json['rejectionReason'] as String?,
      symptoms: json['chiefComplaintAndSymptoms'] as String? ?? '',
      chatRoomId: json['chatRoomId'] as String?,
      isChatReadOnly: json['isChatReadOnly'] as bool? ?? false,
      prescription: null,
      videoJoinUrl: null,
      requestedAtUtc: _parseDate(json['requestedAtUtc']),
      expiresAtUtc: _parseDate(json['expiresAtUtc']),
    );
  }

  /// GET /consultations/{id} wraps the consultation: { "consultation": {...} }.
  factory ConsultationModel.fromDetailJson(Map<String, dynamic> json) {
    final inner = json['consultation'];
    final consultation = ConsultationModel.fromJson(
      inner is Map ? Map<String, dynamic>.from(inner) : json,
    );
    return ConsultationModel(
      id: consultation.id,
      pharmacistProfileId: consultation.pharmacistProfileId,
      agreedFeeAmount: consultation.agreedFeeAmount,
      pharmacistName:
          consultation.pharmacistName ??
          _parseName(json['consultantName'] ?? json['pharmacistName']),
      status: consultation.status,
      rejectionReason: consultation.rejectionReason,
      symptoms: consultation.symptoms,
      chatRoomId: json['chatRoomId'] as String?,
      isChatReadOnly: json['isChatReadOnly'] as bool? ?? false,
      prescription: _parsePrescription(json['prescription']),
      videoJoinUrl: _parseVideoJoinUrl(json['videoSession']),
      requestedAtUtc: consultation.requestedAtUtc,
      expiresAtUtc: consultation.expiresAtUtc,
    );
  }
}

class PagedConsultationsModel extends PagedConsultationsEntity {
  const PagedConsultationsModel({
    required super.items,
    required super.pageNumber,
    required super.totalCount,
    required super.hasNextPage,
  });

  factory PagedConsultationsModel.fromJson(Map<String, dynamic> json) {
    final rawItems = json['items'];
    final items = rawItems is List
        ? rawItems
              .whereType<Map>()
              .map((e) => ConsultationModel.fromJson(Map<String, dynamic>.from(e)))
              .toList()
        : <ConsultationModel>[];
    final pageNumber = (json['pageNumber'] as num?)?.toInt() ?? 1;
    final totalPages = (json['totalPages'] as num?)?.toInt() ?? 1;
    return PagedConsultationsModel(
      items: items,
      pageNumber: pageNumber,
      totalCount: (json['totalCount'] as num?)?.toInt() ?? items.length,
      hasNextPage: pageNumber < totalPages,
    );
  }
}

HerbalPrescriptionModel? _parsePrescription(Object? value) {
  return value is Map ? HerbalPrescriptionModel.fromJson(value) : null;
}

/// Only an open (Active) video session can be joined.
String? _parseVideoJoinUrl(Object? value) {
  if (value is! Map) return null;
  final map = <String, Object?>{
    for (final entry in value.entries)
      entry.key.toString().toLowerCase(): entry.value,
  };
  final status = map['sessionstatus']?.toString().toLowerCase();
  final url = map['joinurl']?.toString().trim();
  if (status != 'active' || url == null || url.isEmpty) return null;
  return url;
}