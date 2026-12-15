import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/helpers/consultation_formatters.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_status_badge.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:intl/intl.dart' hide TextDirection;
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ConsultationStatusHeroCard extends StatelessWidget {
  final ConsultationDetailsEntity details;

  const ConsultationStatusHeroCard({super.key, required this.details});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final apiName = details.consultantName?.trim() ?? '';
    final name = apiName.isEmpty ? s.consultationUnknownPharmacist : apiName;

    final (
      cardBg,
      iconOuterBg,
      iconColor,
      icon,
      title,
      subtitle,
    ) = switch (details.status) {
      ConsultationStatus.pending => (
        AppColors.warningTint,
        AppColors.warmTint,
        AppColors.warmInk,
        LucideIcons.hourglass,
        s.consultationPendingTitle,
        s.consultationPendingSubtitle(name),
      ),
      ConsultationStatus.acceptedAwaitingPayment => (
        AppColors.privacyBannerBg,
        AppColors.conditionBg,
        AppColors.conditionText,
        LucideIcons.circleCheck,
        s.consultationAcceptedTitle,
        s.consultationAcceptedSubtitle(name),
      ),
      ConsultationStatus.rejected => (
        AppColors.errorTint,
        AppColors.allergyBg,
        AppColors.error,
        LucideIcons.circleX,
        s.consultationRejectedTitle,
        s.consultationRejectedSubtitle,
      ),
      _ => (
        AppColors.neutralTint,
        AppColors.line,
        AppColors.muted,
        LucideIcons.info,
        details.rawStatus,
        '',
      ),
    };

    return Container(
      width: double.infinity,
      padding: EdgeInsetsDirectional.fromSTEB(16.w, 22.h, 16.w, 16.h),
      decoration: BoxDecoration(
        color: cardBg,
        borderRadius: BorderRadius.circular(24.r),
      ),
      child: Column(
        children: [
          Container(
            width: 96.w,
            height: 96.w,
            decoration: BoxDecoration(
              color: iconOuterBg.withValues(alpha: 0.7),
              shape: BoxShape.circle,
            ),
            alignment: Alignment.center,
            child: Container(
              width: 68.w,
              height: 68.w,
              decoration: const BoxDecoration(
                color: AppColors.surface,
                shape: BoxShape.circle,
              ),
              child: Icon(icon, size: 32.sp, color: iconColor),
            ),
          ),
          SizedBox(height: 14.h),
          ConsultationStatusBadge(
            status: details.status,
            rawStatus: details.rawStatus,
            backgroundColor: AppColors.surface,
            padding: EdgeInsetsDirectional.symmetric(
              horizontal: 14.w,
              vertical: 6.h,
            ),
            dotSize: 8.w,
            iconSize: 15.sp,
            textStyle: AppTextStyles.caption13InkSemiBold,
          ),
          SizedBox(height: 12.h),
          Text(
            title,
            textAlign: TextAlign.center,
            style: AppTextStyles.heading22InkExtraBold,
          ),
          if (subtitle.isNotEmpty) ...[
            SizedBox(height: 6.h),
            Padding(
              padding: EdgeInsetsDirectional.symmetric(horizontal: 8.w),
              child: Text(
                subtitle,
                textAlign: TextAlign.center,
                style: AppTextStyles.body14BodyRegular,
              ),
            ),
          ],
          if (details.status == ConsultationStatus.pending) ...[
            SizedBox(height: 16.h),
            _PendingTimerBox(details: details, languageCode: languageCode),
          ] else if (details.status ==
              ConsultationStatus.acceptedAwaitingPayment) ...[
            SizedBox(height: 16.h),
            _AcceptedFeeBox(details: details, languageCode: languageCode),
          ] else if (details.status == ConsultationStatus.rejected) ...[
            SizedBox(height: 16.h),
            _RejectedReasonBox(reason: details.rejectionReason),
          ],
        ],
      ),
    );
  }
}

class _PendingTimerBox extends StatelessWidget {
  final ConsultationDetailsEntity details;
  final String languageCode;

  const _PendingTimerBox({required this.details, required this.languageCode});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final now = DateTime.now().toUtc();
    final expiresAt = details.expiresAt;
    final requestedAt = details.requestedAt;

    final int remainingMinutes;
    final double progress;

    if (expiresAt != null) {
      final diff = expiresAt.difference(now).inMinutes;
      remainingMinutes = diff > 0 ? diff : 0;
      if (requestedAt != null && expiresAt.isAfter(requestedAt)) {
        final total = expiresAt.difference(requestedAt).inSeconds;
        final elapsed = now.difference(requestedAt).inSeconds;
        progress = total > 0 ? (elapsed / total).clamp(0.05, 1.0) : 0.6;
      } else {
        progress = 0.6;
      }
    } else {
      remainingMinutes = 18;
      progress = 0.6;
    }

    return Container(
      width: double.infinity,
      padding: EdgeInsetsDirectional.all(14.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(16.r),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Container(
                width: 36.w,
                height: 36.w,
                decoration: const BoxDecoration(
                  color: AppColors.warningTint,
                  shape: BoxShape.circle,
                ),
                child: Icon(
                  LucideIcons.clock,
                  size: 18.sp,
                  color: AppColors.warmInk,
                ),
              ),
              SizedBox(width: 10.w),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      s.consultationTimeLeftToRespond,
                      style: AppTextStyles.caption12MutedRegular.copyWith(
                        height: 16 / 12,
                      ),
                    ),
                    SizedBox(height: 2.h),
                    Text(
                      s.consultationMinutesRemaining(remainingMinutes),
                      style: AppTextStyles.heading20InkExtraBoldLh26,
                    ),
                  ],
                ),
              ),
              if (expiresAt != null)
                Column(
                  crossAxisAlignment: CrossAxisAlignment.end,
                  children: [
                    Text(
                      s.consultationExpiresAround,
                      style: AppTextStyles.caption12MutedRegular.copyWith(
                        height: 16 / 12,
                      ),
                    ),
                    SizedBox(height: 2.h),
                    Text(
                      ConsultationFormatters.time(languageCode, expiresAt),
                      style: AppTextStyles.label14InkBold,
                    ),
                  ],
                ),
            ],
          ),
          SizedBox(height: 12.h),
          ClipRRect(
            borderRadius: BorderRadius.circular(4.r),
            child: LinearProgressIndicator(
              value: progress,
              minHeight: 5.h,
              backgroundColor: AppColors.warmTint,
              valueColor: const AlwaysStoppedAnimation<Color>(
                AppColors.warningDot,
              ),
            ),
          ),
          SizedBox(height: 10.h),
          Text(
            s.consultationPendingNote,
            style: AppTextStyles.caption12MutedRegular.copyWith(
              height: 16 / 12,
            ),
          ),
        ],
      ),
    );
  }
}

class _AcceptedFeeBox extends StatelessWidget {
  final ConsultationDetailsEntity details;
  final String languageCode;

  const _AcceptedFeeBox({required this.details, required this.languageCode});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final acceptedAt = details.acceptedAt;

    return Container(
      width: double.infinity,
      padding: EdgeInsetsDirectional.all(14.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(16.r),
      ),
      child: Column(
        children: [
          Row(
            children: [
              Container(
                width: 40.w,
                height: 40.w,
                decoration: BoxDecoration(
                  color: AppColors.privacyBannerBg,
                  borderRadius: BorderRadius.circular(20.r),
                ),
                child: Icon(
                  LucideIcons.creditCard,
                  size: 22.sp,
                  color: AppColors.conditionText,
                ),
              ),
              SizedBox(width: 10.w),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      s.consultationAgreedFee,
                      style: AppTextStyles.caption12MutedRegular.copyWith(
                        height: 16 / 12,
                      ),
                    ),
                    SizedBox(height: 2.h),
                    Text(
                      ConsultationFormatters.price(s, details.agreedFee ?? 0),
                      style: AppTextStyles.heading20InkExtraBoldLh26,
                    ),
                  ],
                ),
              ),
              if (acceptedAt != null)
                Column(
                  crossAxisAlignment: CrossAxisAlignment.end,
                  children: [
                    Text(
                      s.consultationAcceptedLabel,
                      style: AppTextStyles.caption12MutedRegular.copyWith(
                        height: 16 / 12,
                      ),
                    ),
                    SizedBox(height: 2.h),
                    Text(
                      ConsultationFormatters.time(languageCode, acceptedAt),
                      style: AppTextStyles.label14InkBold,
                    ),
                  ],
                ),
            ],
          ),
          SizedBox(height: 12.h),
          Container(
            width: double.infinity,
            padding: EdgeInsetsDirectional.all(10.w),
            decoration: BoxDecoration(
              color: AppColors.noticeBg,
              borderRadius: BorderRadius.circular(10.r),
            ),
            child: Row(
              children: [
                Icon(
                  LucideIcons.messageSquare,
                  size: 15.sp,
                  color: AppColors.primary,
                ),
                SizedBox(width: 8.w),
                Expanded(
                  child: Text(
                    s.consultationAcceptedPaymentNote,
                    style: AppTextStyles.caption12MutedRegular.copyWith(
                      color: AppColors.body,
                      height: 16 / 12,
                    ),
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _RejectedReasonBox extends StatelessWidget {
  final String? reason;

  const _RejectedReasonBox({required this.reason});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;
    final cleanReason = (reason ?? '').trim();

    return Container(
      width: double.infinity,
      padding: EdgeInsetsDirectional.all(14.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(16.r),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(
                LucideIcons.messageSquare,
                size: 16.sp,
                color: AppColors.error,
              ),
              SizedBox(width: 8.w),
              Text(
                s.consultationReasonFromPharmacist,
                style: AppTextStyles.caption13ErrorBold,
              ),
            ],
          ),
          if (cleanReason.isNotEmpty) ...[
            SizedBox(height: 8.h),
            Text(
              '“$cleanReason”',
              textDirection: Bidi.detectRtlDirectionality(cleanReason)
                  ? TextDirection.rtl
                  : TextDirection.ltr,
              textAlign: isRtl ? TextAlign.right : TextAlign.left,
              style: AppTextStyles.body15InkRegular,
            ),
          ],
          SizedBox(height: 8.h),
          Text(
            s.consultationRejectedReasonFootnote,
            style: AppTextStyles.caption12MutedRegular.copyWith(
              height: 16 / 12,
            ),
          ),
        ],
      ),
    );
  }
}
