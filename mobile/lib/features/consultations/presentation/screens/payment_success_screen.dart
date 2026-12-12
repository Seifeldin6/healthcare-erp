import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/di/dependency_injection.dart';
import 'package:healthcare_app/core/networking/api_result.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/features/consultations/domain/entities/payment_receipt_entity.dart';
import 'package:healthcare_app/features/consultations/domain/usecases/get_consultation_use_case.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/consultation_chat_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/payment_widgets.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Payment succeeded (Figma PAY-02).
class PaymentSuccessScreen extends StatefulWidget {
  const PaymentSuccessScreen({
    super.key,
    required this.consultation,
    required this.receipt,
  });

  final ConsultationEntity consultation;
  final PaymentReceiptEntity receipt;

  @override
  State<PaymentSuccessScreen> createState() => _PaymentSuccessScreenState();
}

class _PaymentSuccessScreenState extends State<PaymentSuccessScreen> {
  bool _opening = false;

  /// The chat room exists only after the payment, so the consultation is
  /// loaded again to get it. If it is not ready yet we go back to the status
  /// screen, which keeps refreshing.
  Future<void> _openChat() async {
    if (_opening) return;
    setState(() => _opening = true);

    final navigator = Navigator.of(context);
    final result = await getIt<GetConsultationUseCase>()(
      widget.consultation.id,
    );
    if (!mounted) return;
    setState(() => _opening = false);

    if (result case Success(:final data)) {
      final roomId = data.chatRoomId;
      if (roomId != null && data.canOpenChat) {
        await navigator.push(
          MaterialPageRoute<void>(
            builder: (_) => ConsultationChatScreen(
              consultationId: data.id,
              chatRoomId: roomId,
              isReadOnly: data.isChatReadOnly,
            ),
          ),
        );
        return;
      }
    }
    navigator.pop();
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final amount =
        '${formatFee(widget.consultation.agreedFeeAmount)} ${s.currencyEgp}';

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
                      icon: Icons.check_rounded,
                      color: AppColors.success,
                      haloColor: AppColors.primaryTint,
                    ),
                    SizedBox(height: AppDimensions.spacing12.h),
                    PaymentPill(
                      text: s.paymentPaidPill,
                      color: AppColors.success,
                      background: AppColors.primaryTint,
                    ),
                    SizedBox(height: AppDimensions.spacing8.h),
                    Text(
                      s.paymentSuccessTitle,
                      textAlign: TextAlign.center,
                      style: AppTextStyles.heading20InkExtraBold,
                    ),
                    SizedBox(height: AppDimensions.spacing8.h),
                    Text(
                      s.paymentSuccessBody,
                      textAlign: TextAlign.center,
                      style: AppTextStyles.body14MutedRegular,
                    ),
                    SizedBox(height: AppDimensions.spacing24.h),
                    PaymentCard(
                      children: [
                        PaymentRow(
                          label: s.amountPaidLabel,
                          value: amount,
                          emphasized: true,
                        ),
                        const Divider(height: 1, color: AppColors.line),
                        PaymentRow(
                          label: s.paymentIdLabel,
                          value: shortReference(widget.receipt.paymentId),
                        ),
                        if (widget.receipt.transactionId != null)
                          PaymentRow(
                            label: s.transactionIdLabel,
                            value: widget.receipt.transactionId!,
                          ),
                        if (widget.consultation.pharmacistName != null)
                          PaymentRow(
                            label: s.pharmacistLabel,
                            value: widget.consultation.pharmacistName!,
                          ),
                        PaymentRow(
                          label: s.consultationLabel,
                          value: shortReference(widget.consultation.id),
                        ),
                        PaymentRow(
                          label: s.dateLabel,
                          value: formatDateTime(context, widget.receipt.paidAt),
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
              child: AppPrimaryButton(
                text: s.openChatButton,
                prefixIcon: Icons.forum_outlined,
                isLoading: _opening,
                onPressed: _openChat,
              ),
            ),
            TextButton(
              onPressed: () =>
                  Navigator.of(context).popUntil((route) => route.isFirst),
              child: Text(
                s.goToHomeButton,
                style: AppTextStyles.label14MutedRegular,
              ),
            ),
            SizedBox(height: AppDimensions.spacing8.h),
          ],
        ),
      ),
    );
  }
}
