import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultations_page_entity.dart';

abstract class ConsultationsRepo {
  Future<ApiResult<ConsultationsPageEntity>> getMyConsultations({
    required int pageNumber,
    required int pageSize,
  });

  Future<ApiResult<ConsultationDetailsEntity>> getConsultationById(String id);
}
