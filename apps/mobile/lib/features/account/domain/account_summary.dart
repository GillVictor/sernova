import '../../provider/domain/provider_models.dart';

/// EP-009 `{user, capacities, providerStatus}` (assumed `user.displayName`).
class AccountSummary {
  const AccountSummary(
      {required this.displayName, required this.providerStatus, this.email, this.countryCode, this.courierStatus = ProviderStatus.unknown});

  final String displayName;

  /// The user's own e-mail, when EP-009 returns it (assumed `user.email`, OP-58).
  final String? email;

  /// Country of residence (EP-009 `user.countryCode`).
  final String? countryCode;
  final ProviderStatus providerStatus;

  /// Status of the courier profile (same `StatutProfil` values), unknown when none.
  final ProviderStatus courierStatus;

  /// "JM" for "Jean M." (avatar fallback; there is no avatar route).
  String get initials {
    final parts = displayName.trim().split(RegExp(r'\s+')).where((p) => p.isNotEmpty).toList();
    if (parts.isEmpty) return '?';
    String first(String s) => String.fromCharCode(s.runes.first).toUpperCase();
    return parts.length == 1 ? first(parts[0]) : first(parts[0]) + first(parts[1]);
  }

  factory AccountSummary.fromJson(Map<String, dynamic> j) {
    final user = j['user'];
    return AccountSummary(
      displayName: (user is Map<String, dynamic> ? user['displayName'] as String? : null) ?? '',
      email: user is Map<String, dynamic> ? user['email'] as String? : null,
      countryCode: user is Map<String, dynamic> ? user['countryCode'] as String? : null,
      providerStatus: ProviderStatus.parse(j['providerStatus']),
      courierStatus: ProviderStatus.parse(j['courierStatus']),
    );
  }
}

/// Body of EP-010 `PATCH /users/me`: only the fields that changed.
class AccountChanges {
  const AccountChanges(this.values);

  final Map<String, Object?> values;
  bool get isEmpty => values.isEmpty;

  /// What differs between [current] and the form. An empty e-mail is "no
  /// change": the contract gives no way to remove one (OP-58).
  factory AccountChanges.between(
    AccountSummary current, {
    required String displayName,
    required String email,
  }) {
    final name = displayName.trim();
    final mail = email.trim();
    return AccountChanges({
      if (name != current.displayName) 'displayName': name,
      if (mail.isNotEmpty && mail != (current.email ?? '')) 'email': mail,
    });
  }
}
