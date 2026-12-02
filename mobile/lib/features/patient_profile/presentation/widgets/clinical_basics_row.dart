import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/generated/l10n.dart';

class ClinicalBasicsRow extends StatelessWidget {
  final String bloodType;
  final String weight;
  final String height;
  const ClinicalBasicsRow({
    super.key,
    required this.bloodType,
    required this.weight,
    required this.height,
  });

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    return Row(
      children: [
        Expanded(
          child: _MetricCard(
            title: s.bloodTypeLabel,
            value: bloodType,
            forceLtrValue: true,
          ),
        ),
        SizedBox(width: 10.w),
        Expanded(
          child: _MetricCard(
            title: s.weightLabel,
            value: weight,
            unit: s.kgUnit,
          ),
        ),
        SizedBox(width: 10.w),
        Expanded(
          child: _MetricCard(
            title: s.heightLabel,
            value: height,
            unit: s.cmUnit,
          ),
        ),
      ],
    );
  }
}

class _MetricCard extends StatelessWidget {
  final String title;
  final String value;
  final String? unit;
  final bool forceLtrValue;
  const _MetricCard({
    required this.title,
    required this.value,
    this.unit,
    this.forceLtrValue = false,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: EdgeInsets.symmetric(horizontal: 14.w, vertical: 14.h),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(18.r),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            title,
            style: AppTextStyles.caption.copyWith(
              fontSize: 12.sp,
              color: AppColors.muted,
            ),
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
          ),
          SizedBox(height: 6.h),
          Row(
            crossAxisAlignment: CrossAxisAlignment.baseline,
            textBaseline: TextBaseline.alphabetic,
            children: [
              Text(
                value,
                textDirection: forceLtrValue ? TextDirection.ltr : null,
                style: AppTextStyles.heading.copyWith(
                  fontSize: 18.sp,
                  fontWeight: FontWeight.w700,
                  color: AppColors.ink,
                ),
              ),
              if (unit != null) ...[
                SizedBox(width: 4.w),
                Text(
                  unit!,
                  style: AppTextStyles.caption.copyWith(
                    fontSize: 12.sp,
                    color: AppColors.muted,
                    fontWeight: FontWeight.w500,
                  ),
                ),
              ],
            ],
          ),
        ],
      ),
    );
  }
}
