import 'package:healthcare_app/features/pharmacists/domain/entities/pharmacist_entity.dart';
import 'package:healthcare_app/generated/l10n.dart';

/// Localized name of a specialization sent by the API.
String specializationLabel(S s, String specialization) {
  switch (specialization) {
    case PharmacistSpecializations.clinical:
      return s.specializationClinical;
    case PharmacistSpecializations.herbal:
      return s.specializationHerbal;
    default:
      return specialization;
  }
}

/// The pharmacist's name, or the specialization when the API has no name.
String pharmacistTitle(S s, PharmacistEntity pharmacist) {
  return pharmacist.fullName ??
      specializationLabel(s, pharmacist.specialization);
}

/// "150" for whole numbers, "150.50" otherwise.
String formatFee(double fee) {
  return fee == fee.roundToDouble()
      ? fee.toStringAsFixed(0)
      : fee.toStringAsFixed(2);
}

/// Up to two letters for the round avatar ("Dr. Mariam Adel" -> "MA").
String pharmacistInitials(String? name) {
  if (name == null) return '?';
  final words = name.split(RegExp(r'\s+')).where((w) => w.isNotEmpty).where((
    w,
  ) {
    final lower = w.toLowerCase().replaceAll('.', '');
    return lower != 'dr' && w != 'د' && w != 'د.';
  }).toList();
  if (words.isEmpty) return '?';
  final letters = words
      .take(2)
      .map((w) => String.fromCharCode(w.runes.first))
      .join();
  return letters.toUpperCase();
}
