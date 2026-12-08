import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/blood_type_helper.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/routing/routes.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/patient_profile_entity.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_state.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_basics_row.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_summary_banner.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/emergency_contact_card.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/patient_profile_shimmer.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/personal_info_card.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/profile_header_card.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:intl/intl.dart' show DateFormat;
import 'package:lucide_icons_flutter/lucide_icons.dart';

class PatientProfileScreen extends StatelessWidget {
  const PatientProfileScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;

    return SafeArea(
      child: BlocBuilder<PatientProfileCubit, PatientProfileState>(
        builder: (context, state) {
          return state.when(
            initial: () => const PatientProfileShimmer(),
            loading: () => const PatientProfileShimmer(),
            failure: (error) => Center(
              child: Padding(
                padding: EdgeInsets.symmetric(horizontal: 24.w),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Text(
                      error,
                      textAlign: TextAlign.center,
                      style: AppTextStyles.body15InkSemiBold,
                    ),
                    SizedBox(height: 12.h),
                    ElevatedButton(
                      onPressed: () => context
                          .read<PatientProfileCubit>()
                          .getPatientProfile(),
                      child: const Text('Retry'),
                    ),
                  ],
                ),
              ),
            ),
            success: (profile, isUpdating, updateError, updateFieldErrors) =>
                _buildContent(
                  context: context,
                  s: s,
                  isRtl: isRtl,
                  patient: profile.patient,
                ),
          );
        },
      ),
    );
  }

  Widget _buildContent({
    required BuildContext context,
    required S s,
    required bool isRtl,
    required PatientProfileEntity patient,
  }) {
    return RefreshIndicator(
      onRefresh: () => context.read<PatientProfileCubit>().getPatientProfile(),
      child: SingleChildScrollView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: EdgeInsets.symmetric(horizontal: 20.w, vertical: 16.h),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            // Top Bar: Title + Settings Button
            Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: [
                Text(s.navProfile, style: AppTextStyles.display26InkExtraBold),
                InkWell(
                  onTap: () {},
                  borderRadius: BorderRadius.circular(22.r),
                  child: Container(
                    width: 44.w,
                    height: 44.h,
                    decoration: BoxDecoration(
                      color: AppColors.surface,
                      shape: BoxShape.circle,
                      border: Border.all(color: AppColors.line, width: 1),
                    ),
                    alignment: Alignment.center,
                    child: Icon(
                      LucideIcons.settings,
                      size: 20.sp,
                      color: AppColors.ink,
                    ),
                  ),
                ),
              ],
            ),
            SizedBox(height: 18.h),

            // 1. Profile Header Card
            ProfileHeaderCard(fullName: patient.fullName, email: patient.email),
            SizedBox(height: 22.h),

            // 2. Personal Information Section
            _SectionTitle(title: s.personalInformationSection),
            SizedBox(height: 10.h),
            PersonalInfoCard(
              maskedNationalId: _maskNationalId(patient.nationalId),
              formattedDob: _formatDob(patient.dateOfBirth, isRtl),
              age: _calculateAge(patient.dateOfBirth),
              gender: _localizedGender(patient.gender, s),
            ),
            SizedBox(height: 22.h),

            // 3. Clinical Basics Section
            _SectionTitle(title: s.clinicalBasicsSection),
            SizedBox(height: 10.h),
            ClinicalBasicsRow(
              bloodType: BloodTypeHelper.toUiValue(patient.bloodType) ?? '--',
              weight: patient.weightKg != null
                  ? patient.weightKg!.toStringAsFixed(
                      patient.weightKg! % 1 == 0 ? 0 : 1,
                    )
                  : '--',
              height: patient.heightCm != null
                  ? patient.heightCm!.toStringAsFixed(0)
                  : '--',
            ),
            SizedBox(height: 22.h),

            // 4. Emergency Contact Section
            _SectionTitle(title: s.emergencyContactSection),
            SizedBox(height: 10.h),
            EmergencyContactCard(
              contactName: patient.emergencyContactName ?? '--',
              contactPhone: patient.emergencyContactPhone ?? '--',
            ),
            SizedBox(height: 18.h),

            // 5. Open Clinical Summary Banner
            ClinicalSummaryBanner(
              onTap: () {
                context.pushNamed(
                  Routes.clinicalSummaryScreen,
                  arguments: context.read<PatientProfileCubit>(),
                );
              },
            ),
          ],
        ),
      ),
    );
  }

  String _maskNationalId(String id) {
    if (id.length < 9) return id;
    return '${id.substring(0, 7)}••••••${id.substring(id.length - 2)}';
  }

  String _formatDob(DateTime dob, bool isRtl) {
    return DateFormat('d MMM yyyy', isRtl ? 'ar' : 'en').format(dob);
  }

  int _calculateAge(DateTime dob) {
    final now = DateTime.now();
    int age = now.year - dob.year;
    if (now.month < dob.month ||
        (now.month == dob.month && now.day < dob.day)) {
      age--;
    }
    return age;
  }

  String _localizedGender(String gender, S s) {
    return switch (gender.toLowerCase()) {
      'male' => s.maleOption,
      'female' => s.femaleOption,
      _ => gender,
    };
  }
}

class _SectionTitle extends StatelessWidget {
  final String title;
  const _SectionTitle({required this.title});

  @override
  Widget build(BuildContext context) {
    return Text(
      title,
      style: AppTextStyles.caption.copyWith(
        fontSize: 15.sp,
        fontWeight: FontWeight.w700,
        color: AppColors.muted,
        letterSpacing: Directionality.of(context) == TextDirection.ltr
            ? 0.6
            : 0,
      ),
    );
  }
}
