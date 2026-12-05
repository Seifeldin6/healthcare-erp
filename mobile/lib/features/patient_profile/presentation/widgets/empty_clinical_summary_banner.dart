import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class EmptyClinicalSummaryBanner extends StatelessWidget {
  final VoidCallback onStartTap;
  const EmptyClinicalSummaryBanner({super.key, required this.onStartTap});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    return Container(
      padding: EdgeInsets.all(18.w),
      decoration: BoxDecoration(
        color: AppColors.primaryTint,
        borderRadius: BorderRadius.circular(24.r),
      ),
      child: Column(
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Container(
                width: 48.h,
                height: 48.h,
                decoration: BoxDecoration(
                  color: AppColors.surface,
                  borderRadius: BorderRadius.circular(16.r),
                ),
                alignment: Alignment.center,
                child: Icon(
                  Icons.medical_services_outlined,
                  size: 24.sp,
                  color: AppColors.primary,
                ),
              ),
              SizedBox(width: 14.w),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      s.nothingRecordedYetTitle,
                      style: AppTextStyles.heading18InkSemiBold,
                    ),
                    SizedBox(height: 4.h),
                    Text(
                      s.nothingRecordedYetSubtitle,
                      style: AppTextStyles.caption13BodyRegular,
                    ),
                  ],
                ),
              ),
            ],
          ),
          SizedBox(height: 16.h),
          AppPrimaryButton(
            text: s.startWithAllergies,
            onPressed: onStartTap,
            prefixIcon: LucideIcons.plus,
            iconSize: 22.sp,
            textStyle: AppTextStyles.body16WhiteSemiBold,
          ),
        ],
      ),
    );
  }
}
