import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ConsultationStatusBadge extends StatelessWidget {
  final ConsultationStatus status;
  final String rawStatus;
  final Color? backgroundColor;
  final EdgeInsetsGeometry? padding;
  final double? dotSize;
  final double? iconSize;
  final TextStyle? textStyle;

  const ConsultationStatusBadge({
    super.key,
    required this.status,
    required this.rawStatus,
    this.backgroundColor,
    this.padding,
    this.dotSize,
    this.iconSize,
    this.textStyle,
  });

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final (label, defaultBackground, foreground, dot) = switch (status) {
      ConsultationStatus.pending => (
        s.consultationStatusPending,
        AppColors.warningTint,
        AppColors.warmInk,
        AppColors.warningDot,
      ),
      ConsultationStatus.acceptedAwaitingPayment => (
        s.consultationStatusAcceptedAwaitingPayment,
        AppColors.primaryTint,
        AppColors.primary,
        AppColors.primary,
      ),
      ConsultationStatus.activeChat => (
        s.chatMockupActiveStatus,
        AppColors.successTint,
        AppColors.success,
        AppColors.availableDot,
      ),
      ConsultationStatus.completed => (
        s.consultationStatusCompleted,
        AppColors.primaryTint,
        AppColors.primary,
        AppColors.primary,
      ),
      ConsultationStatus.rejected => (
        s.consultationStatusRejected,
        AppColors.errorTint,
        AppColors.error,
        AppColors.errorDot,
      ),
      ConsultationStatus.expired => (
        s.consultationStatusExpired,
        AppColors.neutralTint,
        AppColors.muted,
        AppColors.subtleMuted,
      ),
      ConsultationStatus.cancelled => (
        s.consultationStatusCancelled,
        AppColors.neutralTint,
        AppColors.muted,
        AppColors.subtleMuted,
      ),
      ConsultationStatus.unknown => (
        rawStatus,
        AppColors.neutralTint,
        AppColors.muted,
        AppColors.subtleMuted,
      ),
    };

    final resolvedDotSize = dotSize ?? 6.w;
    final resolvedTextStyle = (textStyle ?? AppTextStyles.caption12PrimaryBold)
        .copyWith(color: foreground);

    return Container(
      padding:
          padding ??
          EdgeInsetsDirectional.symmetric(horizontal: 10.w, vertical: 4.h),
      decoration: ShapeDecoration(
        color: backgroundColor ?? defaultBackground,
        shape: const StadiumBorder(),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (status == ConsultationStatus.completed)
            Icon(LucideIcons.check, size: iconSize ?? 13.sp, color: dot)
          else
            Container(
              width: resolvedDotSize,
              height: resolvedDotSize,
              decoration: BoxDecoration(color: dot, shape: BoxShape.circle),
            ),
          SizedBox(width: 6.w),
          Flexible(
            child: Text(
              label,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: resolvedTextStyle,
            ),
          ),
        ],
      ),
    );
  }
}
