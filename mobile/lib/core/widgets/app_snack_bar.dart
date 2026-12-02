import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

enum AppSnackBarType { success, error }

abstract final class AppSnackBar {
  static void success(
    BuildContext context, {
    required String message,
    String? title,
  }) => _show(
    context,
    message: message,
    title: title,
    type: AppSnackBarType.success,
  );

  static void error(
    BuildContext context, {
    required String message,
    String? title,
  }) => _show(
    context,
    message: message,
    title: title,
    type: AppSnackBarType.error,
  );

  static void _show(
    BuildContext context, {
    required String message,
    required AppSnackBarType type,
    String? title,
  }) {
    final messenger = ScaffoldMessenger.of(context);
    messenger
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          behavior: SnackBarBehavior.floating,
          backgroundColor: Colors.transparent,
          elevation: 0,
          padding: EdgeInsets.zero,
          margin: EdgeInsets.fromLTRB(16.w, 0, 16.w, 16.h),
          duration: Duration(seconds: type == AppSnackBarType.error ? 4 : 3),
          content: _SnackBarContent(
            type: type,
            title: title,
            message: message,
            onClose: messenger.hideCurrentSnackBar,
          ),
        ),
      );
  }
}

class _SnackBarContent extends StatelessWidget {
  const _SnackBarContent({
    required this.type,
    required this.message,
    required this.onClose,
    this.title,
  });

  final AppSnackBarType type;
  final String message;
  final String? title;
  final VoidCallback onClose;

  @override
  Widget build(BuildContext context) {
    final isError = type == AppSnackBarType.error;
    final color = isError ? AppColors.error : AppColors.primary;
    final tint = isError
        ? AppColors.error.withValues(alpha: 0.12)
        : AppColors.primaryTint;
    final icon = isError ? LucideIcons.circleAlert : LucideIcons.circleCheck;

    return Container(
      padding: EdgeInsetsDirectional.fromSTEB(12.w, 12.h, 8.w, 12.h),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(16.r),
        border: Border.all(color: color.withValues(alpha: 0.25)),
        boxShadow: [
          BoxShadow(
            color: AppColors.ink.withValues(alpha: 0.08),
            blurRadius: 16,
            offset: const Offset(0, 6),
          ),
        ],
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.center,
        children: [
          Container(
            width: 36.w,
            height: 36.w,
            decoration: BoxDecoration(
              color: tint,
              borderRadius: BorderRadius.circular(10.r),
            ),
            child: Icon(icon, color: color, size: 20.sp),
          ),
          SizedBox(width: 12.w),
          Expanded(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                if (title != null)
                  Text(title!, style: AppTextStyles.label14InkSemiBold),
                Text(
                  message,
                  style: title != null
                      ? AppTextStyles.caption13BodyRegular.copyWith(
                          color: AppColors.muted,
                        )
                      : AppTextStyles.caption13BodyRegular.copyWith(
                          color: AppColors.ink,
                          fontWeight: FontWeight.w500,
                        ),
                ),
              ],
            ),
          ),
          IconButton(
            onPressed: onClose,
            visualDensity: VisualDensity.compact,
            icon: Icon(LucideIcons.x, color: AppColors.muted, size: 18.sp),
          ),
        ],
      ),
    );
  }
}
