import 'package:dio/dio.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:get_it/get_it.dart';
import 'package:healthcare_app/core/localization/locale_cubit.dart';
import 'package:healthcare_app/core/networking/dio_factory.dart';
import 'package:healthcare_app/core/storage/secure_storage_helper.dart';
import 'package:healthcare_app/core/storage/shared_pref_helper.dart';
import 'package:healthcare_app/features/auth/data/datasources/auth_remote_data_source.dart';
import 'package:healthcare_app/features/auth/data/repositories/auth_repo_impl.dart';
import 'package:healthcare_app/features/auth/domain/repositories/auth_repo.dart';
import 'package:healthcare_app/features/auth/domain/usecases/login_use_case.dart';
import 'package:healthcare_app/features/auth/domain/usecases/register_patient_use_case.dart';
import 'package:healthcare_app/features/auth/presentation/cubit/login_cubit.dart';
import 'package:healthcare_app/features/auth/presentation/cubit/register_patient_cubit.dart';
import 'package:healthcare_app/features/consultations/data/datasources/chat_api_service.dart';
import 'package:healthcare_app/features/consultations/data/datasources/consultation_api_service.dart';
import 'package:healthcare_app/features/consultations/data/datasources/consultation_hub_client.dart';
import 'package:healthcare_app/features/consultations/data/repositories/chat_repo_impl.dart';
import 'package:healthcare_app/features/consultations/data/repositories/consultation_repo_impl.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_realtime_client.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/chat_repo.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultation_repo.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/create_consultation_use_case.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_chat_messages_use_case.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_consultation_use_case.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_my_consultations_use_case.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/load_chat_attachment_use_case.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/pay_consultation_use_case.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/send_chat_image_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/chat_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultation_status_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultations_history_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/create_consultation_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/payment_cubit.dart';
import 'package:healthcare_app/features/patient_profile/data/datasources/patient_remote_data_source.dart';
import 'package:healthcare_app/features/patient_profile/data/repositories/patient_profile_repo_impl.dart';
import 'package:healthcare_app/features/patient_profile/domain/repositories/patient_profile_repo.dart';
import 'package:healthcare_app/features/patient_profile/domain/usecases/get_patient_clinical_profile_use_case.dart';
import 'package:healthcare_app/features/patient_profile/domain/usecases/update_clinical_summary_usecase.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
import 'package:healthcare_app/features/pharmacists/data/datasources/pharmacist_api_service.dart';
import 'package:healthcare_app/features/pharmacists/data/repositories/pharmacist_repo_impl.dart';
import 'package:healthcare_app/features/pharmacists/domain/repositories/pharmacist_repo.dart';
import 'package:healthcare_app/features/pharmacists/domain/usecases/get_pharmacists_use_case.dart';
import 'package:healthcare_app/features/pharmacists/presentation/cubit/pharmacists_cubit.dart';
import 'package:shared_preferences/shared_preferences.dart';

final getIt = GetIt.instance;

Future<void> setupGetIt() async {
  // External
  final sharedPreferences = await SharedPreferences.getInstance();
  getIt.registerSingleton<SharedPreferences>(sharedPreferences);
  getIt.registerLazySingleton<FlutterSecureStorage>(
    () => const FlutterSecureStorage(),
  );

  // Storage
  getIt.registerLazySingleton<SharedPrefHelper>(
    () => SharedPrefHelper(getIt<SharedPreferences>()),
  );
  getIt.registerLazySingleton<SecureStorageHelper>(
    () => SecureStorageHelper(getIt<FlutterSecureStorage>()),
  );

  // Networking
  final dio = await DioFactory.getDio(getIt<SecureStorageHelper>());
  getIt.registerSingleton<Dio>(dio);

  // Core Cubits
  getIt.registerLazySingleton<LocaleCubit>(
    () => LocaleCubit(getIt<SharedPrefHelper>()),
  );

  // Auth Feature
  getIt.registerLazySingleton<AuthRemoteDataSource>(
    () => AuthRemoteDataSource(getIt<Dio>()),
  );
  getIt.registerLazySingleton<AuthRepo>(
    () => AuthRepoImpl(
      getIt<AuthRemoteDataSource>(),
      getIt<SecureStorageHelper>(),
    ),
  );
  getIt.registerLazySingleton<LoginUseCase>(
    () => LoginUseCase(getIt<AuthRepo>()),
  );
  getIt.registerFactory<LoginCubit>(() => LoginCubit(getIt<LoginUseCase>()));
  getIt.registerLazySingleton<RegisterPatientUseCase>(
    () => RegisterPatientUseCase(getIt<AuthRepo>()),
  );
  getIt.registerFactory<RegisterPatientCubit>(
    () => RegisterPatientCubit(getIt<RegisterPatientUseCase>()),
  );

  // Pharmacists Feature
  getIt.registerLazySingleton<PharmacistApiService>(
    () => PharmacistApiService(getIt<Dio>()),
  );
  getIt.registerLazySingleton<PharmacistRepo>(
    () => PharmacistRepoImpl(getIt<PharmacistApiService>()),
  );
  getIt.registerLazySingleton<GetPharmacistsUseCase>(
    () => GetPharmacistsUseCase(getIt<PharmacistRepo>()),
  );
  getIt.registerFactory<PharmacistsCubit>(
    () => PharmacistsCubit(getIt<GetPharmacistsUseCase>()),
  );

  // Consultations Feature
  getIt.registerLazySingleton<ConsultationApiService>(
    () => ConsultationApiService(getIt<Dio>()),
  );
  getIt.registerLazySingleton<ConsultationRepo>(
    () => ConsultationRepoImpl(getIt<ConsultationApiService>()),
  );
  getIt.registerLazySingleton<CreateConsultationUseCase>(
    () => CreateConsultationUseCase(getIt<ConsultationRepo>()),
  );
  getIt.registerFactory<CreateConsultationCubit>(
    () => CreateConsultationCubit(getIt<CreateConsultationUseCase>()),
  );
  getIt.registerLazySingleton<GetConsultationUseCase>(
    () => GetConsultationUseCase(getIt<ConsultationRepo>()),
  );
  getIt.registerLazySingleton<PayConsultationUseCase>(
    () => PayConsultationUseCase(getIt<ConsultationRepo>()),
  );
  getIt.registerLazySingleton<GetMyConsultationsUseCase>(
    () => GetMyConsultationsUseCase(getIt<ConsultationRepo>()),
  );
  getIt.registerFactory<ConsultationsHistoryCubit>(
    () => ConsultationsHistoryCubit(getIt<GetMyConsultationsUseCase>()),
  );
  getIt.registerLazySingleton<ChatApiService>(
    () => ChatApiService(getIt<Dio>()),
  );
  getIt.registerLazySingleton<ChatRepo>(
    () => ChatRepoImpl(getIt<ChatApiService>()),
  );
  getIt.registerLazySingleton<GetChatMessagesUseCase>(
    () => GetChatMessagesUseCase(getIt<ChatRepo>()),
  );
  getIt.registerLazySingleton<SendChatImageUseCase>(
    () => SendChatImageUseCase(getIt<ChatRepo>()),
  );
  getIt.registerLazySingleton<LoadChatAttachmentUseCase>(
    () => LoadChatAttachmentUseCase(getIt<ChatRepo>()),
  );
  // One live connection per open chat screen, so these are factories.
  getIt.registerFactory<ChatRealtimeClient>(
    () => ConsultationHubClient(getIt<Dio>(), getIt<SecureStorageHelper>()),
  );
  getIt.registerFactory<ChatCubit>(
    () => ChatCubit(
      getIt<GetChatMessagesUseCase>(),
      getIt<SendChatImageUseCase>(),
      getIt<ChatRealtimeClient>(),
    ),
  );
  getIt.registerFactory<ConsultationStatusCubit>(
    () => ConsultationStatusCubit(getIt<GetConsultationUseCase>()),
  );
  getIt.registerFactory<PaymentCubit>(
    () => PaymentCubit(getIt<PayConsultationUseCase>()),
  );

  // Patient Profile Feature
  getIt.registerLazySingleton<PatientRemoteDataSource>(
    () => PatientRemoteDataSource(getIt<Dio>()),
  );
  getIt.registerLazySingleton<PatientProfileRepo>(
    () => PatientProfileRepoImpl(getIt<PatientRemoteDataSource>()),
  );
  getIt.registerLazySingleton<GetPatientClinicalProfileUseCase>(
    () => GetPatientClinicalProfileUseCase(getIt<PatientProfileRepo>()),
  );
  getIt.registerLazySingleton<UpdateClinicalSummaryUseCase>(
    () => UpdateClinicalSummaryUseCase(getIt<PatientProfileRepo>()),
  );
  getIt.registerFactory<PatientProfileCubit>(
    () => PatientProfileCubit(
      getIt<GetPatientClinicalProfileUseCase>(),
      getIt<UpdateClinicalSummaryUseCase>(),
    ),
  );
}
