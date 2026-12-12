import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/features/pharmacists/presentation/cubit/pharmacists_cubit.dart';
import 'package:healthcare_app/features/pharmacists/presentation/cubit/pharmacists_state.dart';
import 'package:healthcare_app/features/pharmacists/presentation/screens/pharmacist_detail_screen.dart';
import 'package:healthcare_app/features/pharmacists/presentation/widgets/pharmacist_card.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Content of the "Pharmacists" tab (Figma PHM-01). It does not have its own
/// Scaffold because the main layout provides it.
class PharmacistsScreen extends StatelessWidget {
  const PharmacistsScreen({super.key});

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
              AppDimensions.spacing8.h,
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  s.pharmacistsTitle,
                  style: AppTextStyles.display26InkExtraBold,
                ),
                SizedBox(height: AppDimensions.spacing4.h),
                Text(
                  s.pharmacistsSubtitle,
                  style: AppTextStyles.body14MutedRegular,
                ),
              ],
            ),
          ),
          const _FilterChips(),
          Expanded(
            child: BlocBuilder<PharmacistsCubit, PharmacistsState>(
              builder: (context, state) {
                switch (state.status) {
                  case PharmacistsStatus.loading:
                    return const Center(child: CircularProgressIndicator());
                  case PharmacistsStatus.failure:
                    return _MessageView(
                      message: state.message ?? s.pharmacistsLoadError,
                      title: s.pharmacistsLoadError,
                      onRetry: () => context.read<PharmacistsCubit>().refresh(),
                    );
                  case PharmacistsStatus.success:
                    return _PharmacistList(state: state);
                }
              },
            ),
          ),
        ],
      ),
    );
  }
}

class _FilterChips extends StatelessWidget {
  const _FilterChips();

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final selected = context.select<PharmacistsCubit, String?>(
      (cubit) => cubit.state.specialization,
    );

    Widget chip(String label, String? value) {
      return Padding(
        padding: EdgeInsetsDirectional.only(end: AppDimensions.spacing8.w),
        child: ChoiceChip(
          label: Text(label),
          selected: selected == value,
          onSelected: (_) {
            if (selected == value) return;
            context.read<PharmacistsCubit>().load(specialization: value);
          },
        ),
      );
    }

    return SingleChildScrollView(
      scrollDirection: Axis.horizontal,
      padding: EdgeInsets.symmetric(
        horizontal: AppDimensions.spacing24.w,
        vertical: AppDimensions.spacing8.h,
      ),
      child: Row(
        children: [
          chip(s.pharmacistsFilterAll, null),
          chip(s.pharmacistsFilterClinical, PharmacistSpecializations.clinical),
          chip(s.pharmacistsFilterHerbal, PharmacistSpecializations.herbal),
        ],
      ),
    );
  }
}

class _PharmacistList extends StatelessWidget {
  const _PharmacistList({required this.state});

  final PharmacistsState state;

  void _openDetails(BuildContext context, PharmacistEntity pharmacist) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => PharmacistDetailScreen(pharmacist: pharmacist),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    if (state.items.isEmpty) {
      // Still scrollable so pull-to-refresh works on an empty list.
      return RefreshIndicator(
        onRefresh: () => context.read<PharmacistsCubit>().refresh(),
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          children: [
            SizedBox(height: AppDimensions.spacing32.h * 3),
            Padding(
              padding: EdgeInsets.symmetric(
                horizontal: AppDimensions.spacing24.w,
              ),
              child: Text(
                s.pharmacistsEmpty,
                textAlign: TextAlign.center,
                style: AppTextStyles.body16BodyRegular,
              ),
            ),
          ],
        ),
      );
    }

    // Row 0 is the "Showing X of Y" line, then the cards, then (when there is
    // another page) the "Load more" button.
    final hasFooter = state.hasNextPage;
    final itemCount = 1 + state.items.length + (hasFooter ? 1 : 0);

    return RefreshIndicator(
      onRefresh: () => context.read<PharmacistsCubit>().refresh(),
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
          if (index == 0) {
            return Padding(
              padding: EdgeInsets.only(bottom: AppDimensions.spacing12.h),
              child: Text(
                s.pharmacistsShowing(state.items.length, state.totalCount),
                style: AppTextStyles.caption12MutedRegular,
              ),
            );
          }

          final itemIndex = index - 1;
          if (itemIndex >= state.items.length) {
            return _LoadMore(isLoading: state.isLoadingMore);
          }

          final pharmacist = state.items[itemIndex];
          return Padding(
            padding: EdgeInsets.only(bottom: AppDimensions.spacing12.h),
            child: PharmacistCard(
              pharmacist: pharmacist,
              onTap: () => _openDetails(context, pharmacist),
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
        onPressed: () => context.read<PharmacistsCubit>().loadMore(),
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

class _MessageView extends StatelessWidget {
  const _MessageView({
    required this.title,
    required this.message,
    required this.onRetry,
  });

  final String title;
  final String message;
  final VoidCallback onRetry;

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
              size: 36.sp,
            ),
            SizedBox(height: AppDimensions.spacing12.h),
            Text(
              title,
              style: AppTextStyles.label14InkBold,
              textAlign: TextAlign.center,
            ),
            if (message != title) ...[
              SizedBox(height: AppDimensions.spacing8.h),
              Text(
                message,
                style: AppTextStyles.label14MutedRegular,
                textAlign: TextAlign.center,
              ),
            ],
            SizedBox(height: AppDimensions.spacing24.h),
            AppPrimaryButton(text: s.tryAgainButton, onPressed: onRetry),
          ],
        ),
      ),
    );
  }
}
