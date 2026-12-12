import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:healthcare_app/core/di/dependency_injection.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultations_history_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/consultations_screen.dart';
import 'package:healthcare_app/features/home_screen.dart';
import 'package:healthcare_app/features/main_layout/presentation/widgets/patient_bottom_nav_bar.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/patient_profile_screen.dart';
import 'package:healthcare_app/features/pharmacists/presentation/cubit/pharmacists_cubit.dart';
import 'package:healthcare_app/features/pharmacists/presentation/screens/pharmacists_screen.dart';

class MainLayoutScreen extends StatefulWidget {
  final int initialIndex;

  const MainLayoutScreen({super.key, this.initialIndex = 0});

  @override
  State<MainLayoutScreen> createState() => _MainLayoutScreenState();
}

class _MainLayoutScreenState extends State<MainLayoutScreen> {
  late int _currentIndex;
  late final List<bool> _activatedTabs;

  @override
  void initState() {
    super.initState();
    _currentIndex = widget.initialIndex;
    _activatedTabs = List.generate(4, (index) => index == _currentIndex);
  }

  void _onTabChanged(int index) {
    if (_currentIndex == index) return;
    setState(() {
      _currentIndex = index;
      _activatedTabs[index] = true;
    });
  }

  Widget _buildTab(int index) {
    if (!_activatedTabs[index]) {
      return const SizedBox.shrink();
    }

    switch (index) {
      case 0:
        return const HomeScreen();
      case 1:
        // Tabs are built lazily, so the list loads the first time it opens.
        return BlocProvider(
          create: (_) => getIt<PharmacistsCubit>()..load(),
          child: const PharmacistsScreen(),
        );
      case 2:
        return BlocProvider(
          create: (_) => getIt<ConsultationsHistoryCubit>()..load(),
          child: const ConsultationsScreen(),
        );
      case 3:
        return BlocProvider(
          create: (_) => getIt<PatientProfileCubit>()..getPatientProfile(),
          child: const PatientProfileScreen(),
        );
      default:
        return const SizedBox.shrink();
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: AppColors.scaffoldBackground,
      body: IndexedStack(
        index: _currentIndex,
        children: List.generate(4, _buildTab),
      ),
      bottomNavigationBar: PatientBottomNavBar(
        currentIndex: _currentIndex,
        onDestinationSelected: _onTabChanged,
      ),
    );
  }
}