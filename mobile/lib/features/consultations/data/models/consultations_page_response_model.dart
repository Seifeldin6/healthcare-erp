import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultations_page_entity.dart';
import 'package:json_annotation/json_annotation.dart';

part 'consultations_page_response_model.g.dart';

@JsonSerializable(createToJson: false)
class ConsultationsPageResponseModel {
  final List<ConsultationModel>? items;
  final int? pageNumber;
  final bool? hasNextPage;

  const ConsultationsPageResponseModel({
    this.items,
    this.pageNumber,
    this.hasNextPage,
  });

  factory ConsultationsPageResponseModel.fromJson(Map<String, dynamic> json) =>
      _$ConsultationsPageResponseModelFromJson(json);

  ConsultationsPageEntity toEntity() => ConsultationsPageEntity(
    items: [...?items?.map((item) => item.toEntity())],
    pageNumber: pageNumber ?? 1,
    hasNextPage: hasNextPage ?? false,
  );
}

@JsonSerializable(createToJson: false)
class ConsultationModel {
  final String id;
  final String? consultantProfileId;
  final String? consultantName;
  final String? chiefComplaintAndSymptoms;
  final String? status;
  final double? agreedFeeAmount;
  final String? requestedAtUtc;

  const ConsultationModel({
    required this.id,
    this.consultantProfileId,
    this.consultantName,
    this.chiefComplaintAndSymptoms,
    this.status,
    this.agreedFeeAmount,
    this.requestedAtUtc,
  });

  factory ConsultationModel.fromJson(Map<String, dynamic> json) =>
      _$ConsultationModelFromJson(json);

  ConsultationEntity toEntity() => ConsultationEntity(
    id: id,
    consultantProfileId: consultantProfileId ?? '',
    consultantName: consultantName,
    symptoms: chiefComplaintAndSymptoms ?? '',
    status: parseStatus(status),
    rawStatus: status ?? '',
    fee: agreedFeeAmount ?? 0,
    requestedAt: parseUtc(requestedAtUtc),
  );

  static ConsultationStatus parseStatus(String? value) => switch (value) {
    'Pending' || 'PendingApproval' => ConsultationStatus.pending,
    'AcceptedAwaitingPayment' => ConsultationStatus.acceptedAwaitingPayment,
    'Confirmed' ||
    'ActiveChat' ||
    'InVideoCall' => ConsultationStatus.activeChat,
    'Completed' => ConsultationStatus.completed,
    'Rejected' => ConsultationStatus.rejected,
    'Expired' => ConsultationStatus.expired,
    'Cancelled' => ConsultationStatus.cancelled,
    _ => ConsultationStatus.unknown,
  };

  static DateTime? parseUtc(String? value) {
    final date = DateTime.tryParse(value ?? '');
    if (date == null || date.isUtc) return date;
    return DateTime.tryParse('${value}Z');
  }
}
