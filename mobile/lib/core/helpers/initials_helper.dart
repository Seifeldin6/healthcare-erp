abstract final class InitialsHelper {
  static final RegExp _arabicRegex = RegExp(r'^[\u0600-\u06FF]');

  static String getInitials(String fullName) {
    final parts = fullName
        .trim()
        .split(RegExp(r'\s+'))
        .where((e) => e.isNotEmpty)
        .toList();

    if (parts.isEmpty) return '';

    final isArabicName = _arabicRegex.hasMatch(parts.first);
    if (isArabicName || parts.length == 1) {
      return parts.first[0].toUpperCase();
    }

    return '${parts[0][0]}${parts[1][0]}'.toUpperCase();
  }
}