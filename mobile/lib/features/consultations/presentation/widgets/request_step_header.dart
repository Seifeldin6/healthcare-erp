import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// "Step 1 of 2" with one thin bar segment per step.
class RequestStepHeader extends StatelessWidget {
  const RequestStepHeader({
    super.key,
    required this.current,
    required this.total,
  });

  final int current;
  final int total;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          s.stepOfTotal(current, total),
          style: AppTextStyles.caption12PrimaryBold,
        ),
        SizedBox(height: AppDimensions.spacing8.h),
        Row(
          children: [
            for (var i = 1; i <= total; i++) ...[
              if (i > 1) SizedBox(width: AppDimensions.spacing8.w),
              Expanded(
                child: Container(
                  height: 4.h,
                  decoration: BoxDecoration(
                    color: i <= current
                        ? AppColors.primary
                        : AppColors.indicatorInactive,
                    borderRadius: BorderRadius.circular(4.r),
                  ),
                ),
              ),
            ],
          ],
        ),
      ],
    );
  }
}
