import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_error_widget.dart';
import 'package:healthcare_app/core/widgets/app_snack_bar.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultations_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultations_state.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_card.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultation_filter_chips.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultations_empty_state.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/consultations_shimmer.dart';
import 'package:healthcare_app/generated/l10n.dart';

class ConsultationsScreen extends StatelessWidget {
  const ConsultationsScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final cubit = context.read<ConsultationsCubit>();

    return SafeArea(
      /// ASK
      bottom: false,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Padding(
            padding: EdgeInsetsDirectional.fromSTEB(20.w, 16.h, 20.w, 12.h),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  s.navConsultations,
                  style: AppTextStyles.display26InkExtraBold,
                ),
                Text(
                  s.consultationsSubtitle,
                  style: AppTextStyles.body14MutedRegular,
                ),
              ],
            ),
          ),
          Expanded(
            child: BlocConsumer<ConsultationsCubit, ConsultationsState>(
              listenWhen: (previous, current) =>
                  current is ConsultationsSuccess &&
                  current.refreshError != null &&
                  (previous is! ConsultationsSuccess ||
                      previous.refreshError != current.refreshError),
              listener: (context, state) => AppSnackBar.error(
                context,
                message: (state as ConsultationsSuccess).refreshError!,
              ),
              builder: (context, state) => switch (state) {
                ConsultationsSuccess() => _SuccessBody(state: state),
                ConsultationsFailure(:final error) => _Refreshable(
                  child: _FillScrollView(
                    child: AppErrorWidget(message: error, onRetry: cubit.load),
                  ),
                ),
                _ => const ConsultationsShimmer(),
              },
            ),
          ),
        ],
      ),
    );
  }
}

class _SuccessBody extends StatelessWidget {
  final ConsultationsSuccess state;

  const _SuccessBody({required this.state});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final cubit = context.read<ConsultationsCubit>();
    final items = state.items
        .where((item) => state.filter.matches(item.status))
        .toList();
    final loadMoreError = state.loadMoreError;

    final Widget content;
    if (items.isNotEmpty) {
      final hasFooter = state.isLoadingMore || loadMoreError != null;

      content = NotificationListener<ScrollNotification>(
        onNotification: (notification) {
          // A failed page is retried by the user only.
          if (notification.metrics.extentAfter < 300 && loadMoreError == null) {
            cubit.loadMore();
          }
          return false;
        },
        child: ListView.separated(
          key: ValueKey(state.filter),
          physics: const AlwaysScrollableScrollPhysics(),
          padding: EdgeInsetsDirectional.fromSTEB(20.w, 4.h, 20.w, 16.h),
          itemCount: items.length + (hasFooter ? 1 : 0),
          separatorBuilder: (_, _) => SizedBox(height: 12.h),
          itemBuilder: (_, index) {
            if (index < items.length) {
              return ConsultationCard(consultation: items[index]);
            }
            return loadMoreError == null
                ? const _Spinner()
                : AppErrorWidget(
                    message: loadMoreError,
                    onRetry: cubit.loadMore,
                  );
          },
        ),
      );
    } else if (loadMoreError != null) {
      content = _FillScrollView(
        child: AppErrorWidget(message: loadMoreError, onRetry: cubit.loadMore),
      );
    } else if (state.hasNextPage) {
      content = const _FillScrollView(child: _Spinner());
    } else {
      content = _FillScrollView(
        child: ConsultationsEmptyState(
          message: state.filter == ConsultationFilter.all
              ? s.consultationsEmptyTitle
              : s.consultationsEmptyFiltered,
        ),
      );
    }

    return Column(
      children: [
        Align(
          alignment: AlignmentDirectional.centerStart,
          child: ConsultationFilterChips(
            selected: state.filter,
            onSelected: cubit.selectFilter,
          ),
        ),
        SizedBox(height: 8.h),
        Expanded(child: _Refreshable(child: content)),
      ],
    );
  }
}

class _Refreshable extends StatelessWidget {
  final Widget child;

  const _Refreshable({required this.child});

  @override
  Widget build(BuildContext context) {
    return RefreshIndicator(
      color: AppColors.primary,
      backgroundColor: AppColors.surface,
      onRefresh: context.read<ConsultationsCubit>().refresh,
      child: child,
    );
  }
}

class _FillScrollView extends StatelessWidget {
  final Widget child;

  const _FillScrollView({required this.child});

  @override
  Widget build(BuildContext context) {
    return CustomScrollView(
      physics: const AlwaysScrollableScrollPhysics(),
      slivers: [SliverFillRemaining(hasScrollBody: false, child: child)],
    );
  }
}

class _Spinner extends StatelessWidget {
  const _Spinner();

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: EdgeInsetsDirectional.all(12.w),
        child: const CircularProgressIndicator(color: AppColors.primary),
      ),
    );
  }
}
