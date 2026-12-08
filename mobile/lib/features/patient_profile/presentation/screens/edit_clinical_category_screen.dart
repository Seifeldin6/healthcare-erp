import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:healthcare_app/core/helpers/extensions.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/core/theme/app_text_styles.dart';
import 'package:healthcare_app/core/widgets/app_circle_icon_button.dart';
import 'package:healthcare_app/core/widgets/app_primary_button.dart';
import 'package:healthcare_app/core/widgets/app_snack_bar.dart';
import 'package:healthcare_app/features/auth/presentation/widgets/server_field_error_text.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_cubit.dart';
import 'package:healthcare_app/features/patient_profile/presentation/cubits/patient_profile_state.dart';
import 'package:healthcare_app/features/patient_profile/presentation/models/clinical_category_type.dart';
import 'package:healthcare_app/features/patient_profile/presentation/widgets/editable_clinical_item_tile.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

class EditClinicalCategoryArgs {
  final PatientProfileCubit cubit;
  final ClinicalCategoryType category;
  final List<String> initialItems;

  const EditClinicalCategoryArgs({
    required this.cubit,
    required this.category,
    required this.initialItems,
  });
}

class _EditableEntry {
  final String text;
  final bool isNew;

  const _EditableEntry({required this.text, this.isNew = false});
}

class EditClinicalCategoryScreen extends StatefulWidget {
  final ClinicalCategoryType category;
  final List<String> initialItems;

  const EditClinicalCategoryScreen({
    super.key,
    required this.category,
    required this.initialItems,
  });

  @override
  State<EditClinicalCategoryScreen> createState() =>
      _EditClinicalCategoryScreenState();
}

class _EditClinicalCategoryScreenState
    extends State<EditClinicalCategoryScreen> {
  late final TextEditingController _inputController;
  late final List<_EditableEntry> _entries;
  String? _serverItemsError;

  @override
  void initState() {
    super.initState();
    _inputController = TextEditingController();
    _entries = widget.initialItems
        .map((item) => _EditableEntry(text: item, isNew: false))
        .toList();
  }

  @override
  void dispose() {
    _inputController.dispose();
    super.dispose();
  }

  bool get _hasChanges {
    final currentTexts = _entries.map((e) => e.text).toList();
    return !listEquals(currentTexts, widget.initialItems);
  }

  void _addItem() {
    final value = _inputController.text.trim();
    if (value.isEmpty) return;

    final alreadyExists = _entries.any(
      (e) => e.text.toLowerCase() == value.toLowerCase(),
    );
    if (alreadyExists) {
      _inputController.clear();
      return;
    }

    setState(() {
      _serverItemsError = null;
      _entries.add(_EditableEntry(text: value, isNew: true));
      _inputController.clear();
    });
  }

  void _removeItem(int index) {
    setState(() {
      _serverItemsError = null;
      _entries.removeAt(index);
    });
  }

  Future<void> _editItem(int index) async {
    final updated = await showDialog<String>(
      context: context,
      builder: (_) => _EditItemDialog(initialText: _entries[index].text),
    );

    if (updated != null &&
        updated.isNotEmpty &&
        updated != _entries[index].text) {
      setState(() {
        _serverItemsError = null;
        _entries[index] = _EditableEntry(
          text: updated,
          isNew: _entries[index].isNew,
        );
      });
    }
  }

  void _showFieldErrors(Map<String, List<String>> fieldErrors) {
    final categoryKey = '${widget.category.name}Json'.toLowerCase();
    String? itemsError;
    final otherErrors = <String>[];

    for (final MapEntry(:key, value: messages) in fieldErrors.entries) {
      if (messages.isEmpty) continue;
      final message = messages.join('\n');
      if (key.toLowerCase() == categoryKey) {
        itemsError = message;
      } else {
        otherErrors.add(message);
      }
    }

    setState(() => _serverItemsError = itemsError);

    if (otherErrors.isNotEmpty) {
      AppSnackBar.error(context, message: otherErrors.join('\n'));
    }
  }

  Future<void> _saveChanges() async {
    setState(() => _serverItemsError = null);
    final updatedList = _entries.map((e) => e.text).toList();
    final success = await context
        .read<PatientProfileCubit>()
        .updateCategoryItems(
          category: widget.category,
          updatedItems: updatedList,
        );

    if (success && mounted) {
      AppSnackBar.success(context, message: S.of(context).changesSavedSuccess);
      context.pop();
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);
    final isRtl = Directionality.of(context) == TextDirection.rtl;

    return BlocConsumer<PatientProfileCubit, PatientProfileState>(
      listenWhen: (previous, current) =>
          current is PatientProfileSuccess && current.updateError != null,
      listener: (context, state) {
        if (state is PatientProfileSuccess && state.updateError != null) {
          final fieldErrors = state.updateFieldErrors;
          if (fieldErrors != null &&
              fieldErrors.values.any((messages) => messages.isNotEmpty)) {
            _showFieldErrors(fieldErrors);
          } else {
            AppSnackBar.error(context, message: state.updateError!);
          }
        }
      },
      builder: (context, state) {
        final isUpdating = state is PatientProfileSuccess && state.isUpdating;

        return Scaffold(
          backgroundColor: AppColors.scaffoldBackground,
          body: SafeArea(
            child: Column(
              children: [
                Expanded(
                  child: SingleChildScrollView(
                    padding: EdgeInsets.symmetric(
                      horizontal: 20.w,
                      vertical: 16.h,
                    ),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        // Top Back Button
                        AppCircleIconButton(
                          icon: isRtl
                              ? LucideIcons.chevronRight
                              : LucideIcons.chevronLeft,
                          onTap: isUpdating ? () {} : () => context.pop(),
                        ),
                        SizedBox(height: 18.h),

                        // Title & Subtitle
                        Text(
                          widget.category.getEditButtonLabel(s),
                          style: AppTextStyles.display26InkExtraBold,
                        ),
                        SizedBox(height: 4.h),
                        Text(
                          widget.category.getEditSubtitle(s),
                          style: AppTextStyles.caption14MutedRegular,
                        ),
                        SizedBox(height: 16.h),

                        // Privacy Banner
                        Container(
                          padding: EdgeInsets.symmetric(
                            horizontal: 14.w,
                            vertical: 12.h,
                          ),
                          decoration: BoxDecoration(
                            color: AppColors.privacyBannerBg,
                            borderRadius: BorderRadius.circular(16.r),
                          ),
                          child: Row(
                            children: [
                              Icon(
                                LucideIcons.lock,
                                size: 18.sp,
                                color: AppColors.body,
                              ),
                              SizedBox(width: 10.w),
                              Expanded(
                                child: Text(
                                  s.editPrivacyNotice,
                                  style: AppTextStyles.caption13BodyRegular,
                                ),
                              ),
                            ],
                          ),
                        ),
                        SizedBox(height: 20.h),

                        // Input Label (matches AppTextFormField label style)
                        Text(
                          widget.category.getAddInputLabel(s),
                          style: AppTextStyles.label14InkSemiBold,
                        ),
                        SizedBox(height: 8.h),

                        // Input Field + AppPrimaryButton
                        Row(
                          crossAxisAlignment: CrossAxisAlignment.center,
                          children: [
                            Expanded(
                              child: TextFormField(
                                controller: _inputController,
                                enabled: !isUpdating,
                                textInputAction: TextInputAction.done,
                                onFieldSubmitted: (_) => _addItem(),
                                style: AppTextStyles.body16InkRegular,
                                decoration: InputDecoration(
                                  hintText: widget.category.getAddInputHint(s),
                                  hintStyle: AppTextStyles.label14MutedRegular,
                                ),
                              ),
                            ),
                            SizedBox(width: 10.w),
                            SizedBox(
                              width: isRtl ? 120.w : 104.w,
                              child: AppPrimaryButton(
                                text: s.addAction,
                                prefixIcon: LucideIcons.plus,
                                iconSize: 18.sp,
                                backgroundColor: AppColors.primaryTint,
                                textStyle: AppTextStyles.body15PrimaryBold,
                                onPressed: isUpdating ? null : _addItem,
                              ),
                            ),
                          ],
                        ),
                        if (_serverItemsError != null)
                          ServerFieldErrorText(
                            errorMessage: _serverItemsError!,
                          ),
                        SizedBox(height: 6.h),

                        // Input Helper Note
                        Text(
                          s.editInputHelper,
                          style: AppTextStyles.caption12MutedRegular,
                        ),
                        SizedBox(height: 22.h),

                        // List Section Header
                        Text(
                          widget.category.getYourItemsCountLabel(
                            s,
                            _entries.length,
                          ),
                          style: AppTextStyles.heading18InkBold,
                        ),
                        SizedBox(height: 12.h),

                        // Editable Items List
                        ListView.separated(
                          shrinkWrap: true,
                          physics: const NeverScrollableScrollPhysics(),
                          padding: EdgeInsets.zero,
                          itemCount: _entries.length,
                          separatorBuilder: (_, _) => SizedBox(height: 10.h),
                          itemBuilder: (context, index) {
                            final entry = _entries[index];
                            return EditableClinicalItemTile(
                              text: entry.text,
                              isNew: entry.isNew,
                              onEdit: () => _editItem(index),
                              onDelete: () => _removeItem(index),
                            );
                          },
                        ),
                      ],
                    ),
                  ),
                ),

                // Bottom Action Buttons: Cancel + Save changes
                Padding(
                  padding: EdgeInsets.fromLTRB(20.w, 10.h, 20.w, 20.h),
                  child: Row(
                    children: [
                      SizedBox(
                        width: 112.w,
                        child: AppPrimaryButton(
                          text: s.cancelAction,
                          backgroundColor: AppColors.surface,
                          borderSide: const BorderSide(color: AppColors.line),
                          textStyle: AppTextStyles.body15InkSemiBold,
                          onPressed: isUpdating ? null : () => context.pop(),
                        ),
                      ),
                      SizedBox(width: 12.w),
                      Expanded(
                        child: AppPrimaryButton(
                          text: s.saveChangesAction,
                          prefixIcon: LucideIcons.check,
                          iconSize: 18.sp,
                          isLoading: isUpdating,
                          textStyle: AppTextStyles.body16WhiteSemiBold,
                          onPressed: (_hasChanges && !isUpdating)
                              ? _saveChanges
                              : null,
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        );
      },
    );
  }
}

class _EditItemDialog extends StatefulWidget {
  final String initialText;

  const _EditItemDialog({required this.initialText});

  @override
  State<_EditItemDialog> createState() => _EditItemDialogState();
}

class _EditItemDialogState extends State<_EditItemDialog> {
  late final TextEditingController _controller;

  @override
  void initState() {
    super.initState();
    _controller = TextEditingController(text: widget.initialText);
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = S.of(context);

    return AlertDialog(
      backgroundColor: AppColors.surface,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20.r)),
      title: Text(s.editItemDialogTitle, style: AppTextStyles.heading18InkBold),
      content: TextFormField(
        controller: _controller,
        autofocus: true,
        style: AppTextStyles.body16InkRegular,
        onFieldSubmitted: (val) => Navigator.of(context).pop(val.trim()),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: Text(s.cancelAction, style: AppTextStyles.label14MutedRegular),
        ),
        TextButton(
          onPressed: () => Navigator.of(context).pop(_controller.text.trim()),
          child: Text(s.updateAction, style: AppTextStyles.label14PrimaryBold),
        ),
      ],
    );
  }
}
