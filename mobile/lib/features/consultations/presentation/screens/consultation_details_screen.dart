import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_circle_icon_button.dart';
import 'package:healthcare_app/core/widgets/app_error_widget.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/core/widgets/app_snack_bar.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_details_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultaion_details_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultation_details_state.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_horizontal_stepper.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_info_card.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_rejected_time_line_card.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_status_hero_card.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ConsultationDetailsScreen extends StatelessWidget {
  final String consultationId;

  const ConsultationDetailsScreen({super.key, required this.consultationId});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final cubit = context.read<ConsultationDetailsCubit>();
    final isRtl = Directionality.of(context) == TextDirection.rtl;
    return Scaffold(
      backgroundColor: AppColors.scaffoldBackground,
      appBar: AppBar(
        backgroundColor: AppColors.scaffoldBackground,
        elevation: 0,
        scrolledUnderElevation: 0,
        centerTitle: true,
        leadingWidth: 58.w,
        leading: Padding(
          padding: EdgeInsetsDirectional.only(start: 16.w),
          child: Center(
            child: AppCircleIconButton(
              size: 36.w,
              iconSize: 18.sp,
              icon: isRtl ? LucideIcons.chevronRight : LucideIcons.chevronLeft,
              onTap: () => context.pop(),
            ),
          ),
        ),
        title: Text(
          s.consultationDetailsTitle,
          style: AppTextStyles.heading18InkBold,
        ),
      ),
      body: BlocConsumer<ConsultationDetailsCubit, ConsultationDetailsState>(
        listenWhen: (previous, current) =>
            current is ConsultationDetailsSuccess &&
            current.refreshError != null &&
            (previous is! ConsultationDetailsSuccess ||
                previous.refreshError != current.refreshError),
        listener: (context, state) => AppSnackBar.error(
          context,
          message: (state as ConsultationDetailsSuccess).refreshError!,
        ),
        builder: (context, state) => switch (state) {
          ConsultationDetailsSuccess(:final details) => _SuccessContent(
            details: details,
            onRefresh: () => cubit.refresh(consultationId),
          ),
          ConsultationDetailsFailure(:final error) => RefreshIndicator(
            color: AppColors.primary,
            backgroundColor: AppColors.surface,
            onRefresh: () => cubit.load(consultationId),
            child: CustomScrollView(
              physics: const AlwaysScrollableScrollPhysics(),
              slivers: [
                SliverFillRemaining(
                  hasScrollBody: false,
                  child: AppErrorWidget(
                    message: error,
                    onRetry: () => cubit.load(consultationId),
                  ),
                ),
              ],
            ),
          ),
          _ => const Center(
            child: CircularProgressIndicator(color: AppColors.primary),
          ),
        },
      ),
    );
  }
}

class _SuccessContent extends StatelessWidget {
  const _SuccessContent({required this.details, required this.onRefresh});

  final ConsultationDetailsEntity details;
  final Future<void> Function() onRefresh;

  @override
  Widget build(BuildContext context) {
    final isRejected = details.status == ConsultationStatus.rejected;
    return RefreshIndicator(
      color: AppColors.primary,
      backgroundColor: AppColors.surface,
      onRefresh: onRefresh,
      child: SingleChildScrollView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: EdgeInsetsDirectional.fromSTEB(20.w, 8.h, 20.w, 28.h),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            ConsultationStatusHeroCard(details: details),
            SizedBox(height: 14.h),
            if (isRejected)
              ConsultationRejectedTimelineCard(details: details)
            else
              ConsultationHorizontalStepper(status: details.status),
            SizedBox(height: 14.h),
            ConsultationInfoCard(details: details),
            SizedBox(height: 20.h),
            _BottomActions(details: details, onRefresh: onRefresh),
          ],
        ),
      ),
    );
  }
}

class _BottomActions extends StatelessWidget {
  final ConsultationDetailsEntity details;
  final Future<void> Function() onRefresh;

  const _BottomActions({required this.details, required this.onRefresh});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;

    return switch (details.status) {
      ConsultationStatus.pending => Column(
        children: [
          AppPrimaryButton(
            text: s.consultationRefreshButton,
            onPressed: onRefresh,
            prefixIcon: LucideIcons.refreshCw,
            iconSize: 15.sp,
            backgroundColor: AppColors.surface,
            borderSide: const BorderSide(color: AppColors.line),
            textStyle: AppTextStyles.label15InkBold.copyWith(fontSize: 16.sp),
          ),
          SizedBox(height: 10.h),
          Text(
            s.consultationAutoUpdateFootnote,
            textAlign: TextAlign.center,
            style: AppTextStyles.caption13MutedRegular,
          ),
        ],
      ),
      ConsultationStatus.acceptedAwaitingPayment => AppPrimaryButton(
        text: s.consultationContinueToPayment,
        onPressed: () {},
        suffixIcon: isRtl ? LucideIcons.arrowLeft : LucideIcons.arrowRight,
        textStyle: AppTextStyles.body16WhiteBold,
      ),
      ConsultationStatus.rejected => Column(
        children: [
          AppPrimaryButton(
            text: s.consultationFindAnotherPharmacist,
            onPressed: () {},
            prefixIcon: LucideIcons.search,
            iconSize: 17.sp,
            textStyle: AppTextStyles.body16WhiteBold,
          ),
          SizedBox(height: 8.h),
          TextButton(
            onPressed: () {},
            child: Text(
              s.consultationBackToHome,
              style: AppTextStyles.label14InkSemiBold,
            ),
          ),
        ],
      ),
      _ => const SizedBox.shrink(),
    };
  }
}
