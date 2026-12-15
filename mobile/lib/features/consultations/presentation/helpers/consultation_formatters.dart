import 'package:healthcare_app/generated/l10n.dart';
import 'package:intl/intl.dart';

abstract final class ConsultationFormatters {
  static String date(S s, String languageCode, DateTime date) {
    DateFormat.useNativeDigitsByDefaultFor('ar', false);

    final local = date.toLocal();
    final now = DateTime.now();
    final isToday =
        local.year == now.year &&
        local.month == now.month &&
        local.day == now.day;

    return isToday
        ? s.consultationTodayAt(DateFormat.jm(languageCode).format(local))
        : DateFormat('d MMM y', languageCode).format(local);
  }

  static String dateTime(String languageCode, DateTime date) {
    DateFormat.useNativeDigitsByDefaultFor('ar', false);
    final local = date.toLocal();
    final dayPart = DateFormat('d MMM y', languageCode).format(local);
    final timePart = DateFormat.jm(languageCode).format(local);
    final separator = languageCode == 'ar' ? '، ' : ', ';
    return '$dayPart$separator$timePart';
  }

  static String time(String languageCode, DateTime date) {
    DateFormat.useNativeDigitsByDefaultFor('ar', false);
    return DateFormat.jm(languageCode).format(date.toLocal());
  }

  static String price(S s, double amount) {
    final number = NumberFormat('#,##0.##', 'en').format(amount);
    return '$number ${s.pharmacistMockupCurrency}';
  }

  static String reference(String id) {
    final trimmed = id.trim();
    if (trimmed.toUpperCase().startsWith('CN-')) return trimmed.toUpperCase();
    final compact = trimmed.replaceAll('-', '').toUpperCase();
    final shortCode = compact.length > 5
        ? compact.substring(compact.length - 5)
        : compact;
    return 'CN-$shortCode';
  }
}