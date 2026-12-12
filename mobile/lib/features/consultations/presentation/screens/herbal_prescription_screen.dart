import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/date_formatter_helper.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/domain/entities/herbal_prescription_entity.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// The herbal prescription the pharmacist issued for a consultation.
class HerbalPrescriptionScreen extends StatelessWidget {
  const HerbalPrescriptionScreen({super.key, required this.prescription});

  final HerbalPrescriptionEntity prescription;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isArabic = Localizations.localeOf(context).languageCode == 'ar';
    final issued = DateFormatterHelper.formatReadableDate(
      prescription.issuedAtUtc?.toLocal(),
      isArabic: isArabic,
    );

    return Scaffold(
      appBar: AppBar(title: Text(s.prescriptionTitle)),
      body: SafeArea(
        child: ListView(
          padding: EdgeInsets.all(AppDimensions.spacing24.w),
          children: [
            _Card(
              child: Column(
                children: [
                  _InfoRow(
                    label: s.prescriptionNumberLabel,
                    value: prescription.number,
                  ),
                  _InfoRow(label: s.prescriptionIssuedLabel, value: issued),
                  _InfoRow(
                    label: s.prescriptionDurationLabel,
                    value: '${prescription.durationDays} ${s.daysUnit}',
                  ),
                ],
              ),
            ),
            if (prescription.diagnosis != null) ...[
              _Section(title: s.diagnosisLabel, body: prescription.diagnosis!),
            ],
            SizedBox(height: AppDimensions.spacing24.h),
            Text(s.herbsLabel, style: AppTextStyles.heading18InkSemiBold),
            SizedBox(height: AppDimensions.spacing12.h),
            if (prescription.herbs.isEmpty)
              Text(s.noHerbsListed, style: AppTextStyles.body14MutedRegular)
            else
              for (final herb in prescription.herbs) _HerbCard(herb: herb),
            if (prescription.interactionWarnings != null) ...[
              SizedBox(height: AppDimensions.spacing12.h),
              _Warning(
                title: s.interactionWarningsLabel,
                body: prescription.interactionWarnings!,
              ),
            ],
            if (prescription.lifestyleInstructions != null)
              _Section(
                title: s.lifestyleLabel,
                body: prescription.lifestyleInstructions!,
              ),
          ],
        ),
      ),
    );
  }
}

class _Card extends StatelessWidget {
  const _Card({required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      margin: EdgeInsets.only(bottom: AppDimensions.spacing12.h),
      padding: EdgeInsets.all(AppDimensions.spacing16.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        border: Border.all(color: AppColors.line),
      ),
      child: child,
    );
  }
}

class _InfoRow extends StatelessWidget {
  const _InfoRow({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.symmetric(vertical: AppDimensions.spacing4.h),
      child: Row(
        children: [
          Expanded(
            child: Text(label, style: AppTextStyles.caption12MutedRegular),
          ),
          Flexible(
            child: Text(
              value,
              textAlign: TextAlign.end,
              style: AppTextStyles.label14InkBold,
            ),
          ),
        ],
      ),
    );
  }
}

class _Section extends StatelessWidget {
  const _Section({required this.title, required this.body});

  final String title;
  final String body;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.only(top: AppDimensions.spacing16.h),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(title, style: AppTextStyles.heading18InkSemiBold),
          SizedBox(height: AppDimensions.spacing8.h),
          Text(body, style: AppTextStyles.body16BodyRegular),
        ],
      ),
    );
  }
}

class _HerbCard extends StatelessWidget {
  const _HerbCard({required this.herb});

  final PrescribedHerbEntity herb;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return _Card(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(herb.name, style: AppTextStyles.label15InkBold),
          SizedBox(height: AppDimensions.spacing8.h),
          if (herb.dosage.isNotEmpty)
            _InfoRow(label: s.dosageLabel, value: herb.dosage),
          if (herb.frequency != null)
            _InfoRow(label: s.frequencyLabel, value: herb.frequency!),
          if (herb.duration != null)
            _InfoRow(label: s.prescriptionDurationLabel, value: herb.duration!),
          if (herb.preparation.isNotEmpty) ...[
            SizedBox(height: AppDimensions.spacing8.h),
            Text(
              s.preparationLabel,
              style: AppTextStyles.caption12MutedRegular,
            ),
            SizedBox(height: AppDimensions.spacing4.h),
            Text(herb.preparation, style: AppTextStyles.body14MutedRegular),
          ],
        ],
      ),
    );
  }
}

class _Warning extends StatelessWidget {
  const _Warning({required this.title, required this.body});

  final String title;
  final String body;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: EdgeInsets.all(AppDimensions.spacing16.w),
      decoration: BoxDecoration(
        color: AppColors.warmTint,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(
                Icons.warning_amber_rounded,
                size: 20.sp,
                color: AppColors.warmInk,
              ),
              SizedBox(width: AppDimensions.spacing8.w),
              Expanded(child: Text(title, style: AppTextStyles.label15InkBold)),
            ],
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          Text(body, style: AppTextStyles.body14MutedRegular),
        ],
      ),
    );
  }
}
