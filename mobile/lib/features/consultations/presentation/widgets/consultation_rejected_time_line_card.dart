import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/theme/font_weight_helper.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/helpers/consultation_formatters.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ConsultationRejectedTimelineCard extends StatelessWidget {
  final ConsultationDetailsEntity details;

  const ConsultationRejectedTimelineCard({super.key, required this.details});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final requestedText = details.requestedAt != null
        ? ConsultationFormatters.dateTime(
            languageCode,
            details.requestedAt!,
          )
        : null;
    final rejectedDate = details.cancelledAt ?? details.completedAt;
    final rejectedText = rejectedDate != null
        ? ConsultationFormatters.dateTime(languageCode, rejectedDate)
        : null;

    return Container(
      width: double.infinity,
      padding: EdgeInsetsDirectional.all(16.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(20.r),
        border: Border.all(color: AppColors.line),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            s.consultationTimelineHeader.toUpperCase(),
            style: AppTextStyles.caption13MutedRegular.copyWith(
              fontWeight: FontWeightHelper.bold,
              letterSpacing: 0.6,
            ),
          ),
          SizedBox(height: 14.h),
          _TimelineItem(
            icon: LucideIcons.check,
            circleColor: AppColors.primary,
            title: s.consultationStepRequested,
            titleColor: AppColors.ink,
            subtitle: requestedText,
            showConnector: true,
          ),
          _TimelineItem(
            icon: LucideIcons.x,
            circleColor: AppColors.error,
            title: s.consultationTimelineRejectedFinal,
            titleColor: AppColors.error,
            subtitle: rejectedText,
            showConnector: false,
          ),
        ],
      ),
    );
  }
}

class _TimelineItem extends StatelessWidget {
  final IconData icon;
  final Color circleColor;
  final String title;
  final Color titleColor;
  final String? subtitle;
  final bool showConnector;

  const _TimelineItem({
    required this.icon,
    required this.circleColor,
    required this.title,
    required this.titleColor,
    required this.subtitle,
    required this.showConnector,
  });

  @override
  Widget build(BuildContext context) {
    return IntrinsicHeight(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          SizedBox(
            width: 24.w,
            child: Column(
              children: [
                Container(
                  width: 24.w,
                  height: 24.w,
                  decoration: BoxDecoration(
                    color: circleColor,
                    shape: BoxShape.circle,
                  ),
                  child: Icon(icon, size: 13.sp, color: AppColors.surface),
                ),
                if (showConnector)
                  Expanded(
                    child: Container(
                      width: 1.5.w,
                      color: AppColors.line,
                    ),
                  ),
              ],
            ),
          ),
          SizedBox(width: 12.w),
          Expanded(
            child: Padding(
              padding: EdgeInsetsDirectional.only(
                bottom: showConnector ? 14.h : 0,
              ),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    title,
                    style: AppTextStyles.body15InkRegular.copyWith(
                      fontWeight: FontWeightHelper.bold,
                      color: titleColor,
                    ),
                  ),
                  if (subtitle != null) ...[
                    SizedBox(height: 2.h),
                    Text(
                      subtitle!,
                      style: AppTextStyles.caption13MutedRegular,
                    ),
                  ],
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}