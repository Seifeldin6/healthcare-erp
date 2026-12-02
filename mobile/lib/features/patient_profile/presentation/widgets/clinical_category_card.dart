import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:flutter_svg/svg.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/patient_profile/presentation/models/clinical_category_type.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class ClinicalCategoryCard extends StatelessWidget {
  final ClinicalCategoryType category;
  final List<String> items;
  final bool isSummaryCompletelyEmpty;
  final VoidCallback onCardTap;
  final VoidCallback onAddTap;
  const ClinicalCategoryCard({
    super.key,
    required this.category,
    required this.items,
    required this.isSummaryCompletelyEmpty,
    required this.onCardTap,
    required this.onAddTap,
  });

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;
    return Material(
      color: AppColors.surface,
      borderRadius: BorderRadius.circular(20.r),
      child: InkWell(
        onTap: isSummaryCompletelyEmpty
            ? (category.isReadOnly ? null : onAddTap)
            : onCardTap,
        // borderRadius: BorderRadius.circular(20.r),
        child: Padding(
          padding: EdgeInsets.all(16.w),
          child: Row(
            children: [
              // Leading Category Icon
              Container(
                width: 40.w,
                height: 40.h,
                decoration: BoxDecoration(
                  color: category.iconBgColor,
                  borderRadius: BorderRadius.circular(14.r),
                ),
                alignment: Alignment.center,
                child: category.svgAsset != null
                    ? SvgPicture.asset(
                        category.svgAsset!,
                        width: 20.sp,
                        height: 20.sp,
                        colorFilter: ColorFilter.mode(
                          category.iconColor,
                          BlendMode.srcIn,
                        ),
                      )
                    : Icon(
                        category.icon, 
                        size: 20.sp,
                        color: category.iconColor,
                      ),
              ),
              SizedBox(width: 14.w),

              // Title & Subtitle
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      category.getTitle(s),
                      style: AppTextStyles.label15InkBold,
                    ),
                    SizedBox(height: 3.h),
                    Text(
                      _buildSubtitle(s),
                      style: AppTextStyles.caption13SubMutedRegular,
                    ),
                    if (!isSummaryCompletelyEmpty && category.isReadOnly) ...[
                      SizedBox(height: 6.h),
                      Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Padding(
                            padding: EdgeInsets.only(top: 1.5.h),
                            child: Icon(
                              LucideIcons.lock,
                              size: 13.sp,
                              color: AppColors.subtleMuted,
                            ),
                          ),
                          SizedBox(width: 5.w),
                          Expanded(
                            child: Text(
                              s.viewOnlyAddedByPharmacist,
                              style: AppTextStyles.caption12MutedSemiBold
                                  .copyWith(height: 16 / 12),
                              maxLines: 2,
                              overflow: TextOverflow.ellipsis,
                            ),
                          ),
                        ],
                      ),
                    ],
                  ],
                ),
              ),
              SizedBox(width: 10.w),

              // Trailing Action
              _buildTrailing(s, isRtl),
            ],
          ),
        ),
      ),
    );
  }

  String _buildSubtitle(S s) {
    if (items.isEmpty) {
      return category.isReadOnly ? s.addedByPharmacistNote : s.nothingRecorded;
    }
    if (items.length <= 2) {
      return items.join('، ');
    }
    final preview = items.take(2).join(', ');
    return '$preview ${s.moreItemsCount(items.length - 2)}';
  }

  Widget _buildTrailing(S s, bool isRtl) {
    if (isSummaryCompletelyEmpty) {
      if (category.isReadOnly) {
        return Padding(
          padding: EdgeInsets.symmetric(horizontal: 8.w),
          child: Icon(LucideIcons.lock, size: 18.sp, color: AppColors.muted),
        );
      }
      return SizedBox(
        height: 44.h,
        child: OutlinedButton(
          onPressed: onAddTap,
          style: OutlinedButton.styleFrom(
            foregroundColor: AppColors.primary,
            side: const BorderSide(color: AppColors.line, width: 1),
            padding: EdgeInsets.symmetric(horizontal: 14.w),
            minimumSize: Size.zero,
            tapTargetSize: MaterialTapTargetSize.shrinkWrap,
            shape: RoundedRectangleBorder(
              borderRadius: BorderRadius.circular(22.r),
            ),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(LucideIcons.plus, size: 16.sp, color: AppColors.primary),
              SizedBox(width: 4.w),
              Text(
                s.addAction,
                style: AppTextStyles.body14PrimaryBold.copyWith(height: 1.0),
              ),
            ],
          ),
        ),
      );
    }
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Container(
          constraints: BoxConstraints(minWidth: 28.w, minHeight: 28.h),
          padding: EdgeInsets.symmetric(horizontal: 8.w),
          decoration: BoxDecoration(
            color: items.isEmpty ? AppColors.noticeBg : AppColors.primaryTint,
            borderRadius: BorderRadius.circular(14.r),
          ),
          alignment: Alignment.center,
          child: Text(
            '${items.length}',
            style:
                (items.isEmpty
                        ? AppTextStyles.caption13MutedRegular
                        : AppTextStyles.caption13InkSemiBold)
                    .copyWith(
                      fontSize: 13.sp,
                      fontWeight: FontWeight.w700,
                      height: 1.0,
                      color: items.isEmpty
                          ? AppColors.muted
                          : AppColors.primary,
                    ),
          ),
        ),
        SizedBox(width: 8.w),
        Icon(
          isRtl ? LucideIcons.chevronLeft : LucideIcons.chevronRight,
          size: 20.sp,
          color: AppColors.muted,
        ),
      ],
    );
  }
}
