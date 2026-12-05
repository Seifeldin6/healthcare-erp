import 'package:dio/dio.dart';
import 'package:healthcare_app/core/networking/api_constants.dart';
import 'package:healthcare_app/features/patient_profile/data/models/clinical_summary_model.dart';
import 'package:healthcare_app/features/patient_profile/data/models/patient_clinical_profile_response_model.dart';
import 'package:healthcare_app/features/patient_profile/data/models/update_clinical_summary_request_model.dart';
import 'package:retrofit/retrofit.dart';

part 'patient_remote_data_source.g.dart';

@RestApi(baseUrl: ApiConstants.baseUrl)
abstract class PatientRemoteDataSource {
  factory PatientRemoteDataSource(Dio dio, {String baseUrl}) =
      _PatientRemoteDataSource;

  @GET(ApiConstants.patientClinicalSummary)
  Future<PatientClinicalProfileResponseModel> getMyClinicalSummary();

  @PUT(ApiConstants.patientClinicalSummary)
  Future<ClinicalSummaryModel> updateMyClinicalSummary(
    @Body() UpdateClinicalSummaryRequestModel body,
  );
}
