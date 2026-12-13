import 'package:healthcare_app/features/consultations/data/models/consultations_page_response_model.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:json_annotation/json_annotation.dart';

part 'consultation_details_response_model.g.dart';

@JsonSerializable(createToJson: false)
class ConsultationDetailsResponseModel {
  final ConsultationDetailsDataModel consultation;

  const ConsultationDetailsResponseModel({required this.consultation});

  factory ConsultationDetailsResponseModel.fromJson(
    Map<String, dynamic> json,
  ) => _$ConsultationDetailsResponseModelFromJson(json);


  ConsultationDetailsEntity toEntity() => consultation.toEntity();
}

@JsonSerializable(createToJson: false)
class ConsultationDetailsDataModel {
  final String id;
  final String? consultantProfileId;
  final String? consultantName;
  final String? consultantSpecialization;
  final String? chiefComplaintAndSymptoms;
  final bool? clinicalSummaryConsentGranted;
  final String? status;
  final double? agreedFeeAmount;
  final String? rejectionReason;
  final String? cancellationReason;
  final String? requestedAtUtc;
  final String? expiresAtUtc;
  final String? acceptedAtUtc;
  final String? completedAtUtc;
  final String? cancelledAtUtc;

  const ConsultationDetailsDataModel({
    required this.id,
    this.consultantProfileId,
    this.consultantName,
    this.consultantSpecialization,
    this.chiefComplaintAndSymptoms,
    this.clinicalSummaryConsentGranted,
    this.status,
    this.agreedFeeAmount,
    this.rejectionReason,
    this.cancellationReason,
    this.requestedAtUtc,
    this.expiresAtUtc,
    this.acceptedAtUtc,
    this.completedAtUtc,
    this.cancelledAtUtc,
  });

  factory ConsultationDetailsDataModel.fromJson(Map<String, dynamic> json) =>
      _$ConsultationDetailsDataModelFromJson(json);

  ConsultationDetailsEntity toEntity() => ConsultationDetailsEntity(
    id: id,
    consultantProfileId: consultantProfileId ?? '',
    consultantName: consultantName,
    consultantSpecialization: consultantSpecialization,
    symptoms: chiefComplaintAndSymptoms ?? '',
    clinicalSummaryShared: clinicalSummaryConsentGranted ?? false,
    status: ConsultationModel.parseStatus(status),
    rawStatus: status ?? '',
    agreedFee: agreedFeeAmount,
    rejectionReason: rejectionReason,
    cancellationReason: cancellationReason,
    requestedAt: ConsultationModel.parseUtc(requestedAtUtc),
    expiresAt: ConsultationModel.parseUtc(expiresAtUtc),
    acceptedAt: ConsultationModel.parseUtc(acceptedAtUtc),
    completedAt: ConsultationModel.parseUtc(completedAtUtc),
    cancelledAt: ConsultationModel.parseUtc(cancelledAtUtc),
  );
}
