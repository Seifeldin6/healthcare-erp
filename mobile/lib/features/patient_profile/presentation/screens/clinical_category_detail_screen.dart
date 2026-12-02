import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/routing/routes.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_circle_icon_button.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/patient_profile/domain/entities/clinical_summary_entity.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_state.dart';
import 'package:healthcare_app/features/patient_profile/presentation/models/clinical_category_type.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/edit_clinical_category_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_category_items_card.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:intl/intl.dart' show DateFormat;
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ClinicalCategoryDetailScreen extends StatelessWidget {
  final ClinicalCategoryType category;
  const ClinicalCategoryDetailScreen({
    super.key,
    required this.category,
  });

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

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;

    return Scaffold(
      backgroundColor: AppColors.scaffoldBackground,
      body: SafeArea(
        child: BlocBuilder<PatientProfileCubit, PatientProfileState>(
          builder: (context, state) {
            final summary = state is PatientProfileSuccess
                ? state.profile.clinicalSummary
                : null;
            final items = _getItems(summary, category);
            final lastUpdated = _formatLastUpdated(
              context,
              summary?.lastUpdatedAtUtc,
            );

            return Column(
              children: [
                Expanded(
                  child: SingleChildScrollView(
                    padding: EdgeInsets.symmetric(
                      horizontal: 20.w,
                      vertical: 16.h,
                    ),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        // Top Bar: Back Button & Title
                        Row(
                          children: [
                            AppCircleIconButton(
                              icon: isRtl
                                  ? LucideIcons.chevronRight
                                  : LucideIcons.chevronLeft,
                              onTap: () => context.pop(),
                            ),
                            Expanded(
                              child: Text(
                                s.clinicalSummaryTitle,
                                textAlign: TextAlign.center,
                                style: AppTextStyles.label14BodySemiBold,
                              ),
                            ),
                            SizedBox(width: 42.w),
                          ],
                        ),
                        SizedBox(height: 22.h),

                        // Category Icon + Title + Subtitle
                        Row(
                          children: [
                            Container(
                              width: 52.w,
                              height: 52.h,
                              decoration: BoxDecoration(
                                color: category.iconBgColor,
                                borderRadius: BorderRadius.circular(16.r),
                              ),
                              alignment: Alignment.center,
                              child: Icon(
                                category.icon,
                                size: 24.sp,
                                color: category.iconColor,
                              ),
                            ),
                            SizedBox(width: 14.w),
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    category.getTitle(s),
                                    style: AppTextStyles.display26InkExtraBold,
                                  ),
                                  SizedBox(height: 2.h),
                                  Text(
                                    category.getSubtitle(s),
                                    style: AppTextStyles.caption14MutedRegular,
                                  ),
                                ],
                              ),
                            ),
                          ],
                        ),
                        SizedBox(height: 22.h),

                        // Count & Last Updated Row
                        Row(
                          children: [
                            Text(
                              s.itemsCount(items.length),
                              style: AppTextStyles.heading18InkBold,
                            ),
                            const Spacer(),
                            if (lastUpdated != null &&
                                lastUpdated.isNotEmpty) ...[
                              Text(
                                s.updatedAtShort(lastUpdated),
                                style: AppTextStyles.caption13MutedRegular,
                              ),
                            ],
                          ],
                        ),
                        SizedBox(height: 12.h),

                        // Items List Card
                        ClinicalCategoryItemsCard(
                          items: items,
                          dotColor: category.iconColor,
                        ),
                        SizedBox(height: 14.h),

                        // Info Helper Row
                        Row(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Padding(
                              padding: EdgeInsets.only(top: 2.h),
                              child: Icon(
                                LucideIcons.info,
                                size: 15.sp,
                                color: AppColors.muted,
                              ),
                            ),
                            SizedBox(width: 8.w),
                            Expanded(
                              child: Text(
                                category.isReadOnly
                                    ? s.herbalDetailReadOnlyNote
                                    : s.categoryDetailHelperNote,
                                style: AppTextStyles.caption13MutedRegular,
                              ),
                            ),
                          ],
                        ),
                      ],
                    ),
                  ),
                ),

                // Bottom Edit
                if (!category.isReadOnly) ...[
                  Padding(
                    padding: EdgeInsets.fromLTRB(20.w, 8.h, 20.w, 20.h),
                    child: AppPrimaryButton(
                      text: category.getEditButtonLabel(s),
                      prefixIcon: LucideIcons.pencil,
                      iconSize: 18.sp,
                      textStyle: AppTextStyles.body16WhiteBold,
                      onPressed: () {
                        context.pushNamed(
                          Routes.editClinicalCategoryScreen,
                          arguments: EditClinicalCategoryArgs(
                            cubit: context.read<PatientProfileCubit>(),
                            category: category,
                            initialItems: items,
                          ),
                        );
                      },
                    ),
                  ),
                ],
              ],
            );
          },
        ),
      ),
    );
  }
}

class ClinicalCategoryDetailArgs {
  final PatientProfileCubit cubit;
  final ClinicalCategoryType category;

  const ClinicalCategoryDetailArgs({
    required this.cubit,
    required this.category,
  });
}