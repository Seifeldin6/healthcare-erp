import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/generated/l10n.dart';

class PersonalInfoCard extends StatelessWidget {
  final String maskedNationalId;
  final String formattedDob;
  final int age;
  final String gender;
  const PersonalInfoCard({
    super.key,
    required this.maskedNationalId,
    required this.formattedDob,
    required this.age,
    required this.gender,
  });

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    return Container(
      padding: EdgeInsets.symmetric(horizontal: 16.w, vertical: 6.h),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(20.r),
      //  border: Border.all(color: AppColors.line, width: 1),
      ),
      child: Column(
        children: [
          _InfoRow(
            label: s.nationalIdLabel,
            valueWidget: Text(
              maskedNationalId,
              textDirection: TextDirection.ltr,
              style: AppTextStyles.body15InkSemiBold,
            ),
          ),
          Divider(
            height: 1,
            thickness: 1,
            color: AppColors.line.withValues(alpha: 0.6),
          ),
          _InfoRow(
            label: s.dateOfBirthLabel,
            valueWidget: Text.rich(
              TextSpan(
                text: formattedDob,
                style: AppTextStyles.body.copyWith(
                  fontSize: 15.sp,
                  fontWeight: FontWeight.w600,
                  color: AppColors.ink,
                ),
                children: [
                  TextSpan(
                    text: ' · ${s.yearsOld(age)}',
                    style: AppTextStyles.caption.copyWith(
                      fontSize: 15.sp,
                      color: AppColors.muted,
                      fontWeight: FontWeight.w500,
                    ),
                  ),
                ],
              ),
            ),
          ),
          Divider(
            height: 1,
            thickness: 1,
            color: AppColors.line.withValues(alpha: 0.6),
          ),
          _InfoRow(
            label: s.genderLabel,
            valueWidget: Text(
              gender,
              textDirection: TextDirection.ltr,
              style: AppTextStyles.body15InkSemiBold,
            ),
          ),
        ],
      ),
    );
  }
}

class _InfoRow extends StatelessWidget {
  final String label;
  final Widget valueWidget;
  const _InfoRow({required this.label, required this.valueWidget});

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.symmetric(vertical: 14.h),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          Text(label, style: AppTextStyles.body14MutedRegular),
          SizedBox(width: 12.w),
          Flexible(child: valueWidget),
        ],
      ),
    );
  }
}
