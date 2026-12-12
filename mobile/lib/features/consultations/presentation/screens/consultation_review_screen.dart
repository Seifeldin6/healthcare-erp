import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/di/dependency_injection.dart';
import 'package:healthcare_app/core/routing/routes.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_dimensions.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/create_consultation_cubit.dart';
import 'package:healthcare_app/features/consultations/presentation/cubit/create_consultation_state.dart';
import 'package:healthcare_app/features/consultations/presentation/screens/consultation_status_screen.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/request_pharmacist_summary.dart';
import 'package:healthcare_app/features/consultations/presentation/widgets/request_step_header.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/features/pharmacists/presentation/helpers/pharmacist_ui_helpers.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Consultation request, step 2: review and consent (Figma CON-02).
class ConsultationReviewScreen extends StatelessWidget {
  const ConsultationReviewScreen({
    super.key,
    required this.pharmacist,
    required this.symptoms,
  });

  final PharmacistEntity pharmacist;
  final String symptoms;

  @override
  Widget build(BuildContext context) {
    return BlocProvider<CreateConsultationCubit>(
      create: (_) => getIt<CreateConsultationCubit>(),
      child: _ReviewView(pharmacist: pharmacist, symptoms: symptoms),
    );
  }
}

class _ReviewView extends StatefulWidget {
  const _ReviewView({required this.pharmacist, required this.symptoms});

  final PharmacistEntity pharmacist;
  final String symptoms;

  @override
  State<_ReviewView> createState() => _ReviewViewState();
}

class _ReviewViewState extends State<_ReviewView> {
  bool _shareSummary = false;

  /// Opens the health summary screen (built in the profile feature) so the
  /// patient can check what the pharmacist will see. It gets its own cubit
  /// because this screen is outside the main layout's provider.
  Future<void> _openHealthSummary() async {
    final cubit = getIt<PatientProfileCubit>()..getPatientProfile();
    try {
      await Navigator.of(
        context,
      ).pushNamed(Routes.clinicalSummaryScreen, arguments: cubit);
    } finally {
      await cubit.close();
    }
  }

  void _send() {
    if (!_shareSummary) return;
    context.read<CreateConsultationCubit>().submit(
      pharmacistProfileId: widget.pharmacist.id,
      symptoms: widget.symptoms,
      clinicalSummaryConsentGranted: _shareSummary,
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return BlocListener<CreateConsultationCubit, CreateConsultationState>(
      listener: (context, state) {
        final messenger = ScaffoldMessenger.of(context);
        switch (state) {
          case CreateConsultationSuccess(:final consultation):
            messenger
              ..hideCurrentSnackBar()
              ..showSnackBar(SnackBar(content: Text(s.requestSentMessage)));
            Navigator.of(context).pushAndRemoveUntil(
              MaterialPageRoute<void>(
                builder: (_) =>
                    ConsultationStatusScreen(consultationId: consultation.id),
              ),
              (route) => route.isFirst,
            );
          case CreateConsultationFailure(:final message):
            messenger
              ..hideCurrentSnackBar()
              ..showSnackBar(SnackBar(content: Text(message)));
          default:
            break;
        }
      },
      child: Scaffold(
        appBar: AppBar(title: Text(s.requestConsultationButton)),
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
                      const RequestStepHeader(current: 2, total: 2),
                      SizedBox(height: AppDimensions.spacing24.h),
                      Text(
                        s.reviewRequestTitle,
                        style: AppTextStyles.heading20InkExtraBold,
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      Text(
                        s.yourRequestTitle,
                        style: AppTextStyles.label15InkBold,
                      ),
                      SizedBox(height: AppDimensions.spacing8.h),
                      RequestPharmacistSummary(
                        pharmacist: widget.pharmacist,
                        showFee: false,
                      ),
                      SizedBox(height: AppDimensions.spacing8.h),
                      _SymptomsCard(
                        symptoms: widget.symptoms,
                        pharmacist: widget.pharmacist,
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      _ConsentTile(
                        value: _shareSummary,
                        onChanged: (v) => setState(() => _shareSummary = v),
                      ),
                      SizedBox(height: AppDimensions.spacing8.h),
                      _HealthSummaryLink(onTap: _openHealthSummary),
                      SizedBox(height: AppDimensions.spacing8.h),
                      Text(
                        s.consentRequiredNote,
                        style: AppTextStyles.caption12MutedRegular,
                      ),
                      SizedBox(height: AppDimensions.spacing16.h),
                      const _NoticeBox(),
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
                child:
                    BlocBuilder<
                      CreateConsultationCubit,
                      CreateConsultationState
                    >(
                      builder: (context, state) {
                        return AppPrimaryButton(
                          text: s.sendRequestButton,
                          prefixIcon: Icons.send_rounded,
                          isLoading: state is CreateConsultationLoading,
                          onPressed: _shareSummary ? _send : null,
                        );
                      },
                    ),
              ),
              TextButton(
                onPressed: () => Navigator.of(context).pop(),
                child: Text(
                  s.backButton,
                  style: AppTextStyles.label14MutedRegular,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// A link to the patient's health summary (what the pharmacist will see).
class _HealthSummaryLink extends StatelessWidget {
  const _HealthSummaryLink({required this.onTap});

  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Material(
      color: AppColors.primaryTint,
      borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        child: Padding(
          padding: EdgeInsets.all(AppDimensions.spacing12.w),
          child: Row(
            children: [
              const Icon(
                Icons.health_and_safety_outlined,
                color: AppColors.primary,
              ),
              SizedBox(width: AppDimensions.spacing8.w),
              Expanded(
                child: Text(
                  s.viewHealthSummaryLink,
                  style: AppTextStyles.label14InkSemiBold.copyWith(
                    color: AppColors.primary,
                  ),
                ),
              ),
              const Icon(Icons.chevron_right_rounded, color: AppColors.primary),
            ],
          ),
        ),
      ),
    );
  }
}

class _SymptomsCard extends StatelessWidget {
  const _SymptomsCard({required this.symptoms, required this.pharmacist});

  final String symptoms;
  final PharmacistEntity pharmacist;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Container(
      width: double.infinity,
      padding: EdgeInsets.all(AppDimensions.spacing12.w),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
        border: Border.all(color: AppColors.line),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  s.symptomsSectionLabel,
                  style: AppTextStyles.label14MutedRegular,
                ),
              ),
              GestureDetector(
                onTap: () => Navigator.of(context).pop(),
                child: Text(
                  s.editAction,
                  style: AppTextStyles.label14PrimaryBold,
                ),
              ),
            ],
          ),
          SizedBox(height: AppDimensions.spacing8.h),
          Text(symptoms, style: AppTextStyles.body16InkRegular),
          SizedBox(height: AppDimensions.spacing12.h),
          const Divider(height: 1, color: AppColors.line),
          SizedBox(height: AppDimensions.spacing12.h),
          _InfoRow(label: s.durationLabel, value: s.duration24Hours),
          SizedBox(height: AppDimensions.spacing8.h),
          _InfoRow(
            label: s.consultationFeeLabel,
            value: '${formatFee(pharmacist.consultationFee)} ${s.currencyEgp}',
          ),
        ],
      ),
    );
  }
}

class _InfoRow extends StatelessWidget {
  const _InfoRow({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(child: Text(label, style: AppTextStyles.body14MutedRegular)),
        Text(value, style: AppTextStyles.label14InkSemiBold),
      ],
    );
  }
}

class _ConsentTile extends StatelessWidget {
  const _ConsentTile({required this.value, required this.onChanged});

  final bool value;
  final ValueChanged<bool> onChanged;

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return InkWell(
      borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      onTap: () => onChanged(!value),
      child: Container(
        padding: EdgeInsets.all(AppDimensions.spacing12.w),
        decoration: BoxDecoration(
          color: AppColors.surface,
          borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
          border: Border.all(
            color: value ? AppColors.primary : AppColors.line,
            width: value ? 1.5 : 1,
          ),
        ),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Checkbox(value: value, onChanged: (v) => onChanged(v ?? false)),
            SizedBox(width: AppDimensions.spacing4.w),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    s.consentCheckboxTitle,
                    style: AppTextStyles.label15InkBold,
                  ),
                  SizedBox(height: AppDimensions.spacing4.h),
                  Text(
                    s.consentCheckboxBody,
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

class _NoticeBox extends StatelessWidget {
  const _NoticeBox();

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return Container(
      width: double.infinity,
      padding: EdgeInsets.all(AppDimensions.spacing12.w),
      decoration: BoxDecoration(
        color: AppColors.noticeBg,
        borderRadius: BorderRadius.circular(AppDimensions.cardRadius.r),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(Icons.credit_card_outlined, size: 18.sp, color: AppColors.muted),
          SizedBox(width: AppDimensions.spacing8.w),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.noPaymentNowTitle, style: AppTextStyles.label15InkBold),
                SizedBox(height: AppDimensions.spacing4.h),
                Text(
                  s.noPaymentNowBody,
                  style: AppTextStyles.caption12MutedRegular,
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
