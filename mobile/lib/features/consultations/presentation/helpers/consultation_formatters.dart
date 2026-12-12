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

  static String price(S s, double amount) {
    final number = NumberFormat('#,##0.##', 'en').format(amount);
    return '$number ${s.pharmacistMockupCurrency}';
  }
}
