import 'package:dio/dio.dart';
import 'package:healthcare_app/core/networking/api_constants.dart';
import 'package:healthcare_app/features/consultations/data/models/consultation_details_response_model.dart';
import 'package:healthcare_app/features/consultations/data/models/consultations_page_response_model.dart';
import 'package:retrofit/retrofit.dart';

part 'consultation_remote_data_source.g.dart';

@RestApi(baseUrl: ApiConstants.baseUrl)
abstract class ConsultationApiService {
  factory ConsultationApiService(Dio dio, {String baseUrl}) =
      _ConsultationApiService;

  @GET(ApiConstants.consultations)
  Future<ConsultationsPageResponseModel> getMyConsultations(
    @Query('pageNumber') int pageNumber,
    @Query('pageSize') int pageSize,
  );

  @GET('${ApiConstants.consultations}/{id}')
  Future<ConsultationDetailsResponseModel> getConsultationById(
    @Path('id') String id,
  );
}
