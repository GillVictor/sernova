/// Phone numbers as the API expects them: E.164 (`+` and 7 to 15 digits, no
/// leading zero after the plus sign), see data-dictionary "Utilisateur.telephone".
class PhoneNumber {
  PhoneNumber._();

  /// Removes what people type for readability (spaces, dashes, dots,
  /// parentheses). A Congolese national number (9 digits starting with 0,
  /// e.g. `06 123 45 67`) gets the +242 prefix, the zero kept as in E.164 for
  /// Congo. Anything else without `+` stays as typed (and is refused by [isE164]).
  static String normalize(String raw) {
    final compact = raw.replaceAll(RegExp(r'[\s().\-]'), '');
    return _congoNational.hasMatch(compact) ? '$congoDialCode$compact' : compact;
  }

  static const congoDialCode = '+242';
  static final _congoNational = RegExp(r'^0\d{8}$');

  /// True for a [normalize]d number in E.164 form.
  static bool isE164(String normalized) => RegExp(r'^\+[1-9]\d{6,14}$').hasMatch(normalized);
}
