import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Small card that shows who the request is going to and the fee.
class RequestPharmacistSummary extends StatelessWidget {
  const RequestPharmacistSummary({
    super.key,
    required this.pharmacist,
    this.showFee = true,
  });

  final PharmacistEntity pharmacist;
  final bool showFee;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Container(
      padding: EdgeInsets.all(AppDimensions.spacing12.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        border: Border.all(color: AppColors.line),
      ),
      child: Row(
        children: [
          Container(
            width: 44.w,
            height: 44.w,
            alignment: Alignment.center,
            decoration: const BoxDecoration(
              color: AppColors.primaryTint,
              shape: BoxShape.circle,
            ),
            child: Text(
              pharmacistInitials(pharmacist.fullName),
              style: AppTextStyles.label15PrimaryBold,
            ),
          ),
          SizedBox(width: AppDimensions.spacing12.w),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Flexible(
                      child: Text(
                        pharmacistTitle(s, pharmacist),
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: AppTextStyles.label15InkBold,
                      ),
                    ),
                    SizedBox(width: AppDimensions.spacing4.w),
                    Icon(
                      Icons.verified_rounded,
                      size: 16.sp,
                      color: AppColors.primary,
                    ),
                  ],
                ),
                SizedBox(height: AppDimensions.spacing4.h),
                Text(
                  specializationLabel(s, pharmacist.specialization),
                  style: AppTextStyles.caption12MutedRegular,
                ),
              ],
            ),
          ),
          if (showFee)
            Column(
              crossAxisAlignment: CrossAxisAlignment.end,
              children: [
                Text(
                  '${formatFee(pharmacist.consultationFee)} ${s.currencyEgp}',
                  style: AppTextStyles.label15PrimaryBold,
                ),
                SizedBox(height: AppDimensions.spacing4.h),
                Text(
                  s.consultationFeeLabel,
                  style: AppTextStyles.caption12MutedRegular,
                ),
              ],
            ),
        ],
      ),
    );
  }
}
