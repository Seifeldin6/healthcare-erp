import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_circle_icon_button.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';
import 'package:shimmer/shimmer.dart';

class ClinicalSummaryShimmer extends StatelessWidget {
  const ClinicalSummaryShimmer({super.key});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return SingleChildScrollView(
      physics: const NeverScrollableScrollPhysics(),
      padding: EdgeInsets.symmetric(horizontal: 20.w, vertical: 16.h),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          // Top Back Button
          AppCircleIconButton(
            icon: Directionality.of(context) == TextDirection.rtl
                ? LucideIcons.chevronRight
                : LucideIcons.chevronLeft,
            onTap: () => context.pop(),
          ),
          SizedBox(height: 18.h),

          // Real Page Title
          Text(
            s.clinicalSummaryTitle,
            style: AppTextStyles.display26InkExtraBold,
          ),
          SizedBox(height: 6.h),

          // Shimmer Skeletons
          Shimmer.fromColors(
            baseColor: AppColors.line.withValues(alpha: 0.45),
            highlightColor: AppColors.surface,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                // Last Updated Row Skeleton
                Row(
                  children: [
                    _SkeletonBox(width: 14.w, height: 14.w, isCircle: true),
                    SizedBox(width: 6.w),
                    _SkeletonBox(width: 165.w, height: 13.h),
                  ],
                ),
                SizedBox(height: 18.h),

                // 5 Category Cards Skeletons
                ...List.generate(
                  5,
                  (index) => Padding(
                    padding: EdgeInsets.only(bottom: 12.h),
                    child: _buildCategoryCardSkeleton(),
                  ),
                ),
                SizedBox(height: 6.h),

                // Privacy Notice Banner Skeleton
                _SkeletonCard(
                  padding: EdgeInsets.all(14.w),
                  borderRadius: 16.r,
                  child: Row(
                    children: [
                      _SkeletonBox(
                        width: 24.w,
                        height: 24.w,
                        borderRadius: 8.r,
                      ),
                      SizedBox(width: 12.w),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            _SkeletonBox(width: double.infinity, height: 11.h),
                            SizedBox(height: 6.h),
                            _SkeletonBox(width: 190.w, height: 11.h),
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildCategoryCardSkeleton() {
    return _SkeletonCard(
      padding: EdgeInsets.all(16.w),
      borderRadius: 20.r,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              _SkeletonBox(width: 40.w, height: 40.w, borderRadius: 12.r),
              SizedBox(width: 12.w),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    _SkeletonBox(width: 135.w, height: 15.h),
                    SizedBox(height: 6.h),
                    _SkeletonBox(width: 180.w, height: 12.h),
                  ],
                ),
              ),
              _SkeletonBox(width: 20.w, height: 20.w, isCircle: true),
            ],
          ),
          SizedBox(height: 14.h),
          Wrap(
            spacing: 8.w,
            runSpacing: 8.h,
            children: [
              _SkeletonBox(width: 78.w, height: 28.h, borderRadius: 14.r),
              _SkeletonBox(width: 96.w, height: 28.h, borderRadius: 14.r),
            ],
          ),
        ],
      ),
    );
  }
}

class _SkeletonCard extends StatelessWidget {
  final EdgeInsetsGeometry padding;
  final double borderRadius;
  final Widget child;

  const _SkeletonCard({
    required this.padding,
    required this.borderRadius,
    required this.child,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: padding,
      decoration: BoxDecoration(
        color: AppColors.surface.withValues(alpha: 0.6),
        borderRadius: BorderRadius.circular(borderRadius),
      ),
      child: child,
    );
  }
}

class _SkeletonBox extends StatelessWidget {
  final double width;
  final double height;
  final double? borderRadius;
  final bool isCircle;

  const _SkeletonBox({
    required this.width,
    required this.height,
    this.borderRadius,
    this.isCircle = false,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      width: width,
      height: height,
      decoration: BoxDecoration(
        color: Colors.white,
        shape: isCircle ? BoxShape.circle : BoxShape.rectangle,
        borderRadius: isCircle
            ? null
            : BorderRadius.circular(borderRadius ?? 6.r),
      ),
    );
  }
}
