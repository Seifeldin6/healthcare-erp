import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/routing/routes.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_circle_icon_button.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/patient_profile/presentation/models/clinical_category_type.dart';
import 'package:healthcare_app/features/patient_profile/presentation/screens/edit_clinical_category_screen.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/clinical_category_items_card.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ClinicalCategoryDetailScreen extends StatelessWidget {
  final ClinicalCategoryType category;
  final List<String> items;
  final String? lastUpdated;
  const ClinicalCategoryDetailScreen({
    super.key,
    required this.category,
    required this.items,
    this.lastUpdated,
  });

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;
    return Scaffold(
      backgroundColor: AppColors.scaffoldBackground,
      body: SafeArea(
        child: Column(
          children: [
            Expanded(
              child: SingleChildScrollView(
                padding: EdgeInsets.symmetric(horizontal: 20.w, vertical: 16.h),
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
                        Spacer(),
                        if (lastUpdated != null && lastUpdated!.isNotEmpty) ...[
                          Text(
                            s.updatedAtShort(lastUpdated!),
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
                  onPressed: () async {
                    final result = await context.pushNamed(
                      Routes.editClinicalCategoryScreen,
                      arguments: EditClinicalCategoryArgs(
                        category: category,
                        initialItems: items,
                      ),
                    );
                    final updatedItems = result as List<String>?;
                    if (updatedItems != null && context.mounted) {
                      Navigator.of(context).pop(updatedItems);
                    }
                  },
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class ClinicalCategoryDetailArgs {
  final ClinicalCategoryType category;
  final List<String> items;
  final String? lastUpdated;

  const ClinicalCategoryDetailArgs({
    required this.category,
    required this.items,
    this.lastUpdated,
  });
}
