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
import 'package:healthcare_app/features/consultations/data/datasources/consultation_remote_data_source.dart';
import 'package:healthcare_app/features/consultations/data/repositories/consultations_repo_impl.dart';
import 'package:healthcare_app/features/consultations/domain/repositories/consultations_repo.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_consultation_details_use_case.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_consultations_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultaion_details_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultations_cubit.dart';
import 'package:healthcare_app/features/patient_profile/data/datasources/patient_remote_data_source.dart';
import 'package:healthcare_app/features/patient_profile/data/repositories/patient_profile_repo_impl.dart';
import 'package:healthcare_app/features/patient_profile/domain/repositories/patient_profile_repo.dart';
import 'package:healthcare_app/features/patient_profile/domain/usecases/get_patient_clinical_profile_use_case.dart';
import 'package:healthcare_app/features/patient_profile/domain/usecases/update_clinical_summary_usecase.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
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

  // Consultations Feature
  getIt.registerLazySingleton<ConsultationApiService>(
    () => ConsultationApiService(getIt<Dio>()),
  );
  getIt.registerLazySingleton<ConsultationsRepo>(
    () => ConsultationsRepoImpl(getIt<ConsultationApiService>()),
  );
  getIt.registerLazySingleton<GetConsultationsUseCase>(
    () => GetConsultationsUseCase(getIt<ConsultationsRepo>()),
  );
  getIt.registerFactory<ConsultationsCubit>(
    () => ConsultationsCubit(getIt<GetConsultationsUseCase>()),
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

  // Consultations Feature
  getIt.registerLazySingleton<ConsultationApiService>(
    () => ConsultationApiService(getIt<Dio>()),
  );
  getIt.registerLazySingleton<ConsultationsRepo>(
    () => ConsultationsRepoImpl(getIt<ConsultationApiService>()),
  );
  getIt.registerLazySingleton<GetConsultationsUseCase>(
    () => GetConsultationsUseCase(getIt<ConsultationsRepo>()),
  );
  getIt.registerFactory<ConsultationsCubit>(
    () => ConsultationsCubit(getIt<GetConsultationsUseCase>()),
  );
  getIt.registerLazySingleton<GetConsultationDetailsUseCase>(
    () => GetConsultationDetailsUseCase(getIt<ConsultationsRepo>()),
  );
  getIt.registerFactory<ConsultationDetailsCubit>(
    () => ConsultationDetailsCubit(getIt<GetConsultationDetailsUseCase>()),
  );
}
