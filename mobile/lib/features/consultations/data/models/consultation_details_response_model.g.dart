// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'consultation_details_response_model.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ConsultationDetailsResponseModel _$ConsultationDetailsResponseModelFromJson(
  Map<String, dynamic> json,
) => ConsultationDetailsResponseModel(
  consultation: ConsultationDetailsDataModel.fromJson(
    json['consultation'] as Map<String, dynamic>,
  ),
);

ConsultationDetailsDataModel _$ConsultationDetailsDataModelFromJson(
  Map<String, dynamic> json,
) => ConsultationDetailsDataModel(
  id: json['id'] as String,
  consultantProfileId: json['consultantProfileId'] as String?,
  consultantName: json['consultantName'] as String?,
  consultantSpecialization: json['consultantSpecialization'] as String?,
  chiefComplaintAndSymptoms: json['chiefComplaintAndSymptoms'] as String?,
  clinicalSummaryConsentGranted: json['clinicalSummaryConsentGranted'] as bool?,
  status: json['status'] as String?,
  agreedFeeAmount: (json['agreedFeeAmount'] as num?)?.toDouble(),
  rejectionReason: json['rejectionReason'] as String?,
  cancellationReason: json['cancellationReason'] as String?,
  requestedAtUtc: json['requestedAtUtc'] as String?,
  expiresAtUtc: json['expiresAtUtc'] as String?,
  acceptedAtUtc: json['acceptedAtUtc'] as String?,
  completedAtUtc: json['completedAtUtc'] as String?,
  cancelledAtUtc: json['cancelledAtUtc'] as String?,
);
