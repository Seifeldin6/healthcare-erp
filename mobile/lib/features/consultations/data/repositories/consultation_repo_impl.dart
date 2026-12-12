import 'package:healthcare_app/core/networking/api_error_handler.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/data/datasources/consultation_api_service.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/payment_receipt_entity.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultation_repo.dart';

class ConsultationRepoImpl implements ConsultationRepo {
  final ConsultationApiService _apiService;

  ConsultationRepoImpl(this._apiService);

  @override
  Future<ApiResult<ConsultationEntity>> createConsultation({
    required String pharmacistProfileId,
    required String symptoms,
    required bool clinicalSummaryConsentGranted,
  }) async {
    try {
      final response = await _apiService.createConsultation(
        pharmacistProfileId: pharmacistProfileId,
        symptoms: symptoms,
        clinicalSummaryConsentGranted: clinicalSummaryConsentGranted,
      );
      return ApiResult.success(response);
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }

  @override
  Future<ApiResult<ConsultationEntity>> getConsultation(String id) async {
    try {
      final response = await _apiService.getConsultation(id);
      return ApiResult.success(response);
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }

  @override
  Future<ApiResult<PagedConsultationsEntity>> getMyConsultations({
    required int pageNumber,
    required int pageSize,
  }) async {
    try {
      final response = await _apiService.getMyConsultations(
        pageNumber: pageNumber,
        pageSize: pageSize,
      );
      return ApiResult.success(response);
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }

  @override
  Future<ApiResult<PaymentReceiptEntity>> payConsultation({
    required String consultationId,
    required double amount,
  }) async {
    try {
      final receipt = await _apiService.payConsultation(
        consultationId: consultationId,
        amount: amount,
      );
      return ApiResult.success(receipt);
    } catch (error) {
      return ApiResult.failure(ApiErrorHandler.handle(error));
    }
  }
}
