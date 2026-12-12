import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/payment_widgets.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Payment did not go through (Figma PAY-03). The consultation stays
/// accepted, so the patient can try again.
class PaymentFailedScreen extends StatelessWidget {
  const PaymentFailedScreen({
    super.key,
    required this.consultation,
    required this.message,
    required this.attemptedAt,
  });

  final ConsultationEntity consultation;

  /// What the server (or the network layer) said went wrong.
  final String message;
  final DateTime attemptedAt;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final amount =
        '${formatFee(consultation.agreedFeeAmount)} ${s.currencyEgp}';

    return Scaffold(
      body: SafeArea(
        child: Column(
          children: [
            Expanded(
              child: SingleChildScrollView(
                padding: EdgeInsets.fromLTRB(
                  AppDimensions.spacing24.w,
                  AppDimensions.spacing32.h,
                  AppDimensions.spacing24.w,
                  AppDimensions.spacing24.h,
                ),
                child: Column(
                  children: [
                    const PaymentResultIcon(
                      icon: Icons.close_rounded,
                      color: AppColors.error,
                      haloColor: AppColors.errorTint,
                    ),
                    SizedBox(height: AppDimensions.spacing12.h),
                    PaymentPill(
                      text: s.paymentFailedPill,
                      color: AppColors.error,
                      background: AppColors.errorTint,
                    ),
                    SizedBox(height: AppDimensions.spacing8.h),
                    Text(
                      s.paymentFailedTitle,
                      textAlign: TextAlign.center,
                      style: AppTextStyles.heading20InkExtraBold,
                    ),
                    SizedBox(height: AppDimensions.spacing8.h),
                    Text(
                      s.paymentFailedBody,
                      textAlign: TextAlign.center,
                      style: AppTextStyles.body14MutedRegular,
                    ),
                    SizedBox(height: AppDimensions.spacing24.h),
                    PaymentCard(
                      children: [
                        PaymentRow(
                          label: s.amountLabel,
                          value: amount,
                          emphasized: true,
                        ),
                        PaymentRow(
                          label: s.consultationLabel,
                          value: shortReference(consultation.id),
                        ),
                        PaymentRow(
                          label: s.attemptedLabel,
                          value: formatDateTime(context, attemptedAt),
                        ),
                      ],
                    ),
                    SizedBox(height: AppDimensions.spacing16.h),
                    Container(
                      width: double.infinity,
                      padding: EdgeInsets.all(AppDimensions.spacing12.w),
                      decoration: BoxDecoration(
                        color: AppColors.noticeBg,
                        borderRadius: BorderRadius.circular(
                          AppDimensions.cardRadius.r,
                        ),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            s.paymentFailedNote,
                            style: AppTextStyles.caption12MutedRegular,
                          ),
                          if (message.isNotEmpty) ...[
                            SizedBox(height: AppDimensions.spacing8.h),
                            Text(
                              message,
                              style: AppTextStyles.caption12MutedRegular,
                            ),
                          ],
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
            Padding(
              padding: EdgeInsets.fromLTRB(
                AppDimensions.spacing24.w,
                AppDimensions.spacing8.h,
                AppDimensions.spacing24.w,
                AppDimensions.spacing8.h,
              ),
              child: Column(
                children: [
                  AppPrimaryButton(
                    text: s.tryAgainButton,
                    prefixIcon: Icons.refresh_rounded,
                    onPressed: () => Navigator.of(context).pop(),
                  ),
                  SizedBox(height: AppDimensions.spacing8.h),
                  SizedBox(
                    width: double.infinity,
                    child: OutlinedButton(
                      onPressed: () {
                        // Close this screen and the review screen.
                        Navigator.of(context)
                          ..pop()
                          ..pop();
                      },
                      style: OutlinedButton.styleFrom(
                        foregroundColor: AppColors.ink,
                        side: const BorderSide(color: AppColors.line),
                        padding: EdgeInsets.symmetric(
                          vertical: AppDimensions.spacing12.h,
                        ),
                        shape: RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(
                            AppDimensions.buttonRadius.r,
                          ),
                        ),
                      ),
                      child: Text(s.backToConsultationButton),
                    ),
                  ),
                ],
              ),
            ),
            SizedBox(height: AppDimensions.spacing8.h),
          ],
        ),
      ),
    );
  }
}
