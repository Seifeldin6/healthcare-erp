import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class EditableClinicalItemTile extends StatelessWidget {
  final String text;
  final bool isNew;
  final VoidCallback onEdit;
  final VoidCallback onDelete;

  const EditableClinicalItemTile({
    super.key,
    required this.text,
    required this.isNew,
    required this.onEdit,
    required this.onDelete,
  });

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Container(
      padding: EdgeInsets.symmetric(horizontal: 16.w, vertical: 14.h),
      decoration: BoxDecoration(
        color: isNew ? AppColors.primaryTint.withValues(alpha: 0.35) : AppColors.surface,
        borderRadius: BorderRadius.circular(18.r),
        border: Border.all(
          color: isNew ? AppColors.primary : AppColors.line,
          width: isNew ? 1.2 : 1,
        ),
      ),
      child: Row(
        children: [
          Expanded(
            child: Text(
              text,
              style: AppTextStyles.body15InkSemiBold,
            ),
          ),
          if (isNew) ...[
            SizedBox(width: 8.w),
            Container(
              padding: EdgeInsets.symmetric(horizontal: 10.w, vertical: 4.h),
              decoration: BoxDecoration(
                color: AppColors.primaryTint,
                borderRadius: BorderRadius.circular(12.r),
              ),
              child: Text(
                s.newBadge,
                style: AppTextStyles.caption12PrimaryBold,
              ),
            ),
          ],
          SizedBox(width: 10.w),
          InkWell(
            onTap: onEdit,
            borderRadius: BorderRadius.circular(8.r),
            child: Padding(
              padding: EdgeInsets.all(6.w),
              child: Icon(
                LucideIcons.pencil,
                size: 17.sp,
                color: AppColors.muted,
              ),
            ),
          ),
          SizedBox(width: 4.w),
          InkWell(
            onTap: onDelete,
            borderRadius: BorderRadius.circular(8.r),
            child: Padding(
              padding: EdgeInsets.all(6.w),
              child: Icon(
                LucideIcons.x,
                size: 18.sp,
                color: AppColors.allergyText,
              ),
            ),
          ),
        ],
      ),
    );
  }
}