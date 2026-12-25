import '../../../core/domain/country.dart';

/// Phone numbers as the API expects them: E.164 (`+` and 7 to 15 digits, no
/// leading zero after the plus sign), see data-dictionary "Utilisateur.telephone".
class PhoneNumber {
  PhoneNumber._();

  /// Removes what people type for readability (spaces, dashes, dots,
  /// parentheses). A national number of an open country gets its prefix:
  /// `06 123 45 67` is Congolese (the zero is kept in E.164 for Congo) and
  /// `6 71 23 45 67` is Cameroonian. Anything else without `+` stays as typed
  /// (and is refused by [isE164]).
  static String normalize(String raw) {
    final compact = raw.replaceAll(RegExp(r'[\s().\-]'), '');
    for (final country in Country.all) {
      if (RegExp(country.nationalNumber).hasMatch(compact)) return '${country.dialCode}$compact';
    }
    return compact;
  }

  /// True for a [normalize]d number in E.164 form.
  static bool isE164(String normalized) => RegExp(r'^\+[1-9]\d{6,14}$').hasMatch(normalized);
}
