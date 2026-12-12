import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/consultation_review_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/request_pharmacist_summary.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/request_step_header.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Consultation request, step 1: describe the symptoms (Figma CON-01).
class ConsultationSymptomsScreen extends StatefulWidget {
  const ConsultationSymptomsScreen({
    super.key,
    required this.pharmacist,
    this.initialSymptoms = '',
  });

  final PharmacistEntity pharmacist;
  final String initialSymptoms;

  static const int minLength = 10;
  static const int maxLength = 1000;

  @override
  State<ConsultationSymptomsScreen> createState() =>
      _ConsultationSymptomsScreenState();
}

class _ConsultationSymptomsScreenState
    extends State<ConsultationSymptomsScreen> {
  final _formKey = GlobalKey<FormState>();
  late final TextEditingController _controller;

  @override
  void initState() {
    super.initState();
    _controller = TextEditingController(text: widget.initialSymptoms);
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  void _continue() {
    if (!(_formKey.currentState?.validate() ?? false)) return;
    FocusScope.of(context).unfocus();
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => ConsultationReviewScreen(
          pharmacist: widget.pharmacist,
          symptoms: _controller.text.trim(),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Scaffold(
      appBar: AppBar(title: Text(s.requestConsultationButton)),
      body: SafeArea(
        child: Column(
          children: [
            Expanded(
              child: SingleChildScrollView(
                keyboardDismissBehavior:
                    ScrollViewKeyboardDismissBehavior.onDrag,
                padding: EdgeInsets.fromLTRB(
                  AppDimensions.spacing24.w,
                  AppDimensions.spacing16.h,
                  AppDimensions.spacing24.w,
                  AppDimensions.spacing24.h,
                ),
                child: Form(
                  key: _formKey,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const RequestStepHeader(current: 1, total: 2),
                      SizedBox(height: AppDimensions.spacing24.h),
                      Text(
                        s.describeSymptomsTitle,
                        style: AppTextStyles.heading20InkExtraBold,
                      ),
                      SizedBox(height: AppDimensions.spacing8.h),
                      Text(
                        s.describeSymptomsSubtitle,
                        style: AppTextStyles.body14MutedRegular,
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      RequestPharmacistSummary(pharmacist: widget.pharmacist),
                      SizedBox(height: AppDimensions.spacing24.h),
                      Text(
                        s.symptomsFieldLabel,
                        style: AppTextStyles.label14InkSemiBold,
                      ),
                      SizedBox(height: AppDimensions.spacing8.h),
                      TextFormField(
                        controller: _controller,
                        minLines: 6,
                        maxLines: 10,
                        maxLength: ConsultationSymptomsScreen.maxLength,
                        keyboardType: TextInputType.multiline,
                        textInputAction: TextInputAction.newline,
                        style: AppTextStyles.body16InkRegular,
                        decoration: InputDecoration(
                          hintText: s.symptomsHint,
                          hintStyle: AppTextStyles.label14MutedRegular,
                          helperText: s.symptomsHelper,
                          helperMaxLines: 2,
                          helperStyle: AppTextStyles.caption12MutedRegular,
                        ),
                        validator: (value) {
                          final text = value?.trim() ?? '';
                          if (text.length <
                              ConsultationSymptomsScreen.minLength) {
                            return s.symptomsTooShort;
                          }
                          return null;
                        },
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      Text(
                        s.durationLabel,
                        style: AppTextStyles.label14InkSemiBold,
                      ),
                      SizedBox(height: AppDimensions.spacing8.h),
                      Container(
                        width: double.infinity,
                        padding: EdgeInsets.all(AppDimensions.spacing12.w),
                        decoration: BoxDecoration(
                          color: AppColors.noticeBg,
                          borderRadius: BorderRadius.circular(
                            AppDimensions.cardRadius.r,
                          ),
                        ),
                        child: Row(
                          children: [
                            Icon(
                              Icons.schedule_rounded,
                              size: 18.sp,
                              color: AppColors.muted,
                            ),
                            SizedBox(width: AppDimensions.spacing8.w),
                            Text(
                              s.duration24Hours,
                              style: AppTextStyles.body16InkRegular,
                            ),
                          ],
                        ),
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      const _WhatHappensNext(),
                    ],
                  ),
                ),
              ),
            ),
            Padding(
              padding: EdgeInsets.fromLTRB(
                AppDimensions.spacing24.w,
                AppDimensions.spacing8.h,
                AppDimensions.spacing24.w,
                AppDimensions.spacing16.h,
              ),
              child: AppPrimaryButton(
                text: s.continueToReviewButton,
                suffixIcon: Icons.arrow_forward_rounded,
                onPressed: _continue,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _WhatHappensNext extends StatelessWidget {
  const _WhatHappensNext();

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final steps = [s.whatHappensStep1, s.whatHappensStep2, s.whatHappensStep3];

    return Container(
      width: double.infinity,
      padding: EdgeInsets.all(AppDimensions.spacing16.w),
      decoration: BoxDecoration(
        color: AppColors.noticeBg,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(s.whatHappensNextTitle, style: AppTextStyles.label15InkBold),
          SizedBox(height: AppDimensions.spacing12.h),
          for (var i = 0; i < steps.length; i++) ...[
            if (i > 0) SizedBox(height: AppDimensions.spacing8.h),
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Container(
                  width: 22.w,
                  height: 22.w,
                  alignment: Alignment.center,
                  decoration: BoxDecoration(
                    color: i == 0 ? AppColors.primary : AppColors.primaryTint,
                    shape: BoxShape.circle,
                  ),
                  child: Text(
                    '${i + 1}',
                    style: AppTextStyles.caption12PrimaryBold.copyWith(
                      color: i == 0 ? Colors.white : AppColors.primary,
                    ),
                  ),
                ),
                SizedBox(width: AppDimensions.spacing8.w),
                Expanded(
                  child: Text(
                    steps[i],
                    style: AppTextStyles.body14MutedRegular,
                  ),
                ),
              ],
            ),
          ],
        ],
      ),
    );
  }
}
