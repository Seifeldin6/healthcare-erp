import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/routing/routes.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_circle_icon_button.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/clinical_summary_entity.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_state.dart';
import 'package:healthcare_app/features/patient_profile/presentation/models/clinical_category_type.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/clinical_category_detail_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/edit_clinical_category_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_category_card.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_summary_shimmer.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/empty_clinical_summary_banner.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:intl/intl.dart' show DateFormat;
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ClinicalSummaryScreen extends StatelessWidget {
  const ClinicalSummaryScreen({super.key});

  List<String> _getItems(
    ClinicalSummaryEntity? summary,
    ClinicalCategoryType category,
  ) {
    if (summary == null) return const [];
    switch (category) {
      case ClinicalCategoryType.allergies:
        return summary.allergies;
      case ClinicalCategoryType.chronicConditions:
        return summary.chronicConditions;
      case ClinicalCategoryType.activeMedications:
        return summary.activeMedications;
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return summary.activeHerbalPrescriptions;
      case ClinicalCategoryType.majorSurgeries:
        return summary.majorSurgeries;
    }
  }

  String? _formatLastUpdated(BuildContext context, DateTime? utcDate) {
    if (utcDate == null) return null;
    final local = utcDate.toLocal();
    final locale = Localizations.localeOf(context).languageCode;
    return DateFormat('d MMM yyyy, h:mm a', locale).format(local);
  }

  Future<void> _openEditCategory(
    BuildContext context,
    ClinicalCategoryType category,
    List<String> currentItems,
  ) async {
    await context.pushNamed(
      Routes.editClinicalCategoryScreen,
      arguments: EditClinicalCategoryArgs(
        cubit: context.read<PatientProfileCubit>(),
        category: category,
        initialItems: currentItems,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;

    return Scaffold(
      backgroundColor: AppColors.scaffoldBackground,
      body: SafeArea(
        child: BlocBuilder<PatientProfileCubit, PatientProfileState>(
          builder: (context, state) {
            return state.when(
              initial: () => const ClinicalSummaryShimmer(),
              loading: () => const ClinicalSummaryShimmer(),
              failure: (error) => Center(
                child: Padding(
                  padding: EdgeInsets.symmetric(horizontal: 24.w),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Text(
                        error,
                        textAlign: TextAlign.center,
                        style: AppTextStyles.body15InkSemiBold,
                      ),
                      SizedBox(height: 12.h),
                      ElevatedButton(
                        onPressed: () => context
                            .read<PatientProfileCubit>()
                            .getPatientProfile(),
                        child: const Text('Retry'),
                      ),
                    ],
                  ),
                ),
              ),
              success: (profile, isUpdating, updateError, updateFieldErrors) {
                final summary = profile.clinicalSummary;
                final isEmpty = ClinicalCategoryType.values.every(
                  (category) => _getItems(summary, category).isEmpty,
                );
                final formattedLastUpdated = _formatLastUpdated(
                  context,
                  summary?.lastUpdatedAtUtc,
                );

                return RefreshIndicator(
                  color: AppColors.primary,
                  onRefresh: () =>
                      context.read<PatientProfileCubit>().getPatientProfile(),
                  child: SingleChildScrollView(
                    physics: const AlwaysScrollableScrollPhysics(),
                    padding: EdgeInsets.symmetric(
                      horizontal: 20.w,
                      vertical: 16.h,
                    ),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        // Top Bar: Back Button
                        AppCircleIconButton(
                          icon: isRtl
                              ? LucideIcons.chevronRight
                              : LucideIcons.chevronLeft,
                          onTap: () => context.pop(),
                        ),
                        SizedBox(height: 18.h),

                        // Page Title
                        Text(
                          s.clinicalSummaryTitle,
                          style: AppTextStyles.display26InkExtraBold,
                        ),
                        SizedBox(height: 6.h),

                        // Last Updated Row
                        Row(
                          children: [
                            Icon(
                              LucideIcons.clock,
                              size: 13.sp,
                              color: AppColors.muted,
                            ),
                            SizedBox(width: 6.w),
                            Text(
                              formattedLastUpdated == null
                                  ? s.notUpdatedYet
                                  : s.lastUpdatedAt(formattedLastUpdated),
                              style: AppTextStyles.caption.copyWith(
                                fontSize: 14.sp,
                                color: AppColors.body,
                              ),
                            ),
                          ],
                        ),
                        SizedBox(height: 18.h),

                        // Empty State
                        if (isEmpty) ...[
                          EmptyClinicalSummaryBanner(
                            onStartTap: () => _openEditCategory(
                              context,
                              ClinicalCategoryType.allergies,
                              _getItems(
                                summary,
                                ClinicalCategoryType.allergies,
                              ),
                            ),
                          ),
                          SizedBox(height: 16.h),
                        ],

                        // 5 Category Cards
                        ...ClinicalCategoryType.values.map((category) {
                          final items = _getItems(summary, category);
                          return Padding(
                            padding: EdgeInsets.only(bottom: 12.h),
                            child: ClinicalCategoryCard(
                              category: category,
                              items: items,
                              isSummaryCompletelyEmpty: isEmpty,
                              onCardTap: () async {
                                await context.pushNamed(
                                  Routes.clinicalCategoryDetailScreen,
                                  arguments: ClinicalCategoryDetailArgs(
                                    cubit: context.read<PatientProfileCubit>(),
                                    category: category,
                                  ),
                                );
                              },
                              onAddTap: () =>
                                  _openEditCategory(context, category, items),
                            ),
                          );
                        }),

                        // Privacy Notice
                        if (!isEmpty) ...[
                          SizedBox(height: 6.h),
                          Container(
                            padding: EdgeInsets.symmetric(
                              horizontal: 14.w,
                              vertical: 12.h,
                            ),
                            decoration: BoxDecoration(
                              color: AppColors.noticeBg,
                              borderRadius: BorderRadius.circular(16.r),
                              border: Border.all(color: AppColors.skeletonLine),
                            ),
                            child: Row(
                              children: [
                                Icon(
                                  LucideIcons.lock,
                                  size: 18.sp,
                                  color: AppColors.primary,
                                ),
                                SizedBox(width: 10.w),
                                Expanded(
                                  child: Text(
                                    s.clinicalSummaryPrivacyNotice,
                                    style: AppTextStyles.caption13BodyRegular,
                                  ),
                                ),
                              ],
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                );
              },
            );
          },
        ),
      ),
    );
  }
}
