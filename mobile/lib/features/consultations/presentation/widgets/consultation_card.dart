import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/date_formatter_helper.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/helpers/consultation_ui_helpers.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// One consultation in the history list: the pharmacist (when the API sends
/// the name), the patient's own description of the problem and the fee.
class ConsultationCard extends StatelessWidget {
  const ConsultationCard({super.key, required this.consultation, this.onTap});

  final ConsultationEntity consultation;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isArabic = Localizations.localeOf(context).languageCode == 'ar';
    final style = consultationStatusStyle(s, consultation.status);
    final date = DateFormatterHelper.formatReadableDate(
      consultation.requestedAtUtc?.toLocal(),
      isArabic: isArabic,
    );

    return Material(
      color: AppColors.surface,
      borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        child: Container(
          width: double.infinity,
          padding: EdgeInsets.all(AppDimensions.spacing16.w),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
            border: Border.all(color: AppColors.line),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Container(
                    padding: EdgeInsets.symmetric(
                      horizontal: AppDimensions.spacing12.w,
                      vertical: AppDimensions.spacing4.h,
                    ),
                    decoration: BoxDecoration(
                      color: style.background,
                      borderRadius: BorderRadius.circular(20.r),
                    ),
                    child: Text(
                      style.label,
                      style: AppTextStyles.caption12MutedSemiBold.copyWith(
                        color: style.foreground,
                      ),
                    ),
                  ),
                  const Spacer(),
                  Text(date, style: AppTextStyles.caption12MutedRegular),
                ],
              ),
              if (consultation.pharmacistName != null) ...[
                SizedBox(height: AppDimensions.spacing12.h),
                Row(
                  children: [
                    CircleAvatar(
                      radius: 14.r,
                      backgroundColor: AppColors.primaryTint,
                      child: Text(
                        pharmacistInitials(consultation.pharmacistName),
                        style: AppTextStyles.caption12MutedSemiBold.copyWith(
                          color: AppColors.primary,
                        ),
                      ),
                    ),
                    SizedBox(width: AppDimensions.spacing8.w),
                    Expanded(
                      child: Text(
                        consultation.pharmacistName!,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: AppTextStyles.label14InkSemiBold,
                      ),
                    ),
                  ],
                ),
              ],
              SizedBox(height: AppDimensions.spacing12.h),
              Text(
                consultation.symptoms,
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                style: AppTextStyles.label15InkBold,
              ),
              SizedBox(height: AppDimensions.spacing8.h),
              Text(
                '${formatFee(consultation.agreedFeeAmount)} ${s.currencyEgp}',
                style: AppTextStyles.label14PrimaryBold,
              ),
            ],
          ),
        ),
      ),
    );
  }
}