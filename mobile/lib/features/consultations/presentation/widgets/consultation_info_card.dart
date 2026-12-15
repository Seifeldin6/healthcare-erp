import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/initials_helper.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/theme/font_weight_helper.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/helpers/consultation_formatters.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:intl/intl.dart' hide TextDirection;

class ConsultationInfoCard extends StatelessWidget {
  final ConsultationDetailsEntity details;

  const ConsultationInfoCard({super.key, required this.details});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final isRtl = Directionality.of(context) == TextDirection.rtl;
    final isRejected = details.status == ConsultationStatus.rejected;

    final apiName = details.consultantName?.trim() ?? '';
    final name = apiName.isEmpty ? s.consultationUnknownPharmacist : apiName;
    final apiSpec = details.consultantSpecialization?.trim() ?? '';
    final specialization = apiSpec.isEmpty
        ? s.consultationDefaultSpecialization
        : apiSpec;
    final referenceCode = ConsultationFormatters.reference(details.id);

    final complaintWidget = Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          s.consultationYourComplaint,
          style: AppTextStyles.caption12MutedSemiBold.copyWith(height: 16 / 12),
        ),
        SizedBox(height: 4.h),
        Text(
          details.symptoms,
          textDirection: Bidi.detectRtlDirectionality(details.symptoms)
              ? TextDirection.rtl
              : TextDirection.ltr,
          textAlign: isRtl ? TextAlign.right : TextAlign.left,
          style: AppTextStyles.body14MutedRegular.copyWith(
            color: AppColors.ink,
            height: 20 / 14,
          ),
        ),
      ],
    );

    return Container(
      width: double.infinity,
      padding: EdgeInsetsDirectional.all(16.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(18.r),
        border: Border.all(color: AppColors.navBorder),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              CircleAvatar(
                radius: 24.r,
                backgroundColor: AppColors.avatarTint,
                child: Text(
                  InitialsHelper.getInitials(name),
                  style: AppTextStyles.label14PrimaryBold.copyWith(
                    fontSize: 16.sp,
                  ),
                ),
              ),
              SizedBox(width: 12.w),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      name,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: AppTextStyles.label15InkBold.copyWith(
                        fontSize: 16.sp,
                        height: 22 / 16,
                      ),
                    ),
                    SizedBox(height: 2.h),
                    Text(
                      specialization,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: AppTextStyles.caption13MutedRegular.copyWith(
                        height: 18 / 13,
                      ),
                    ),
                  ],
                ),
              ),
              if (isRejected) ...[
                SizedBox(width: 8.w),
                Text(
                  referenceCode,
                  style: AppTextStyles.caption13InkSemiBold.copyWith(
                    color: AppColors.muted,
                    height: 18 / 13,
                  ),
                ),
              ],
            ],
          ),
          if (isRejected) ...[
            SizedBox(height: 14.h),
            Container(
              width: double.infinity,
              padding: EdgeInsetsDirectional.all(12.w),
              decoration: BoxDecoration(
                color: AppColors.neutralTint,
                borderRadius: BorderRadius.circular(12.r),
              ),
              child: complaintWidget,
            ),
          ] else ...[
            Divider(height: 24.h, color: AppColors.navBorder),
            complaintWidget,
            SizedBox(height: 14.h),
            if (details.requestedAt != null)
              _MetaRow(
                label: s.consultationStepRequested,
                value: ConsultationFormatters.dateTime(
                  languageCode,
                  details.requestedAt!,
                ),
              ),
            if (details.status == ConsultationStatus.pending)
              _MetaRow(
                label: s.consultationClinicalSummary,
                value: details.clinicalSummaryShared
                    ? s.consultationClinicalSummaryShared
                    : s.consultationClinicalSummaryNotShared,
                valueColor: details.clinicalSummaryShared
                    ? AppColors.primary
                    : AppColors.muted,
              ),
            if (details.status == ConsultationStatus.acceptedAwaitingPayment &&
                details.acceptedAt != null)
              _MetaRow(
                label: s.consultationStepAccepted,
                value: ConsultationFormatters.dateTime(
                  languageCode,
                  details.acceptedAt!,
                ),
              ),
            _MetaRow(
              label: s.consultationReference,
              value: referenceCode,
              isLast: true,
            ),
          ],
        ],
      ),
    );
  }
}

class _MetaRow extends StatelessWidget {
  final String label;
  final String value;
  final Color? valueColor;
  final bool isLast;

  const _MetaRow({
    required this.label,
    required this.value,
    this.valueColor,
    this.isLast = false,
  });

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsetsDirectional.only(bottom: isLast ? 0 : 10.h),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          Text(
            label,
            style: AppTextStyles.body14MutedRegular.copyWith(height: 20 / 14),
          ),
          SizedBox(width: 12.w),
          Flexible(
            child: Text(
              value,
              textAlign: TextAlign.end,
              style: AppTextStyles.body14MutedRegular.copyWith(
                fontWeight: FontWeightHelper.semiBold,
                height: 20 / 14,
                color: valueColor ?? AppColors.ink,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
