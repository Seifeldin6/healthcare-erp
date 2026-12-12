import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/di/dependency_injection.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/payment_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/payment_state.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/payment_failed_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/payment_success_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/payment_widgets.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// "Review and pay": the last check before the fee is paid (Figma PAY-01).
class PaymentReviewScreen extends StatelessWidget {
  const PaymentReviewScreen({super.key, required this.consultation});

  final ConsultationEntity consultation;

  @override
  Widget build(BuildContext context) {
    return BlocProvider<PaymentCubit>(
      create: (_) => getIt<PaymentCubit>(),
      child: _ReviewView(consultation: consultation),
    );
  }
}

class _ReviewView extends StatelessWidget {
  const _ReviewView({required this.consultation});

  final ConsultationEntity consultation;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final fee = '${formatFee(consultation.agreedFeeAmount)} ${s.currencyEgp}';

    return BlocListener<PaymentCubit, PaymentState>(
      listenWhen: (previous, current) => previous.status != current.status,
      listener: (context, state) async {
        final navigator = Navigator.of(context);
        final cubit = context.read<PaymentCubit>();
        if (state.status == PaymentStatus.success) {
          navigator.pushReplacement(
            MaterialPageRoute<void>(
              builder: (_) => PaymentSuccessScreen(
                consultation: consultation,
                receipt: state.receipt!,
              ),
            ),
          );
        } else if (state.status == PaymentStatus.failure) {
          await navigator.push(
            MaterialPageRoute<void>(
              builder: (_) => PaymentFailedScreen(
                consultation: consultation,
                message: state.errorMessage ?? '',
                attemptedAt: state.attemptedAt ?? DateTime.now(),
              ),
            ),
          );
          cubit.reset();
        }
      },
      child: Scaffold(
        appBar: AppBar(title: Text(s.paymentTitle)),
        body: SafeArea(
          child: Column(
            children: [
              Expanded(
                child: SingleChildScrollView(
                  padding: EdgeInsets.fromLTRB(
                    AppDimensions.spacing24.w,
                    AppDimensions.spacing16.h,
                    AppDimensions.spacing24.w,
                    AppDimensions.spacing24.h,
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        s.reviewAndPayTitle,
                        style: AppTextStyles.heading20InkExtraBold,
                      ),
                      SizedBox(height: AppDimensions.spacing8.h),
                      Text(
                        s.reviewAndPaySubtitle,
                        style: AppTextStyles.body14MutedRegular,
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      PaymentCard(
                        children: [
                          if (consultation.pharmacistName != null)
                            PaymentRow(
                              label: s.pharmacistLabel,
                              value: consultation.pharmacistName!,
                            ),
                          PaymentRow(
                            label: s.consultationLabel,
                            value: shortReference(consultation.id),
                          ),
                          PaymentRow(
                            label: s.requestedLabel,
                            value: formatDateTime(
                              context,
                              consultation.requestedAtUtc,
                            ),
                          ),
                        ],
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      Container(
                        width: double.infinity,
                        padding: EdgeInsets.all(AppDimensions.spacing16.w),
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
                              s.feeSectionLabel,
                              style: AppTextStyles.caption12MutedRegular,
                            ),
                            SizedBox(height: AppDimensions.spacing8.h),
                            Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    s.consultationFeeLabel,
                                    style: AppTextStyles.body14MutedRegular,
                                  ),
                                ),
                                Text(
                                  fee,
                                  style: AppTextStyles.label14InkSemiBold,
                                ),
                              ],
                            ),
                            const Divider(color: AppColors.line),
                            Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    s.totalToPayLabel,
                                    style: AppTextStyles.label15InkBold,
                                  ),
                                ),
                                Text(
                                  fee,
                                  style: AppTextStyles.heading20InkExtraBold
                                      .copyWith(color: AppColors.primary),
                                ),
                              ],
                            ),
                            SizedBox(height: AppDimensions.spacing8.h),
                            Text(
                              s.agreedFeeNote,
                              style: AppTextStyles.caption12MutedRegular,
                            ),
                          ],
                        ),
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      PaymentCard(
                        children: [
                          Row(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Container(
                                width: 36.w,
                                height: 36.w,
                                decoration: const BoxDecoration(
                                  color: AppColors.primaryTint,
                                  shape: BoxShape.circle,
                                ),
                                child: Icon(
                                  Icons.lock_outline_rounded,
                                  size: 18.sp,
                                  color: AppColors.primary,
                                ),
                              ),
                              SizedBox(width: AppDimensions.spacing12.w),
                              Expanded(
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      s.securePaymentTitle,
                                      style: AppTextStyles.label15InkBold,
                                    ),
                                    Text(
                                      s.securePaymentBody,
                                      style:
                                          AppTextStyles.caption12MutedRegular,
                                    ),
                                  ],
                                ),
                              ),
                            ],
                          ),
                        ],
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
                child: BlocBuilder<PaymentCubit, PaymentState>(
                  builder: (context, state) {
                    return AppPrimaryButton(
                      text: '${s.confirmAndPayButton} · $fee',
                      prefixIcon: Icons.lock_outline_rounded,
                      isLoading: state.isPaying,
                      onPressed: () => context.read<PaymentCubit>().pay(
                        consultationId: consultation.id,
                        amount: consultation.agreedFeeAmount,
                      ),
                    );
                  },
                ),
              ),
              TextButton(
                onPressed: () => Navigator.of(context).pop(),
                child: Text(
                  s.backToConsultationButton,
                  style: AppTextStyles.label14MutedRegular,
                ),
              ),
              SizedBox(height: AppDimensions.spacing8.h),
            ],
          ),
        ),
      ),
    );
  }
}
