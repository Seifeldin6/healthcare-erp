import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';
import 'package:shimmer/shimmer.dart';

class PatientProfileShimmer extends StatelessWidget {
  const PatientProfileShimmer({super.key});

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return SingleChildScrollView(
      physics: const NeverScrollableScrollPhysics(),
      padding: EdgeInsets.symmetric(horizontal: 20.w, vertical: 16.h),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          // Top Bar: Real Title + Settings Button
          Row(
            mainAxisAlignment: MainAxisAlignment.spaceBetween,
            children: [
              Text(s.navProfile, style: AppTextStyles.display26InkExtraBold),
              Container(
                width: 44.w,
                height: 44.h,
                decoration: BoxDecoration(
                  color: AppColors.surface,
                  shape: BoxShape.circle,
                  border: Border.all(color: AppColors.line, width: 1),
                ),
                alignment: Alignment.center,
                child: Icon(
                  LucideIcons.settings,
                  size: 20.sp,
                  color: AppColors.ink,
                ),
              ),
            ],
          ),
          SizedBox(height: 18.h),

          // Shimmer Skeletons
          Shimmer.fromColors(
            baseColor: AppColors.line.withValues(alpha: 0.45),
            highlightColor: AppColors.surface,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                // 1. ProfileHeaderCard Skeleton
                _SkeletonCard(
                  padding: EdgeInsets.all(18.w),
                  borderRadius: 24.r,
                  child: Row(
                    children: [
                      _SkeletonBox(width: 64.w, height: 64.w, isCircle: true),
                      SizedBox(width: 14.w),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            _SkeletonBox(width: 150.w, height: 18.h),
                            SizedBox(height: 8.h),
                            _SkeletonBox(width: 190.w, height: 13.h),
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
                SizedBox(height: 22.h),

                // 2. Personal Information Section Skeleton
                _SkeletonBox(width: 130.w, height: 14.h),
                SizedBox(height: 10.h),
                _SkeletonCard(
                  padding: EdgeInsets.symmetric(
                    horizontal: 16.w,
                    vertical: 6.h,
                  ),
                  borderRadius: 20.r,
                  child: Column(
                    children: [
                      _buildInfoRowSkeleton(
                        labelWidth: 85.w,
                        valueWidth: 120.w,
                      ),
                      Divider(height: 1, thickness: 1, color: AppColors.line),
                      _buildInfoRowSkeleton(
                        labelWidth: 95.w,
                        valueWidth: 140.w,
                      ),
                      Divider(height: 1, thickness: 1, color: AppColors.line),
                      _buildInfoRowSkeleton(labelWidth: 65.w, valueWidth: 60.w),
                    ],
                  ),
                ),
                SizedBox(height: 22.h),

                // 3. Clinical Basics Section Skeleton
                _SkeletonBox(width: 115.w, height: 14.h),
                SizedBox(height: 10.h),
                Row(
                  children: [
                    Expanded(child: _buildMetricSkeleton()),
                    SizedBox(width: 10.w),
                    Expanded(child: _buildMetricSkeleton()),
                    SizedBox(width: 10.w),
                    Expanded(child: _buildMetricSkeleton()),
                  ],
                ),
                SizedBox(height: 22.h),

                // 4. Emergency Contact Section Skeleton
                _SkeletonBox(width: 140.w, height: 14.h),
                SizedBox(height: 10.h),
                _SkeletonCard(
                  padding: EdgeInsets.all(14.w),
                  borderRadius: 20.r,
                  child: Row(
                    children: [
                      _SkeletonBox(width: 40.w, height: 40.w, isCircle: true),
                      SizedBox(width: 14.w),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            _SkeletonBox(width: 130.w, height: 15.h),
                            SizedBox(height: 6.h),
                            _SkeletonBox(width: 115.w, height: 13.h),
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
                SizedBox(height: 18.h),

                // 5. ClinicalSummaryBanner Skeleton
                _SkeletonCard(
                  padding: EdgeInsets.all(16.w),
                  borderRadius: 20.r,
                  child: Row(
                    children: [
                      _SkeletonBox(
                        width: 40.w,
                        height: 40.w,
                        borderRadius: 14.r,
                      ),
                      SizedBox(width: 14.w),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            _SkeletonBox(width: 145.w, height: 15.h),
                            SizedBox(height: 6.h),
                            _SkeletonBox(width: double.infinity, height: 12.h),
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

  Widget _buildInfoRowSkeleton({
    required double labelWidth,
    required double valueWidth,
  }) {
    return Padding(
      padding: EdgeInsets.symmetric(vertical: 15.h),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          _SkeletonBox(width: labelWidth, height: 13.h),
          _SkeletonBox(width: valueWidth, height: 14.h),
        ],
      ),
    );
  }

  Widget _buildMetricSkeleton() {
    return _SkeletonCard(
      padding: EdgeInsets.symmetric(horizontal: 14.w, vertical: 14.h),
      borderRadius: 18.r,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          _SkeletonBox(width: 55.w, height: 11.h),
          SizedBox(height: 10.h),
          _SkeletonBox(width: 45.w, height: 18.h),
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
