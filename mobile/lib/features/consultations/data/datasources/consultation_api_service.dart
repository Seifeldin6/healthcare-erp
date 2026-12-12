import 'package:dio/dio.dart';
import 'package:healthcare_app/core/networking/api_constants.dart';
import 'package:healthcare_app/features/consultations/data/models/consultation_models.dart';
import 'package:healthcare_app/features/consultations/data/models/payment_receipt_model.dart';

/// Plain Dio calls (no code generation), so nothing needs build_runner.
class ConsultationApiService {
  final Dio _dio;

  ConsultationApiService(this._dio);

  /// POST /api/consultations
  Future<ConsultationModel> createConsultation({
    required String pharmacistProfileId,
    required String symptoms,
    required bool clinicalSummaryConsentGranted,
  }) async {
    final response = await _dio.post<dynamic>(
      '${ApiConstants.baseUrl}${ApiConstants.consultations}',
      data: <String, dynamic>{
        'consultantProfileId': pharmacistProfileId,
        'chiefComplaintAndSymptoms': symptoms,
        'clinicalSummaryConsentGranted': clinicalSummaryConsentGranted,
      },
    );
    return ConsultationModel.fromJson(
      Map<String, dynamic>.from(response.data as Map),
    );
  }

  /// GET /api/consultations/{id}
  Future<ConsultationModel> getConsultation(String id) async {
    final response = await _dio.get<dynamic>(
      '${ApiConstants.baseUrl}${ApiConstants.consultations}/$id',
    );
    return ConsultationModel.fromDetailJson(
      Map<String, dynamic>.from(response.data as Map),
    );
  }

  /// POST /api/core/payments/mock-pay
  Future<PaymentReceiptModel> payConsultation({
    required String consultationId,
    required double amount,
  }) async {
    final response = await _dio.post<dynamic>(
      '${ApiConstants.baseUrl}${ApiConstants.mockPay}',
      data: <String, dynamic>{
        'consultationId': consultationId,
        'amount': amount,
        'currency': 'EGP',
      },
    );
    return PaymentReceiptModel.fromJson(
      Map<String, dynamic>.from(response.data as Map),
    );
  }

  /// GET /api/consultations (the patient's own, newest first)
  Future<PagedConsultationsModel> getMyConsultations({
    required int pageNumber,
    required int pageSize,
  }) async {
    final response = await _dio.get<dynamic>(
      '${ApiConstants.baseUrl}${ApiConstants.consultations}',
      queryParameters: <String, dynamic>{
        'pageNumber': pageNumber,
        'pageSize': pageSize,
      },
    );
    return PagedConsultationsModel.fromJson(
      Map<String, dynamic>.from(response.data as Map),
    );
  }
}
