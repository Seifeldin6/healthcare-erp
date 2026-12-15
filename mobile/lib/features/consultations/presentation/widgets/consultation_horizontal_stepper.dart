import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ConsultationHorizontalStepper extends StatelessWidget {
  final ConsultationStatus status;

  const ConsultationHorizontalStepper({super.key, required this.status});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final steps = [
      s.consultationStepRequested,
      s.consultationStepAccepted,
      s.consultationStepPaid,
      s.consultationStepChat,
      s.consultationStepCompleted,
    ];

    final activeIndex = switch (status) {
      ConsultationStatus.pending => 1,
      ConsultationStatus.acceptedAwaitingPayment => 2,
      ConsultationStatus.activeChat => 3,
      ConsultationStatus.completed => 5,
      _ => 0,
    };

    final activeColor = status == ConsultationStatus.pending
        ? AppColors.warningDot
        : AppColors.conditionText;
    final activeTextColor = status == ConsultationStatus.pending
        ? AppColors.warmInk
        : AppColors.conditionText;

    return Container(
      padding: EdgeInsetsDirectional.symmetric(
        horizontal: 10.w,
        vertical: 14.h,
      ),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(18.r),
        border: Border.all(color: AppColors.navBorder),
      ),
      child: Column(
        children: [
          Row(
            children: [
              for (int i = 0; i < steps.length; i++) ...[
                Expanded(
                  child: Row(
                    children: [
                      Expanded(
                        child: i == 0
                            ? const SizedBox.shrink()
                            : Container(
                                height: 2.h,
                                color: i <= activeIndex
                                    ? AppColors.primary
                                    : AppColors.line,
                              ),
                      ),
                      _StepCircle(
                        isCompleted: i < activeIndex,
                        isActive: i == activeIndex,
                        activeColor: activeColor,
                      ),
                      Expanded(
                        child: i == steps.length - 1
                            ? const SizedBox.shrink()
                            : Container(
                                height: 2.h,
                                color: i < activeIndex
                                    ? AppColors.primary
                                    : AppColors.line,
                              ),
                      ),
                    ],
                  ),
                ),
              ],
            ],
          ),
          SizedBox(height: 8.h),
          Row(
            children: [
              for (int i = 0; i < steps.length; i++)
                Expanded(
                  child: Text(
                    steps[i],
                    textAlign: TextAlign.center,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: i < activeIndex
                        ? AppTextStyles.caption11SuccessMedium.copyWith(
                            color: AppColors.ink,
                            fontWeight: FontWeight.w700,
                          )
                        : i == activeIndex
                        ? AppTextStyles.caption11SuccessMedium.copyWith(
                            color: activeTextColor,
                            fontWeight: FontWeight.w700,
                          )
                        : AppTextStyles.caption11MutedRegular,
                  ),
                ),
            ],
          ),
        ],
      ),
    );
  }
}

class _StepCircle extends StatelessWidget {
  final bool isCompleted;
  final bool isActive;
  final Color activeColor;

  const _StepCircle({
    required this.isCompleted,
    required this.isActive,
    required this.activeColor,
  });

  @override
  Widget build(BuildContext context) {
    if (isCompleted) {
      return Container(
        width: 24.w,
        height: 24.w,
        decoration: const BoxDecoration(
          color: AppColors.primary,
          shape: BoxShape.circle,
        ),
        child: Icon(LucideIcons.check, size: 13.sp, color: AppColors.surface),
      );
    }

    if (isActive) {
      return Container(
        width: 24.w,
        height: 24.w,
        decoration: BoxDecoration(
          color: AppColors.surface,
          shape: BoxShape.circle,
          border: Border.all(color: activeColor, width: 2.w),
        ),
        alignment: Alignment.center,
        child: Container(
          width: 7.w,
          height: 7.w,
          decoration: BoxDecoration(color: activeColor, shape: BoxShape.circle),
        ),
      );
    }

    return Container(
      width: 24.w,
      height: 24.w,
      decoration: BoxDecoration(
        color: AppColors.surface,
        shape: BoxShape.circle,
        border: Border.all(color: AppColors.line, width: 1.5.w),
      ),
    );
  }
}
