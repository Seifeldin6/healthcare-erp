import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/generated/l10n.dart';

class ClinicalCategoryItemsCard extends StatelessWidget {
  final List<String> items;
  final Color dotColor;

  const ClinicalCategoryItemsCard({
    super.key,
    required this.items,
    required this.dotColor,
  });

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    if (items.isEmpty) {
      return Container(
        width: double.infinity,
        padding: EdgeInsets.symmetric(horizontal: 18.w, vertical: 24.h),
        decoration: BoxDecoration(
          color: AppColors.surface,
          borderRadius: BorderRadius.circular(20.r),
          border: Border.all(color: AppColors.skeletonLine),
        ),
        alignment: Alignment.center,
        child: Text(
          s.noItemsInCategory,
          style: AppTextStyles.caption13SubMutedRegular,
          textAlign: TextAlign.center,
        ),
      );
    }

    return Container(
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(20.r),
        border: Border.all(color: AppColors.skeletonLine),
      ),
      child: ListView.separated(
        shrinkWrap: true,
        physics: const NeverScrollableScrollPhysics(),
        padding: EdgeInsets.zero,
        itemCount: items.length,
        separatorBuilder: (_, _) =>
            Divider(height: 1.h, thickness: 1, color: AppColors.skeletonLine),
        itemBuilder: (context, index) {
          return Padding(
            padding: EdgeInsets.symmetric(horizontal: 18.w, vertical: 16.h),
            child: Row(
              children: [
                Container(
                  width: 7.w,
                  height: 7.w,
                  decoration: BoxDecoration(
                    color: dotColor,
                    shape: BoxShape.circle,
                  ),
                ),
                SizedBox(width: 12.w),
                Expanded(
                  child: Text(
                    items[index],
                    style: AppTextStyles.body16InkSemiBold,
                  ),
                ),
              ],
            ),
          );
        },
      ),
    );
  }
}
