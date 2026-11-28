import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_basics_row.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_summary_banner.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/personal_info_card.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/profile_header_card.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class PatientProfileScreen extends StatelessWidget {
  const PatientProfileScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;
    return SafeArea(
      child: SingleChildScrollView(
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
            ProfileHeaderCard(
              fullName: "Sara Ahmed Mostaf",
              email: "sara.ahmed@gmail.com",
            ),
            SizedBox(height: 22.h),

            // 2. Personal Information Section
            _SectionTitle(title: s.personalInformationSection),
            SizedBox(height: 10.h),
            PersonalInfoCard(
              maskedNationalId: '2980101••••••68',
              formattedDob: isRtl ? '1 يناير 1998' : '1 Jan 1998',
              age: 28,
              gender: s.femaleOption,
            ),
            SizedBox(height: 22.h),

            // 3. Clinical Basics Section
            _SectionTitle(title: s.clinicalBasicsSection),
            SizedBox(height: 10.h),
            const ClinicalBasicsRow(
              bloodType: 'O+',
              weight: '62.5',
              height: '165',
            ),
            SizedBox(height: 18.h),

            // 4. Open Clicical Summary Banner
            ClinicalSummaryBanner(onTap: () {}),
          ],
        ),
      ),
    );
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
