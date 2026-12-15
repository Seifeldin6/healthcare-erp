import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/di/dependency_injection.dart';
import 'package:healthcare_app/features/auth/presentation/cubit/login_cubit.dart';
import 'package:healthcare_app/features/auth/presentation/cubit/register_patient_cubit.dart';
import 'package:healthcare_app/features/auth/presentation/screens/login_screen.dart';
import 'package:healthcare_app/features/auth/presentation/screens/register_screen.dart';
import 'package:healthcare_app/features/choose_language/presentation/screens/choose_language_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultaion_details_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/consultation_details_screen.dart';
import 'package:healthcare_app/features/main_layout/presentation/main_layout_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/clinical_category_detail_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/clinical_summary_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/edit_clinical_category_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/patient_profile_screen.dart';
import '../../features/onboarding/presentation/screens/onboarding_screen.dart';
import '../../features/splash/presentation/screens/splash_screen.dart';
import 'routes.dart';

class AppRouter {
  Route? generateRoute(RouteSettings settings) {
    switch (settings.name) {
      case Routes.splashScreen:
        return MaterialPageRoute(builder: (_) => const SplashScreen());
      case Routes.onBoardingScreen:
        return MaterialPageRoute(builder: (_) => const OnboardingScreen());
      case Routes.chooseLanguageScreen:
        return MaterialPageRoute(builder: (_) => const ChooseLanguageScreen());
      case Routes.loginScreen:
        return MaterialPageRoute(
          builder: (_) => BlocProvider(
            create: (_) => getIt<LoginCubit>(),
            child: const LoginScreen(),
          ),
        );
      case Routes.homeScreen:
        final initialIndex = settings.arguments as int? ?? 0;
        return MaterialPageRoute(
          builder: (_) => MainLayoutScreen(initialIndex: initialIndex),
        );
      case Routes.registerScreen:
        return MaterialPageRoute(
          builder: (_) => BlocProvider(
            create: (_) => getIt<RegisterPatientCubit>(),
            child: const RegisterScreen(),
          ),
        );
      case Routes.patientProfileScreen:
        return MaterialPageRoute(
          builder: (_) => BlocProvider(
            create: (_) => getIt<PatientProfileCubit>()..getPatientProfile(),
            child: const PatientProfileScreen(),
          ),
        );
      case Routes.clinicalSummaryScreen:
        final cubit = settings.arguments as PatientProfileCubit;
        return MaterialPageRoute(
          builder: (_) => BlocProvider.value(
            value: cubit,
            child: const ClinicalSummaryScreen(),
          ),
        );
      case Routes.clinicalCategoryDetailScreen:
        final args = settings.arguments as ClinicalCategoryDetailArgs;
        return MaterialPageRoute(
          builder: (_) => BlocProvider.value(
            value: args.cubit,
            child: ClinicalCategoryDetailScreen(category: args.category),
          ),
        );
      case Routes.editClinicalCategoryScreen:
        final args = settings.arguments as EditClinicalCategoryArgs;
        return MaterialPageRoute(
          builder: (_) => BlocProvider.value(
            value: args.cubit,
            child: EditClinicalCategoryScreen(
              category: args.category,
              initialItems: args.initialItems,
            ),
          ),
        );
      case Routes.consultationDetailsScreen:
        final consultationId = settings.arguments as String;
        return MaterialPageRoute(
          builder: (_) => BlocProvider(
            create: (_) =>
                getIt<ConsultationDetailsCubit>()..load(consultationId),
            child: ConsultationDetailsScreen(consultationId: consultationId),
          ),
        );
      default:
        return null;
    }
  }
}
