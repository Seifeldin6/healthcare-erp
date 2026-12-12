import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:intl/intl.dart';

/// First 8 characters of an id, in capitals ("A1B2C3D4").
String shortReference(String id) {
  return id.length > 8 ? id.substring(0, 8).toUpperCase() : id.toUpperCase();
}

/// "12 Mar 2026, 4:44 PM" in the app language.
String formatDateTime(BuildContext context, DateTime? value) {
  if (value == null) return '';
  final locale = Localizations.localeOf(context).toString();
  return DateFormat('d MMM y, h:mm a', locale).format(value.toLocal());
}

/// White rounded card that stacks its children with a small gap.
class PaymentCard extends StatelessWidget {
  const PaymentCard({super.key, required this.children});

  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: EdgeInsets.all(AppDimensions.spacing12.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        border: Border.all(color: AppColors.line),
      ),
      child: Column(
        children: [
          for (var i = 0; i < children.length; i++) ...[
            if (i > 0) SizedBox(height: AppDimensions.spacing8.h),
            children[i],
          ],
        ],
      ),
    );
  }
}

/// Label on one side, value on the other.
class PaymentRow extends StatelessWidget {
  const PaymentRow({
    super.key,
    required this.label,
    required this.value,
    this.emphasized = false,
  });

  final String label;
  final String value;
  final bool emphasized;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          flex: 2,
          child: Text(label, style: AppTextStyles.body14MutedRegular),
        ),
        SizedBox(width: AppDimensions.spacing8.w),
        Expanded(
          flex: 3,
          child: Text(
            value,
            textAlign: TextAlign.end,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: emphasized
                ? AppTextStyles.heading20InkExtraBold
                : AppTextStyles.label14InkSemiBold,
          ),
        ),
      ],
    );
  }
}

/// The big round icon with a soft halo, used by the result screens.
class PaymentResultIcon extends StatelessWidget {
  const PaymentResultIcon({
    super.key,
    required this.icon,
    required this.color,
    required this.haloColor,
  });

  final IconData icon;
  final Color color;
  final Color haloColor;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: 112.w,
      height: 112.w,
      alignment: Alignment.center,
      decoration: BoxDecoration(color: haloColor, shape: BoxShape.circle),
      child: Container(
        width: 64.w,
        height: 64.w,
        decoration: BoxDecoration(color: color, shape: BoxShape.circle),
        child: Icon(icon, size: 32.sp, color: Colors.white),
      ),
    );
  }
}

/// Small pill with a colored dot ("Paid", "Failed").
class PaymentPill extends StatelessWidget {
  const PaymentPill({
    super.key,
    required this.text,
    required this.color,
    required this.background,
  });

  final String text;
  final Color color;
  final Color background;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: EdgeInsets.symmetric(
        horizontal: AppDimensions.spacing8.w,
        vertical: AppDimensions.spacing4.h,
      ),
      decoration: BoxDecoration(
        color: background,
        borderRadius: BorderRadius.circular(20.r),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            width: 6.w,
            height: 6.w,
            decoration: BoxDecoration(color: color, shape: BoxShape.circle),
          ),
          SizedBox(width: AppDimensions.spacing4.w),
          Text(
            text,
            style: AppTextStyles.caption12PrimaryBold.copyWith(color: color),
          ),
        ],
      ),
    );
  }
}
