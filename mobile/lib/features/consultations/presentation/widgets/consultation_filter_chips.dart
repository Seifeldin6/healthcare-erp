import 'package:flutter/material.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/features/consultations/presentation/cubits/consultations_state.dart';
import 'package:healthcare_app/generated/l10n.dart';

class ConsultationFilterChips extends StatelessWidget {
  final ConsultationFilter selected;
  final ValueChanged<ConsultationFilter> onSelected;

  const ConsultationFilterChips({
    super.key,
    required this.selected,
    required this.onSelected,
  });

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final labels = {
      ConsultationFilter.all: s.pharmacistMockupFilterAll,
      ConsultationFilter.active: s.consultationsFilterActive,
      ConsultationFilter.pending: s.consultationStatusPending,
      ConsultationFilter.completed: s.consultationsFilterCompleted,
    };

    return SingleChildScrollView(
      scrollDirection: Axis.horizontal,
      padding: EdgeInsetsDirectional.symmetric(horizontal: 20.w),
      child: Row(
        children: [
          for (final MapEntry(key: filter, value: label) in labels.entries)
            Padding(
              padding: EdgeInsetsDirectional.only(end: 8.w),
              child: ChoiceChip(
                label: Text(label),
                selected: filter == selected,
                onSelected: (_) => onSelected(filter),
                showCheckmark: false,
                shape: const StadiumBorder(),
                backgroundColor: AppColors.surface,
                selectedColor: AppColors.primary,
                side: BorderSide(
                  color: filter == selected
                      ? AppColors.primary
                      : AppColors.line,
                ),
                labelStyle: filter == selected
                    ? AppTextStyles.label14WhiteBold
                    : AppTextStyles.label14InkBold,
              ),
            ),
        ],
      ),
    );
  }
}
