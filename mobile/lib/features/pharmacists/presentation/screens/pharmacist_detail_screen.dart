import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/date_formatter_helper.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/consultation_symptoms_screen.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Pharmacist profile (Figma PHM-02). It receives the pharmacist that was
/// already loaded by the list, so it needs no extra request.
class PharmacistDetailScreen extends StatelessWidget {
  const PharmacistDetailScreen({super.key, required this.pharmacist});

  final PharmacistEntity pharmacist;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final available = pharmacist.isAvailableForRequests;
    final bio = pharmacist.bio?.trim();

    return Scaffold(
      appBar: AppBar(title: Text(s.pharmacistProfileTitle)),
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
                    _Header(pharmacist: pharmacist),
                    SizedBox(height: AppDimensions.spacing24.h),
                    Row(
                      children: [
                        Expanded(
                          child: _StatTile(
                            label: s.consultationFeeLabel,
                            value:
                                '${formatFee(pharmacist.consultationFee)} ${s.currencyEgp}',
                            valueStyle: AppTextStyles.label15InkBold,
                          ),
                        ),
                        SizedBox(width: AppDimensions.spacing12.w),
                        Expanded(
                          child: _StatTile(
                            label: s.requestsLabel,
                            value: available
                                ? s.acceptingNow
                                : s.notAcceptingNow,
                            valueStyle: available
                                ? AppTextStyles.label14PrimaryBold
                                : AppTextStyles.label14InkBold,
                          ),
                        ),
                      ],
                    ),
                    SizedBox(height: AppDimensions.spacing12.h),
                    _VerifiedBanner(verifiedAtUtc: pharmacist.verifiedAtUtc),
                    if (bio != null && bio.isNotEmpty) ...[
                      SizedBox(height: AppDimensions.spacing24.h),
                      Text(s.aboutLabel, style: AppTextStyles.label15InkBold),
                      SizedBox(height: AppDimensions.spacing8.h),
                      Text(bio, style: AppTextStyles.body14MutedRegular),
                    ],
                  ],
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
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  AppPrimaryButton(
                    text: s.requestConsultationButton,
                    prefixIcon: Icons.forum_outlined,
                    onPressed: available
                        ? () => Navigator.of(context).push(
                            MaterialPageRoute<void>(
                              builder: (_) => ConsultationSymptomsScreen(
                                pharmacist: pharmacist,
                              ),
                            ),
                          )
                        : null,
                  ),
                  SizedBox(height: AppDimensions.spacing8.h),
                  Text(
                    s.noPaymentUntilAccepted,
                    textAlign: TextAlign.center,
                    style: AppTextStyles.caption12MutedRegular,
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _Header extends StatelessWidget {
  const _Header({required this.pharmacist});

  final PharmacistEntity pharmacist;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final available = pharmacist.isAvailableForRequests;

    return Center(
      child: Column(
        children: [
          Container(
            width: 84.w,
            height: 84.w,
            decoration: const BoxDecoration(
              color: AppColors.primaryTint,
              shape: BoxShape.circle,
            ),
            child: Icon(
              Icons.medical_services_outlined,
              color: AppColors.primary,
              size: 38.sp,
            ),
          ),
          SizedBox(height: AppDimensions.spacing12.h),
          Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Flexible(
                child: Text(
                  pharmacistTitle(s, pharmacist),
                  textAlign: TextAlign.center,
                  style: AppTextStyles.heading18InkSemiBold,
                ),
              ),
              SizedBox(width: AppDimensions.spacing6.w),
              Icon(
                Icons.verified_rounded,
                size: 20.sp,
                color: AppColors.availableDot,
              ),
            ],
          ),
          if (pharmacist.fullName != null) ...[
            SizedBox(height: AppDimensions.spacing4.h),
            Text(
              specializationLabel(s, pharmacist.specialization),
              textAlign: TextAlign.center,
              style: AppTextStyles.body14MutedRegular,
            ),
          ],
          SizedBox(height: AppDimensions.spacing8.h),
          Container(
            padding: EdgeInsets.symmetric(
              horizontal: AppDimensions.spacing12.w,
              vertical: AppDimensions.spacing4.h,
            ),
            decoration: BoxDecoration(
              color: available ? AppColors.primaryTint : AppColors.skeletonBg,
              borderRadius: BorderRadius.circular(20.r),
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Container(
                  width: 7.w,
                  height: 7.w,
                  decoration: BoxDecoration(
                    color: available ? AppColors.availableDot : AppColors.muted,
                    shape: BoxShape.circle,
                  ),
                ),
                SizedBox(width: AppDimensions.spacing6.w),
                Text(
                  available ? s.pharmacistAvailable : s.pharmacistBusy,
                  style: available
                      ? AppTextStyles.caption12SuccessSemiBold
                      : AppTextStyles.caption12MutedSemiBold,
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _StatTile extends StatelessWidget {
  const _StatTile({
    required this.label,
    required this.value,
    required this.valueStyle,
  });

  final String label;
  final String value;
  final TextStyle valueStyle;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: EdgeInsets.all(AppDimensions.spacing12.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        border: Border.all(color: AppColors.line),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(label, style: AppTextStyles.caption12MutedRegular),
          SizedBox(height: AppDimensions.spacing4.h),
          Text(value, style: valueStyle),
        ],
      ),
    );
  }
}

class _VerifiedBanner extends StatelessWidget {
  const _VerifiedBanner({required this.verifiedAtUtc});

  final DateTime? verifiedAtUtc;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isArabic = Localizations.localeOf(context).languageCode == 'ar';
    final date = verifiedAtUtc == null
        ? null
        : DateFormatterHelper.formatReadableDate(
            verifiedAtUtc!.toLocal(),
            isArabic: isArabic,
          );

    return Container(
      width: double.infinity,
      padding: EdgeInsets.all(AppDimensions.spacing12.w),
      decoration: BoxDecoration(
        color: AppColors.primaryTint,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      ),
      child: Row(
        children: [
          Icon(
            Icons.verified_user_outlined,
            size: 22.sp,
            color: AppColors.primary,
          ),
          SizedBox(width: AppDimensions.spacing12.w),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  s.verifiedPharmacistTitle,
                  style: AppTextStyles.label14PrimaryBold,
                ),
                if (date != null) ...[
                  SizedBox(height: AppDimensions.spacing4.h),
                  Text(
                    s.credentialsApprovedOn(date),
                    style: AppTextStyles.caption12MutedRegular,
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}
