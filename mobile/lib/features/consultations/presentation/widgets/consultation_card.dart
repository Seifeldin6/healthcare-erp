import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/helpers/initials_helper.dart';
import 'package:healthcare_app/core/routing/routes.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/helpers/consultation_formatters.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_status_badge.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:intl/intl.dart' hide TextDirection;
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ConsultationCard extends StatelessWidget {
  static const List<(Color, Color)> _avatarColors = [
    (AppColors.avatarTint, AppColors.primary),
    (AppColors.conditionBg, AppColors.conditionText),
    (AppColors.warningTint, AppColors.warmInk),
    (AppColors.neutralTint, AppColors.body),
  ];

  final ConsultationEntity consultation;

  const ConsultationCard({super.key, required this.consultation});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final isRtl = Directionality.of(context) == TextDirection.rtl;

    final apiName = consultation.consultantName?.trim() ?? '';
    final name = apiName.isEmpty ? s.consultationUnknownPharmacist : apiName;
    final colorSeed = consultation.consultantProfileId.codeUnits.fold(
      0,
      (sum, unit) => sum + unit,
    );
    final (avatarBackground, avatarForeground) =
        _avatarColors[colorSeed % _avatarColors.length];
    final requestedAt = consultation.requestedAt;
    final showPrice =
        consultation.status == ConsultationStatus.activeChat ||
        consultation.status == ConsultationStatus.completed;

    return Material(
      color: AppColors.surface,
      borderRadius: BorderRadius.circular(20.r),
      child: InkWell(
        borderRadius: BorderRadius.circular(20.r),
        onTap: () {
          context.pushNamed(
            Routes.consultationDetailsScreen,
            arguments: consultation.id,
          );
        },
        child: Container(
          padding: EdgeInsetsDirectional.all(14.w),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(20.r),
            border: Border.all(color: AppColors.navBorder),
          ),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              CircleAvatar(
                radius: 22.r,
                backgroundColor: avatarBackground,
                child: Text(
                  InitialsHelper.getInitials(name),
                  style: AppTextStyles.label15InkBold.copyWith(
                    color: avatarForeground,
                  ),
                ),
              ),
              SizedBox(width: 12.w),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: Text(
                            name,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: AppTextStyles.label15InkBold,
                          ),
                        ),
                        if (requestedAt != null) ...[
                          SizedBox(width: 8.w),
                          Text(
                            ConsultationFormatters.date(
                              s,
                              languageCode,
                              requestedAt,
                            ),
                            style: AppTextStyles.caption12MutedRegular,
                          ),
                        ],
                      ],
                    ),
                    Text(
                      consultation.symptoms.replaceAll('\n', ' '),
                      textDirection:
                          Bidi.detectRtlDirectionality(consultation.symptoms)
                          ? TextDirection.rtl
                          : TextDirection.ltr,
                      textAlign: isRtl ? TextAlign.right : TextAlign.left,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: AppTextStyles.caption13BodyRegular,
                    ),
                    SizedBox(height: 8.h),
                    Row(
                      children: [
                        Expanded(
                          child: Align(
                            alignment: AlignmentDirectional.centerStart,
                            child: ConsultationStatusBadge(
                              status: consultation.status,
                              rawStatus: consultation.rawStatus,
                            ),
                          ),
                        ),
                        if (showPrice) ...[
                          Text(
                            ConsultationFormatters.price(s, consultation.fee),
                            style: AppTextStyles.label15InkBold,
                          ),
                          SizedBox(width: 12.w),
                        ],
                        Icon(
                          isRtl
                              ? LucideIcons.chevronLeft
                              : LucideIcons.chevronRight,
                          size: 20.sp,
                          color: AppColors.subtleMuted,
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
