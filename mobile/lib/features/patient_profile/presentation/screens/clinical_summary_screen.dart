import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/routing/routes.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_circle_icon_button.dart';
import 'package:healthcare_app/features/patient_profile/presentation/models/clinical_category_type.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/clinical_category_detail_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/edit_clinical_category_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_category_card.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/empty_clinical_summary_banner.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ClinicalSummaryScreen extends StatefulWidget {
  const ClinicalSummaryScreen({super.key});

  @override
  State<ClinicalSummaryScreen> createState() => _ClinicalSummaryScreenState();
}

class _ClinicalSummaryScreenState extends State<ClinicalSummaryScreen> {
  final Map<ClinicalCategoryType, List<String>> _mockItems = {
    ClinicalCategoryType.allergies: ['Penicillin', 'Peanuts', 'Pollen'],
    ClinicalCategoryType.chronicConditions: ['Diabetes', 'Hypertension'],
    ClinicalCategoryType.activeMedications: ['Aspirin', 'Ibuprofen'],
    ClinicalCategoryType.activeHerbalPrescriptions: ['Ginger', 'Turmeric'],
    ClinicalCategoryType.majorSurgeries: ['Appendectomy', 'Hysterectomy'],
  };

  Future<void> _openEditCategory(ClinicalCategoryType category) async {
    final result = await context.pushNamed(
      Routes.editClinicalCategoryScreen,
      arguments: EditClinicalCategoryArgs(
        category: category,
        initialItems: _mockItems[category] ?? const [],
      ),
    );

    final updatedItems = result as List<String>?;
    if (updatedItems != null && mounted) {
      setState(() {
        _mockItems[category] = updatedItems;
      });
    }
  }

  bool get _isCompletelyEmpty =>
      _mockItems.values.every((list) => list.isEmpty);
  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;
    final isEmpty = _isCompletelyEmpty;
    return Scaffold(
      backgroundColor: AppColors.scaffoldBackground,
      body: SafeArea(
        child: RefreshIndicator(
          color: AppColors.primary,
          onRefresh: () async {
            await Future.delayed(const Duration(milliseconds: 600));
          },
          child: SingleChildScrollView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: EdgeInsets.symmetric(horizontal: 20.w, vertical: 16.h),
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

                //Last Updated Row
                Row(
                  children: [
                    Icon(
                      LucideIcons.clock,
                      size: 13.sp,
                      color: AppColors.muted,
                    ),
                    SizedBox(width: 6.w),
                    Text(
                      isEmpty
                          ? s.notUpdatedYet
                          : s.lastUpdatedAt('12 Mar 2026, 4.30 PM'),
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
                    onStartTap: () =>
                        _openEditCategory(ClinicalCategoryType.allergies),
                  ),
                  SizedBox(height: 16.h),
                ],

                // 5 Category Cards
                ...ClinicalCategoryType.values.map((category) {
                  return Padding(
                    padding: EdgeInsets.only(bottom: 12.h),
                    child: ClinicalCategoryCard(
                      category: category,
                      items: _mockItems[category] ?? const [],
                      isSummaryCompletelyEmpty: isEmpty,
                      onCardTap: () async {
                        final result = await context.pushNamed(
                          Routes.clinicalCategoryDetailScreen,
                          arguments: ClinicalCategoryDetailArgs(
                            category: category,
                            items: _mockItems[category] ?? const [],
                            lastUpdated: isEmpty
                                ? null
                                : '12 Mar 2026, 4:30 PM',
                          ),
                        );

                        final updatedItems = result as List<String>?;
                        if (updatedItems != null && mounted) {
                          setState(() {
                            _mockItems[category] = updatedItems;
                          });
                        }
                      },
                      onAddTap: () => _openEditCategory(category),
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
        ),
      ),
    );
  }
}
