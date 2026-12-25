/// A country where ServNova is open (D92): what the application must know to
/// read a phone number, offer the right Mobile Money operators and open the map.
/// The server stays the authority (`accounts.countries`); the list is short and
/// a new country also needs translated texts, so it is not fetched.
class Country {
  const Country._({
    required this.code,
    required this.name,
    required this.dialCode,
    required this.nationalNumber,
    required this.phoneExample,
    required this.operators,
    required this.mapLatitude,
    required this.mapLongitude,
  });

  /// ISO 3166-1 alpha-2.
  final String code;
  final String name;
  final String dialCode;

  /// A number typed without [dialCode], as a regular expression. The rules of
  /// two countries never accept the same number.
  final String nationalNumber;
  final String phoneExample;

  /// Mobile Money operators (`OperateurMobileMoney`).
  final List<String> operators;

  /// Centre of the main city, where the map opens before a place is chosen.
  final double mapLatitude;
  final double mapLongitude;

  /// Nine digits, the leading zero is part of the number.
  static const congo = Country._(
    code: 'CG',
    name: 'Congo',
    dialCode: '+242',
    nationalNumber: r'^0\d{8}$',
    phoneExample: '06 123 45 67',
    operators: ['MTN', 'Airtel'],
    mapLatitude: -4.2634, // Brazzaville
    mapLongitude: 15.2429,
  );

  /// Nine digits; mobile numbers start with 6.
  static const cameroon = Country._(
    code: 'CM',
    name: 'Cameroun',
    dialCode: '+237',
    nationalNumber: r'^6\d{8}$',
    phoneExample: '6 71 23 45 67',
    operators: ['MTN', 'Orange'],
    mapLatitude: 4.0511, // Douala
    mapLongitude: 9.7679,
  );

  static const all = [congo, cameroon];

  /// Falls back to Congo, the country of anchoring, for an unknown code.
  static Country of(String? code) => all.firstWhere((c) => c.code == code?.toUpperCase(), orElse: () => congo);
}
