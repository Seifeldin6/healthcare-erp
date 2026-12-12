import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/di/dependency_injection.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultation_status_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultation_status_state.dart';
import 'package:healthcare_app/features/consultations/presentation/helpers/consultation_ui_helpers.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/consultation_chat_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/herbal_prescription_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/payment_review_screen.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:intl/intl.dart';
import 'package:url_launcher/url_launcher.dart';

/// Follows a consultation request: waiting, accepted (pay), rejected,
/// expired, paid (Figma CON-03 and PAY).
class ConsultationStatusScreen extends StatelessWidget {
  const ConsultationStatusScreen({super.key, required this.consultationId});

  final String consultationId;

  @override
  Widget build(BuildContext context) {
    return BlocProvider<ConsultationStatusCubit>(
      create: (_) => getIt<ConsultationStatusCubit>()..start(consultationId),
      child: const _StatusView(),
    );
  }
}

class _StatusView extends StatelessWidget {
  const _StatusView();

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Scaffold(
      appBar: AppBar(title: Text(s.consultationStatusTitle)),
      body: SafeArea(
        child: BlocBuilder<ConsultationStatusCubit, ConsultationStatusState>(
          builder: (context, state) {
            switch (state.view) {
              case ConsultationStatusView.loading:
                return const Center(child: CircularProgressIndicator());
              case ConsultationStatusView.failure:
                return _ErrorView(message: state.errorMessage ?? '');
              case ConsultationStatusView.loaded:
                return _Content(consultation: state.consultation!);
            }
          },
        ),
      ),
    );
  }
}

class _ErrorView extends StatelessWidget {
  const _ErrorView({required this.message});

  final String message;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Center(
      child: Padding(
        padding: EdgeInsets.all(AppDimensions.spacing24.w),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Text(
              message,
              textAlign: TextAlign.center,
              style: AppTextStyles.body16BodyRegular,
            ),
            SizedBox(height: AppDimensions.spacing16.h),
            AppPrimaryButton(
              text: s.tryAgainButton,
              onPressed: () => context.read<ConsultationStatusCubit>().retry(),
            ),
          ],
        ),
      ),
    );
  }
}

class _Content extends StatelessWidget {
  const _Content({required this.consultation});

  final ConsultationEntity consultation;

  @override
  Widget build(BuildContext context) {
    final status = consultation.status;
    final isRejected = status == ConsultationStatuses.rejected;
    final isExpired = status == ConsultationStatuses.expired;

    return Column(
      children: [
        Expanded(
          child: SingleChildScrollView(
            padding: EdgeInsets.fromLTRB(
              AppDimensions.spacing24.w,
              AppDimensions.spacing16.h,
              AppDimensions.spacing24.w,
              AppDimensions.spacing24.h,
            ),
            child: Column(
              children: [
                _StatusHeader(consultation: consultation),
                SizedBox(height: AppDimensions.spacing16.h),
                if (isRejected || isExpired)
                  _TimelineCard(consultation: consultation)
                else
                  _StepsCard(status: status),
                SizedBox(height: AppDimensions.spacing16.h),
                _DetailsCard(consultation: consultation),
              ],
            ),
          ),
        ),
        Padding(
          padding: EdgeInsets.fromLTRB(
            AppDimensions.spacing24.w,
            AppDimensions.spacing8.h,
            AppDimensions.spacing24.w,
            AppDimensions.spacing16.h,
          ),
          child: _Actions(consultation: consultation),
        ),
      ],
    );
  }
}

String _formatDateTime(BuildContext context, DateTime? value) {
  if (value == null) return '';
  final locale = Localizations.localeOf(context).toString();
  return DateFormat('d MMM y, h:mm a', locale).format(value.toLocal());
}

String _formatTime(BuildContext context, DateTime? value) {
  if (value == null) return '';
  final locale = Localizations.localeOf(context).toString();
  return DateFormat('h:mm a', locale).format(value.toLocal());
}

/// The big colored card at the top: icon, status pill, title and details.
class _StatusHeader extends StatelessWidget {
  const _StatusHeader({required this.consultation});

  final ConsultationEntity consultation;

  static const Color _acceptedBg = Color(0xFFE4E9F2);
  static const Color _acceptedInk = Color(0xFF334B7A);

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final status = consultation.status;
    final pill = consultationStatusStyle(s, status);

    late final IconData icon;
    late final Color iconColor;
    late final Color background;
    late final Color pillForeground;
    late final String title;
    late final String body;

    switch (status) {
      case ConsultationStatuses.pending:
        icon = Icons.hourglass_top_rounded;
        iconColor = AppColors.warmInk;
        background = const Color(0xFFFCF3E2);
        pillForeground = AppColors.warmInk;
        title = s.statusPendingTitle;
        body = s.statusPendingBodyShort;
      case ConsultationStatuses.acceptedAwaitingPayment:
        icon = Icons.check_circle_outline_rounded;
        iconColor = _acceptedInk;
        background = _acceptedBg;
        pillForeground = _acceptedInk;
        title = s.statusAcceptedTitle;
        body = s.statusAcceptedBody;
      case ConsultationStatuses.rejected:
        icon = Icons.cancel_outlined;
        iconColor = AppColors.error;
        background = AppColors.errorTint;
        pillForeground = AppColors.error;
        title = s.statusRejectedTitle;
        body = s.statusRejectedBodyShort;
      case ConsultationStatuses.expired:
        icon = Icons.timer_off_outlined;
        iconColor = AppColors.muted;
        background = AppColors.noticeBg;
        pillForeground = AppColors.muted;
        title = s.statusExpiredTitle;
        body = s.statusExpiredBody;
      case ConsultationStatuses.completed:
        icon = Icons.task_alt_rounded;
        iconColor = AppColors.primary;
        background = AppColors.primaryTint;
        pillForeground = AppColors.primary;
        title = s.statusCompletedTitle;
        body = '';
      default: // ActiveChat / InVideoCall
        icon = Icons.verified_rounded;
        iconColor = AppColors.primary;
        background = AppColors.primaryTint;
        pillForeground = AppColors.success;
        title = s.statusPaidTitle;
        body = s.statusPaidBody;
    }

    final reason = consultation.rejectionReason?.trim();

    return Container(
      width: double.infinity,
      padding: EdgeInsets.all(AppDimensions.spacing16.w),
      decoration: BoxDecoration(
        color: background,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      ),
      child: Column(
        children: [
          Container(
            width: 64.w,
            height: 64.w,
            decoration: const BoxDecoration(
              color: Colors.white,
              shape: BoxShape.circle,
            ),
            child: Icon(icon, size: 30.sp, color: iconColor),
          ),
          SizedBox(height: AppDimensions.spacing12.h),
          Container(
            padding: EdgeInsets.symmetric(
              horizontal: AppDimensions.spacing8.w,
              vertical: AppDimensions.spacing4.h,
            ),
            decoration: BoxDecoration(
              color: Colors.white,
              borderRadius: BorderRadius.circular(20.r),
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Container(
                  width: 6.w,
                  height: 6.w,
                  decoration: BoxDecoration(
                    color: pillForeground,
                    shape: BoxShape.circle,
                  ),
                ),
                SizedBox(width: AppDimensions.spacing4.w),
                Text(
                  pill.label,
                  style: AppTextStyles.caption12PrimaryBold.copyWith(
                    color: pillForeground,
                  ),
                ),
              ],
            ),
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          Text(
            title,
            textAlign: TextAlign.center,
            style: AppTextStyles.heading20InkExtraBold,
          ),
          if (body.isNotEmpty) ...[
            SizedBox(height: AppDimensions.spacing8.h),
            Text(
              body,
              textAlign: TextAlign.center,
              style: AppTextStyles.body14MutedRegular,
            ),
          ],
          if (status == ConsultationStatuses.pending) ...[
            SizedBox(height: AppDimensions.spacing16.h),
            _CountdownCard(consultation: consultation),
          ],
          if (status == ConsultationStatuses.acceptedAwaitingPayment) ...[
            SizedBox(height: AppDimensions.spacing16.h),
            _FeeCard(consultation: consultation),
          ],
          if (status == ConsultationStatuses.rejected &&
              reason != null &&
              reason.isNotEmpty) ...[
            SizedBox(height: AppDimensions.spacing16.h),
            _ReasonCard(reason: reason),
          ],
        ],
      ),
    );
  }
}

class _WhiteCard extends StatelessWidget {
  const _WhiteCard({required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: EdgeInsets.all(AppDimensions.spacing12.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        border: Border.all(color: AppColors.line),
      ),
      child: child,
    );
  }
}

/// "Time left to respond" with a bar. The time is approximate.
class _CountdownCard extends StatelessWidget {
  const _CountdownCard({required this.consultation});

  final ConsultationEntity consultation;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final expiresAt = consultation.expiresAtUtc;
    final requestedAt = consultation.requestedAtUtc;
    if (expiresAt == null) {
      return _WhiteCard(
        child: Text(
          s.requestExpiryNote,
          style: AppTextStyles.caption12MutedRegular,
        ),
      );
    }

    final now = DateTime.now().toUtc();
    var left = expiresAt.difference(now);
    if (left.isNegative) left = Duration.zero;

    final total = requestedAt == null
        ? const Duration(hours: 24)
        : expiresAt.difference(requestedAt);
    final fraction = total.inSeconds <= 0
        ? 0.0
        : (left.inSeconds / total.inSeconds).clamp(0.0, 1.0);

    final leftText = left.inMinutes >= 60
        ? '${left.inHours} ${s.hoursUnit}'
        : '${left.inMinutes} ${s.minutesUnit}';

    return _WhiteCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      s.timeLeftLabel,
                      style: AppTextStyles.caption12MutedRegular,
                    ),
                    Text(leftText, style: AppTextStyles.label15InkBold),
                  ],
                ),
              ),
              Column(
                crossAxisAlignment: CrossAxisAlignment.end,
                children: [
                  Text(
                    s.expiresAroundLabel,
                    style: AppTextStyles.caption12MutedRegular,
                  ),
                  Text(
                    _formatTime(context, expiresAt),
                    style: AppTextStyles.label15InkBold,
                  ),
                ],
              ),
            ],
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          ClipRRect(
            borderRadius: BorderRadius.circular(4.r),
            child: LinearProgressIndicator(
              value: fraction,
              minHeight: 4.h,
              backgroundColor: AppColors.indicatorInactive,
              color: AppColors.warmInk,
            ),
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          Text(s.timeApproxNote, style: AppTextStyles.caption12MutedRegular),
        ],
      ),
    );
  }
}

class _FeeCard extends StatelessWidget {
  const _FeeCard({required this.consultation});

  final ConsultationEntity consultation;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return _WhiteCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(s.agreedFeeLabel, style: AppTextStyles.caption12MutedRegular),
          Text(
            '${formatFee(consultation.agreedFeeAmount)} ${s.currencyEgp}',
            style: AppTextStyles.heading20InkExtraBold,
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          Container(
            width: double.infinity,
            padding: EdgeInsets.all(AppDimensions.spacing8.w),
            decoration: BoxDecoration(
              color: AppColors.noticeBg,
              borderRadius: BorderRadius.circular(8.r),
            ),
            child: Text(
              s.paymentNeededNote,
              style: AppTextStyles.caption12MutedRegular,
            ),
          ),
        ],
      ),
    );
  }
}

class _ReasonCard extends StatelessWidget {
  const _ReasonCard({required this.reason});

  final String reason;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return _WhiteCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(
                Icons.chat_bubble_outline_rounded,
                size: 14.sp,
                color: AppColors.error,
              ),
              SizedBox(width: AppDimensions.spacing4.w),
              Text(
                s.reasonFromPharmacist,
                style: AppTextStyles.caption12PrimaryBold.copyWith(
                  color: AppColors.error,
                ),
              ),
            ],
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          Text(reason, style: AppTextStyles.body16InkRegular),
          SizedBox(height: AppDimensions.spacing8.h),
          Text(
            s.shownAsWrittenNote,
            style: AppTextStyles.caption12MutedRegular,
          ),
        ],
      ),
    );
  }
}

/// Requested > Accepted > Paid > Chat > Completed.
class _StepsCard extends StatelessWidget {
  const _StepsCard({required this.status});

  final String status;

  /// How many steps are finished, and which one is the current one.
  ({int done, int current}) get _progress {
    switch (status) {
      case ConsultationStatuses.pending:
        return (done: 1, current: 1);
      case ConsultationStatuses.acceptedAwaitingPayment:
        return (done: 2, current: 2);
      case ConsultationStatuses.activeChat:
      case ConsultationStatuses.inVideoCall:
        return (done: 3, current: 3);
      case ConsultationStatuses.completed:
        return (done: 5, current: -1);
      default:
        return (done: 1, current: -1);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final labels = [
      s.stepRequested,
      s.stepAccepted,
      s.stepPaid,
      s.stepChat,
      s.stepCompleted,
    ];
    final progress = _progress;

    return _WhiteCard(
      child: Row(
        children: [
          for (var i = 0; i < labels.length; i++)
            Expanded(
              child: _StepDot(
                label: labels[i],
                isDone: i < progress.done,
                isCurrent: i == progress.current,
                showLineBefore: i > 0,
                lineBeforeActive: i <= progress.done && i > 0,
                showLineAfter: i < labels.length - 1,
                lineAfterActive: i + 1 <= progress.done,
              ),
            ),
        ],
      ),
    );
  }
}

class _StepDot extends StatelessWidget {
  const _StepDot({
    required this.label,
    required this.isDone,
    required this.isCurrent,
    required this.showLineBefore,
    required this.lineBeforeActive,
    required this.showLineAfter,
    required this.lineAfterActive,
  });

  final String label;
  final bool isDone;
  final bool isCurrent;
  final bool showLineBefore;
  final bool lineBeforeActive;
  final bool showLineAfter;
  final bool lineAfterActive;

  @override
  Widget build(BuildContext context) {
    final dotSize = 20.w;
    Color lineColor(bool active) =>
        active ? AppColors.primary : AppColors.indicatorInactive;

    final Widget dot;
    if (isDone) {
      dot = Container(
        width: dotSize,
        height: dotSize,
        decoration: const BoxDecoration(
          color: AppColors.primary,
          shape: BoxShape.circle,
        ),
        child: Icon(Icons.check_rounded, size: 13.sp, color: Colors.white),
      );
    } else if (isCurrent) {
      dot = Container(
        width: dotSize,
        height: dotSize,
        decoration: BoxDecoration(
          color: Colors.white,
          shape: BoxShape.circle,
          border: Border.all(color: AppColors.warmInk, width: 2),
        ),
        child: Center(
          child: Container(
            width: 6.w,
            height: 6.w,
            decoration: const BoxDecoration(
              color: AppColors.warmInk,
              shape: BoxShape.circle,
            ),
          ),
        ),
      );
    } else {
      dot = Container(
        width: dotSize,
        height: dotSize,
        decoration: BoxDecoration(
          color: Colors.white,
          shape: BoxShape.circle,
          border: Border.all(color: AppColors.indicatorInactive, width: 2),
        ),
      );
    }

    return Column(
      children: [
        Row(
          children: [
            Expanded(
              child: showLineBefore
                  ? Container(height: 2, color: lineColor(lineBeforeActive))
                  : const SizedBox.shrink(),
            ),
            dot,
            Expanded(
              child: showLineAfter
                  ? Container(height: 2, color: lineColor(lineAfterActive))
                  : const SizedBox.shrink(),
            ),
          ],
        ),
        SizedBox(height: AppDimensions.spacing4.h),
        Text(
          label,
          textAlign: TextAlign.center,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
          style: AppTextStyles.caption12MutedRegular.copyWith(
            color: isCurrent
                ? AppColors.warmInk
                : (isDone ? AppColors.ink : AppColors.muted),
            fontSize: 10.sp,
          ),
        ),
      ],
    );
  }
}

/// Timeline for a closed request: requested, then rejected / expired.
class _TimelineCard extends StatelessWidget {
  const _TimelineCard({required this.consultation});

  final ConsultationEntity consultation;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRejected = consultation.status == ConsultationStatuses.rejected;

    return _WhiteCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(s.timelineTitle, style: AppTextStyles.caption12MutedRegular),
          SizedBox(height: AppDimensions.spacing8.h),
          _TimelineRow(
            icon: Icons.check_circle_rounded,
            color: AppColors.primary,
            title: s.stepRequested,
            time: _formatDateTime(context, consultation.requestedAtUtc),
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          _TimelineRow(
            icon: Icons.cancel_rounded,
            color: isRejected ? AppColors.error : AppColors.muted,
            title: isRejected ? s.rejectedFinalLabel : s.expiredFinalLabel,
            time: _formatDateTime(
              context,
              isRejected ? null : consultation.expiresAtUtc,
            ),
          ),
        ],
      ),
    );
  }
}

class _TimelineRow extends StatelessWidget {
  const _TimelineRow({
    required this.icon,
    required this.color,
    required this.title,
    required this.time,
  });

  final IconData icon;
  final Color color;
  final String title;
  final String time;

  @override
  Widget build(BuildContext context) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Icon(icon, size: 20.sp, color: color),
        SizedBox(width: AppDimensions.spacing8.w),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                title,
                style: AppTextStyles.label14InkSemiBold.copyWith(color: color),
              ),
              if (time.isNotEmpty)
                Text(time, style: AppTextStyles.caption12MutedRegular),
            ],
          ),
        ),
      ],
    );
  }
}

/// The complaint, the request time and the reference of this consultation.
class _DetailsCard extends StatelessWidget {
  const _DetailsCard({required this.consultation});

  final ConsultationEntity consultation;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final id = consultation.id;
    final reference = id.length > 8 ? id.substring(0, 8).toUpperCase() : id;

    return _WhiteCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            s.yourComplaintLabel,
            style: AppTextStyles.caption12MutedRegular,
          ),
          SizedBox(height: AppDimensions.spacing4.h),
          Text(consultation.symptoms, style: AppTextStyles.body16InkRegular),
          SizedBox(height: AppDimensions.spacing12.h),
          const Divider(height: 1, color: AppColors.line),
          SizedBox(height: AppDimensions.spacing12.h),
          if (consultation.pharmacistName != null) ...[
            _DetailRow(
              label: s.pharmacistLabel,
              value: consultation.pharmacistName!,
            ),
            SizedBox(height: AppDimensions.spacing8.h),
          ],
          _DetailRow(
            label: s.requestedLabel,
            value: _formatDateTime(context, consultation.requestedAtUtc),
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          _DetailRow(label: s.referenceLabel, value: reference),
        ],
      ),
    );
  }
}

class _DetailRow extends StatelessWidget {
  const _DetailRow({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(child: Text(label, style: AppTextStyles.body14MutedRegular)),
        Text(value, style: AppTextStyles.label14InkSemiBold),
      ],
    );
  }
}

/// Buttons at the bottom of the status screen.
class _Actions extends StatelessWidget {
  const _Actions({required this.consultation});

  final ConsultationEntity consultation;

  void _openChat(BuildContext context) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => ConsultationChatScreen(
          consultationId: consultation.id,
          chatRoomId: consultation.chatRoomId!,
          isReadOnly:
              consultation.isChatReadOnly ||
              consultation.status == ConsultationStatuses.completed,
        ),
      ),
    );
  }

  /// Opens "review and pay", then refreshes the status when it comes back.
  Future<void> _openPayment(BuildContext context) async {
    final cubit = context.read<ConsultationStatusCubit>();
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => PaymentReviewScreen(consultation: consultation),
      ),
    );
    cubit.refresh();
  }

  void _openPrescription(BuildContext context) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) =>
            HerbalPrescriptionScreen(prescription: consultation.prescription!),
      ),
    );
  }

  Future<void> _joinVideo(BuildContext context) async {
    final messenger = ScaffoldMessenger.of(context);
    final message = S.of(context).videoOpenFailed;
    var opened = false;
    try {
      opened = await launchUrl(
        Uri.parse(consultation.videoJoinUrl!),
        mode: LaunchMode.platformDefault,
        webOnlyWindowName: '_blank',
      );
    } catch (error) {
      debugPrint('Join video failed: $error');
      opened = false;
    }
    if (!opened) {
      messenger
        ..hideCurrentSnackBar()
        ..showSnackBar(SnackBar(content: Text(message)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final gap = SizedBox(height: AppDimensions.spacing12.h);

    if (consultation.status == ConsultationStatuses.acceptedAwaitingPayment) {
      return AppPrimaryButton(
        text: s.continueToPaymentButton,
        prefixIcon: Icons.arrow_forward_rounded,
        onPressed: () => _openPayment(context),
      );
    }

    if (consultation.status == ConsultationStatuses.pending) {
      return Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          _SecondaryButton(
            text: s.refreshAction,
            icon: Icons.refresh_rounded,
            onPressed: () => context.read<ConsultationStatusCubit>().refresh(),
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          Text(
            s.autoUpdateNote,
            textAlign: TextAlign.center,
            style: AppTextStyles.caption12MutedRegular,
          ),
        ],
      );
    }

    if (consultation.status == ConsultationStatuses.rejected ||
        consultation.status == ConsultationStatuses.expired) {
      return Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          AppPrimaryButton(
            text: s.findAnotherPharmacistButton,
            prefixIcon: Icons.search_rounded,
            onPressed: () =>
                Navigator.of(context).popUntil((route) => route.isFirst),
          ),
          TextButton(
            onPressed: () =>
                Navigator.of(context).popUntil((route) => route.isFirst),
            child: Text(
              s.backToHomeButton,
              style: AppTextStyles.label14MutedRegular,
            ),
          ),
        ],
      );
    }

    if (!consultation.canOpenChat) {
      return AppPrimaryButton(
        text: s.backToPharmacistsButton,
        onPressed: () =>
            Navigator.of(context).popUntil((route) => route.isFirst),
      );
    }

    final hasVideo = consultation.videoJoinUrl != null;
    final hasPrescription = consultation.prescription != null;

    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        // The call is the thing to do right now, so it comes first.
        if (hasVideo)
          AppPrimaryButton(
            text: s.joinVideoButton,
            prefixIcon: Icons.videocam_outlined,
            onPressed: () => _joinVideo(context),
          )
        else
          AppPrimaryButton(
            text: s.openChatButton,
            prefixIcon: Icons.forum_outlined,
            onPressed: () => _openChat(context),
          ),
        if (hasVideo) ...[
          gap,
          _SecondaryButton(
            text: s.openChatButton,
            icon: Icons.forum_outlined,
            onPressed: () => _openChat(context),
          ),
        ],
        if (hasPrescription) ...[
          gap,
          _SecondaryButton(
            text: s.viewPrescriptionButton,
            icon: Icons.description_outlined,
            onPressed: () => _openPrescription(context),
          ),
        ],
      ],
    );
  }
}

class _SecondaryButton extends StatelessWidget {
  const _SecondaryButton({
    required this.text,
    required this.icon,
    required this.onPressed,
  });

  final String text;
  final IconData icon;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: double.infinity,
      child: OutlinedButton.icon(
        onPressed: onPressed,
        icon: Icon(icon, size: 20.sp),
        label: Text(text),
        style: OutlinedButton.styleFrom(
          foregroundColor: AppColors.ink,
          side: const BorderSide(color: AppColors.line),
          padding: EdgeInsets.symmetric(vertical: AppDimensions.spacing12.h),
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(AppDimensions.buttonRadius.r),
          ),
        ),
      ),
    );
  }
}
