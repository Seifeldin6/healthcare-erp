import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// One pharmacist in the list. The title is the pharmacist's name (or the
/// specialization when the API sends no name).
class PharmacistCard extends StatelessWidget {
  const PharmacistCard({super.key, required this.pharmacist, this.onTap});

  final PharmacistEntity pharmacist;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final available = pharmacist.isAvailableForRequests;
    final bio = pharmacist.bio?.trim();
    final subtitle = pharmacist.fullName == null
        ? null
        : specializationLabel(s, pharmacist.specialization);
    final description = available
        ? (bio == null || bio.isEmpty ? subtitle : bio)
        : s.pharmacistNotTakingRequests;

    return Material(
      color: AppColors.surface,
      borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        child: Container(
          padding: EdgeInsets.all(AppDimensions.spacing16.w),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
            border: Border.all(color: AppColors.line),
          ),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Container(
                width: 44.w,
                height: 44.w,
                decoration: BoxDecoration(
                  color: available
                      ? AppColors.primaryTint
                      : AppColors.skeletonBg,
                  shape: BoxShape.circle,
                ),
                child: Icon(
                  Icons.medical_services_outlined,
                  color: available ? AppColors.primary : AppColors.muted,
                  size: 22.sp,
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
                            maxLines: 2,
                            overflow: TextOverflow.ellipsis,
                            style: AppTextStyles.label15InkBold,
                          ),
                        ),
                        SizedBox(width: AppDimensions.spacing6.w),
                        Icon(
                          Icons.verified_rounded,
                          size: 16.sp,
                          color: AppColors.availableDot,
                        ),
                      ],
                    ),
                    if (description != null) ...[
                      SizedBox(height: AppDimensions.spacing6.h),
                      Text(
                        description,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: AppTextStyles.caption12MutedRegular,
                      ),
                    ],
                  ],
                ),
              ),
              SizedBox(width: AppDimensions.spacing12.w),
              Column(
                crossAxisAlignment: CrossAxisAlignment.end,
                children: [
                  Text(
                    formatFee(pharmacist.consultationFee),
                    style: AppTextStyles.label15PrimaryBold,
                  ),
                  SizedBox(height: AppDimensions.spacing4.h),
                  Text(
                    s.currencyEgp,
                    style: AppTextStyles.caption12MutedRegular,
                  ),
                  SizedBox(height: AppDimensions.spacing8.h),
                  Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Container(
                        width: 7.w,
                        height: 7.w,
                        decoration: BoxDecoration(
                          color: available
                              ? AppColors.availableDot
                              : AppColors.muted,
                          shape: BoxShape.circle,
                        ),
                      ),
                      SizedBox(width: AppDimensions.spacing4.w),
                      Text(
                        available ? s.pharmacistAvailable : s.pharmacistBusy,
                        style: available
                            ? AppTextStyles.caption12SuccessSemiBold
                            : AppTextStyles.caption12MutedSemiBold,
                      ),
                    ],
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}
