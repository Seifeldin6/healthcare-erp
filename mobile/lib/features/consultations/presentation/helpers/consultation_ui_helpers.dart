import 'package:flutter/material.dart';
import 'package:healthcare_app/core/theme/app_colors.dart';
import 'package:healthcare_app/features/consultations/domain/entities/consultation_entity.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Text and colors of the status pill.
class ConsultationStatusStyle {
  final String label;
  final Color foreground;
  final Color background;

  const ConsultationStatusStyle(this.label, this.foreground, this.background);
}

ConsultationStatusStyle consultationStatusStyle(S s, String status) {
  switch (status) {
    case ConsultationStatuses.pending:
      return ConsultationStatusStyle(
        s.statusLabelPending,
        AppColors.warmInk,
        AppColors.warmTint,
      );
    case ConsultationStatuses.acceptedAwaitingPayment:
      return ConsultationStatusStyle(
        s.statusLabelAccepted,
        AppColors.primary,
        AppColors.primaryTint,
      );
    case ConsultationStatuses.activeChat:
    case ConsultationStatuses.inVideoCall:
      return ConsultationStatusStyle(
        s.statusLabelActive,
        AppColors.success,
        AppColors.primaryTint,
      );
    case ConsultationStatuses.completed:
      return ConsultationStatusStyle(
        s.statusLabelCompleted,
        AppColors.muted,
        AppColors.skeletonBg,
      );
    case ConsultationStatuses.rejected:
      return ConsultationStatusStyle(
        s.statusLabelRejected,
        AppColors.error,
        AppColors.errorTint,
      );
    case ConsultationStatuses.expired:
    default:
      return ConsultationStatusStyle(
        s.statusLabelExpired,
        AppColors.muted,
        AppColors.skeletonBg,
      );
  }
}
