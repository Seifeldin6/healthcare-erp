// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'consultations_page_response_model.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ConsultationsPageResponseModel _$ConsultationsPageResponseModelFromJson(
  Map<String, dynamic> json,
) => ConsultationsPageResponseModel(
  items: (json['items'] as List<dynamic>?)
      ?.map((e) => ConsultationModel.fromJson(e as Map<String, dynamic>))
      .toList(),
  pageNumber: (json['pageNumber'] as num?)?.toInt(),
  hasNextPage: json['hasNextPage'] as bool?,
);

ConsultationModel _$ConsultationModelFromJson(Map<String, dynamic> json) =>
    ConsultationModel(
      id: json['id'] as String,
      consultantProfileId: json['consultantProfileId'] as String?,
      consultantName: json['consultantName'] as String?,
      chiefComplaintAndSymptoms: json['chiefComplaintAndSymptoms'] as String?,
      status: json['status'] as String?,
      agreedFeeAmount: (json['agreedFeeAmount'] as num?)?.toDouble(),
      requestedAtUtc: json['requestedAtUtc'] as String?,
    );
