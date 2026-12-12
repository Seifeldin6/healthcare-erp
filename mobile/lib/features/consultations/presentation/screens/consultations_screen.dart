import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultations_history_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/consultations_history_state.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/consultation_status_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_card.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Content of the "Consultations" tab (Figma HIS-01). It has no Scaffold of
/// its own because the main layout provides it.
class ConsultationsScreen extends StatelessWidget {
  const ConsultationsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return SafeArea(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Padding(
            padding: EdgeInsets.fromLTRB(
              AppDimensions.spacing24.w,
              AppDimensions.spacing24.h,
              AppDimensions.spacing24.w,
              AppDimensions.spacing12.h,
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  s.navConsultations,
                  style: AppTextStyles.display26InkExtraBold,
                ),
                SizedBox(height: AppDimensions.spacing4.h),
                Text(
                  s.consultationsSubtitle,
                  style: AppTextStyles.body14MutedRegular,
                ),
              ],
            ),
          ),
          Expanded(
            child:
                BlocBuilder<
                  ConsultationsHistoryCubit,
                  ConsultationsHistoryState
                >(
                  builder: (context, state) {
                    switch (state.status) {
                      case ConsultationsHistoryStatus.loading:
                        return const Center(child: CircularProgressIndicator());
                      case ConsultationsHistoryStatus.failure:
                        return _ErrorView(message: state.message ?? '');
                      case ConsultationsHistoryStatus.success:
                        return _HistoryList(state: state);
                    }
                  },
                ),
          ),
        ],
      ),
    );
  }
}

class _HistoryList extends StatelessWidget {
  const _HistoryList({required this.state});

  final ConsultationsHistoryState state;

  Future<void> _open(BuildContext context, String id) async {
    final cubit = context.read<ConsultationsHistoryCubit>();
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => ConsultationStatusScreen(consultationId: id),
      ),
    );
    // The status may have changed (accepted, paid, ...), so refresh quietly.
    if (!cubit.isClosed) cubit.load(silent: true);
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    if (state.items.isEmpty) {
      return RefreshIndicator(
        onRefresh: () => context.read<ConsultationsHistoryCubit>().load(),
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          children: [
            SizedBox(height: AppDimensions.spacing32.h * 3),
            Padding(
              padding: EdgeInsets.symmetric(
                horizontal: AppDimensions.spacing24.w,
              ),
              child: Text(
                s.consultationsEmpty,
                textAlign: TextAlign.center,
                style: AppTextStyles.body16BodyRegular,
              ),
            ),
          ],
        ),
      );
    }

    final itemCount = state.items.length + (state.hasNextPage ? 1 : 0);

    return RefreshIndicator(
      onRefresh: () => context.read<ConsultationsHistoryCubit>().load(),
      child: ListView.builder(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: EdgeInsets.fromLTRB(
          AppDimensions.spacing24.w,
          AppDimensions.spacing8.h,
          AppDimensions.spacing24.w,
          AppDimensions.spacing24.h,
        ),
        itemCount: itemCount,
        itemBuilder: (context, index) {
          if (index >= state.items.length) {
            return _LoadMore(isLoading: state.isLoadingMore);
          }
          final consultation = state.items[index];
          return Padding(
            padding: EdgeInsets.only(bottom: AppDimensions.spacing12.h),
            child: ConsultationCard(
              consultation: consultation,
              onTap: () => _open(context, consultation.id),
            ),
          );
        },
      ),
    );
  }
}

class _LoadMore extends StatelessWidget {
  const _LoadMore({required this.isLoading});

  final bool isLoading;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    if (isLoading) {
      return Padding(
        padding: EdgeInsets.all(AppDimensions.spacing16.w),
        child: const Center(child: CircularProgressIndicator()),
      );
    }

    return SizedBox(
      width: double.infinity,
      child: OutlinedButton.icon(
        onPressed: () => context.read<ConsultationsHistoryCubit>().loadMore(),
        icon: Icon(Icons.expand_more_rounded, size: 20.sp),
        label: Text(s.pharmacistsLoadMore),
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
            Icon(
              Icons.error_outline_rounded,
              color: AppColors.error,
              size: 40.sp,
            ),
            SizedBox(height: AppDimensions.spacing12.h),
            Text(
              s.consultationsLoadError,
              textAlign: TextAlign.center,
              style: AppTextStyles.label15InkBold,
            ),
            SizedBox(height: AppDimensions.spacing8.h),
            Text(
              message,
              textAlign: TextAlign.center,
              style: AppTextStyles.body14MutedRegular,
            ),
            SizedBox(height: AppDimensions.spacing16.h),
            AppPrimaryButton(
              text: s.tryAgainButton,
              onPressed: () => context.read<ConsultationsHistoryCubit>().load(),
            ),
          ],
        ),
      ),
    );
  }
}
