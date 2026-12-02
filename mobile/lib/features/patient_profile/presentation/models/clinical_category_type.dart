import 'package:flutter/material.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/generated/l10n.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

enum ClinicalCategoryType {
  allergies,
  chronicConditions,
  activeMedications,
  activeHerbalPrescriptions,
  majorSurgeries;

  bool get isReadOnly => this == ClinicalCategoryType.activeHerbalPrescriptions;

  String getTitle(S s) {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return s.allergiesTitle;
      case ClinicalCategoryType.chronicConditions:
        return s.chronicConditionsTitle;
      case ClinicalCategoryType.activeMedications:
        return s.activeMedicationsTitle;
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return s.activeHerbalPrescriptionsTitle;
      case ClinicalCategoryType.majorSurgeries:
        return s.majorSurgeriesTitle;
    }
  }

  String getSubtitle(S s) {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return s.allergiesSubtitle;
      case ClinicalCategoryType.chronicConditions:
        return s.chronicConditionsSubtitle;
      case ClinicalCategoryType.activeMedications:
        return s.activeMedicationsSubtitle;
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return s.activeHerbalPrescriptionsSubtitle;
      case ClinicalCategoryType.majorSurgeries:
        return s.majorSurgeriesSubtitle;
    }
  }

  String getEditButtonLabel(S s) {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return s.editAllergies;
      case ClinicalCategoryType.chronicConditions:
        return s.editChronicConditions;
      case ClinicalCategoryType.activeMedications:
        return s.editActiveMedications;
      case ClinicalCategoryType.majorSurgeries:
        return s.editMajorSurgeries;
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return '';
    }
  }

  String? get svgAsset {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return null;
      case ClinicalCategoryType.chronicConditions:
        return 'assets/clinical_category/chronic.svg';
      case ClinicalCategoryType.activeMedications:
        return 'assets/clinical_category/medications.svg';
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return 'assets/clinical_category/herbal.svg';
      case ClinicalCategoryType.majorSurgeries:
        return 'assets/clinical_category/major.svg';
    }
  }

  IconData get icon {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return LucideIcons.shieldAlert;
      case ClinicalCategoryType.chronicConditions:
        return LucideIcons.heartPulse;
      case ClinicalCategoryType.activeMedications:
        return LucideIcons.pill;
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return LucideIcons.leaf;
      case ClinicalCategoryType.majorSurgeries:
        return LucideIcons.bandage;
    }
  }

  Color get iconBgColor {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return AppColors.allergyBg;
      case ClinicalCategoryType.chronicConditions:
        return AppColors.conditionBg;
      case ClinicalCategoryType.activeMedications:
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return AppColors.primaryTint;
      case ClinicalCategoryType.majorSurgeries:
        return AppColors.warmTint;
    }
  }

  Color get iconColor {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return AppColors.allergyText;
      case ClinicalCategoryType.chronicConditions:
        return AppColors.conditionText;
      case ClinicalCategoryType.activeMedications:
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return AppColors.primary;
      case ClinicalCategoryType.majorSurgeries:
        return AppColors.warmInk;
    }
  }

  String getEditSubtitle(S s) {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return s.editAllergiesSubtitle;
      case ClinicalCategoryType.chronicConditions:
        return s.editChronicConditionsSubtitle;
      case ClinicalCategoryType.activeMedications:
        return s.editActiveMedicationsSubtitle;
      case ClinicalCategoryType.majorSurgeries:
        return s.editMajorSurgeriesSubtitle;
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return '';
    }
  }

  String getAddInputLabel(S s) {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return s.addAllergyLabel;
      case ClinicalCategoryType.chronicConditions:
        return s.addChronicConditionLabel;
      case ClinicalCategoryType.activeMedications:
        return s.addActiveMedicationLabel;
      case ClinicalCategoryType.majorSurgeries:
        return s.addMajorSurgeryLabel;
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return '';
    }
  }

  String getAddInputHint(S s) {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return s.addAllergyHint;
      case ClinicalCategoryType.chronicConditions:
        return s.addChronicConditionHint;
      case ClinicalCategoryType.activeMedications:
        return s.addActiveMedicationHint;
      case ClinicalCategoryType.majorSurgeries:
        return s.addMajorSurgeryHint;
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return '';
    }
  }

  String getYourItemsCountLabel(S s, int count) {
    switch (this) {
      case ClinicalCategoryType.allergies:
        return s.yourAllergiesCount(count);
      case ClinicalCategoryType.chronicConditions:
        return s.yourChronicConditionsCount(count);
      case ClinicalCategoryType.activeMedications:
        return s.yourActiveMedicationsCount(count);
      case ClinicalCategoryType.majorSurgeries:
        return s.yourMajorSurgeriesCount(count);
      case ClinicalCategoryType.activeHerbalPrescriptions:
        return '';
    }
  }
}