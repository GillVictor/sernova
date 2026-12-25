import '../../catalog/domain/enums.dart';
import '../../catalog/domain/offer_models.dart';
import 'provider_activation.dart';

enum ProviderStatus {
  draft,
  active,
  suspended,
  unknown;

  static ProviderStatus parse(Object? v) => switch (v) {
        'Brouillon' => ProviderStatus.draft,
        'Actif' => ProviderStatus.active,
        'Suspendu' => ProviderStatus.suspended,
        _ => ProviderStatus.unknown,
      };
}

enum VerificationType {
  phone,
  identity,
  activity,
  other,
  unknown;

  static VerificationType parse(Object? v) => switch (v) {
        'Telephone' => VerificationType.phone,
        'Identite' => VerificationType.identity,
        'Activite' => VerificationType.activity,
        'Autre' => VerificationType.other,
        _ => VerificationType.unknown,
      };

  /// Value sent to EP-017; null for types the app does not send.
  String? get wire => switch (this) {
        VerificationType.identity => 'Identite',
        VerificationType.activity => 'Activite',
        VerificationType.other => 'Autre',
        _ => null,
      };
}

/// `EtatValidation` of a verification request.
enum ValidationState {
  pending,
  validated,
  rejected,
  unknown;

  static ValidationState parse(Object? v) => switch (v) {
        'EnAttente' => ValidationState.pending,
        'Validee' => ValidationState.validated,
        'Rejetee' => ValidationState.rejected,
        _ => ValidationState.unknown,
      };
}

/// A domain of activity of the provider (a category): `{id, name}` (OP-59).
class CategoryRef {
  const CategoryRef({required this.id, required this.name});

  final String id;
  final String name;

  factory CategoryRef.fromJson(Map<String, dynamic> j) => CategoryRef(id: j['id'] as String, name: (j['name'] as String?) ?? '');
}

/// EP-014 `providerProfile` (complete, own profile). Field names are
/// assumptions (OP-25) until the schema is fixed at S1-T8.
class ProviderProfile {
  const ProviderProfile({
    required this.businessName,
    required this.level,
    required this.status,
    this.description = '',
    this.portfolioUrl,
    this.videoUrl,
    this.workLocation,
    this.coverageMode = CoverageMode.city,
    this.radiusKm,
    this.completionRate,
    this.rating,
    this.reviewCount = 0,
    this.services = const [],
    this.mobileMoneyOperator,
    this.mobileMoneyNumber,
  });

  final String businessName;
  final String description;
  final VerificationLevel level;
  final ProviderStatus status;
  final String? portfolioUrl;
  final String? videoUrl;
  final LocationSuggestion? workLocation;

  /// How far the provider works around [workLocation] (D05): it decides which
  /// searches and requests reach them, for all their offers.
  final CoverageMode coverageMode;

  /// Only in the [CoverageMode.radius] mode.
  final int? radiusKm;

  /// Percentage 0..100 (OP-24 on its meaning).
  final double? completionRate;
  final double? rating;
  final int reviewCount;

  /// Services offered (categories), 1 to 3 once the profile is complete (EP-016).
  final List<CategoryRef> services;

  /// Where clients pay by Mobile Money (D53): one of the operators of the
  /// country, and the number (+242..., +237...). Shown to a client only while they owe a payment.
  final String? mobileMoneyOperator;
  final String? mobileMoneyNumber;

  ProviderProfile withServices(List<CategoryRef> services) => ProviderProfile(
        businessName: businessName,
        description: description,
        level: level,
        status: status,
        portfolioUrl: portfolioUrl,
        videoUrl: videoUrl,
        workLocation: workLocation,
        coverageMode: coverageMode,
        radiusKm: radiusKm,
        completionRate: completionRate,
        rating: rating,
        reviewCount: reviewCount,
        services: services,
        mobileMoneyOperator: mobileMoneyOperator,
        mobileMoneyNumber: mobileMoneyNumber,
      );

  factory ProviderProfile.fromJson(Map<String, dynamic> j) {
    final wl = j['workLocation'];
    return ProviderProfile(
      businessName: (j['businessName'] as String?) ?? '',
      description: (j['description'] as String?) ?? '',
      level: VerificationLevel.parse(j['level']),
      status: ProviderStatus.parse(j['status']),
      portfolioUrl: j['portfolioUrl'] as String?,
      videoUrl: j['videoUrl'] as String?,
      workLocation: wl is Map<String, dynamic> ? LocationSuggestion.fromJson(wl) : null,
      coverageMode: CoverageMode.parse(j['coverageMode']),
      radiusKm: (j['radiusKm'] as num?)?.toInt(),
      completionRate: (j['completionRate'] as num?)?.toDouble(),
      rating: (j['rating'] as num?)?.toDouble(),
      reviewCount: (j['reviewCount'] as num?)?.toInt() ?? 0,
      services: [
        for (final d in (j['services'] as List? ?? const []))
          if (d is Map<String, dynamic>) CategoryRef.fromJson(d),
      ],
      mobileMoneyOperator: j['mobileMoneyOperator'] as String?,
      mobileMoneyNumber: j['mobileMoneyNumber'] as String?,
    );
  }
}

/// EP-018 `verification` (assumed `{id, type, status, rejectionReason?}`).
class VerificationRecord {
  const VerificationRecord({
    required this.id,
    required this.type,
    required this.state,
    this.rejectionReason,
  });

  final String id;
  final VerificationType type;
  final ValidationState state;
  final String? rejectionReason;

  factory VerificationRecord.fromJson(Map<String, dynamic> j) => VerificationRecord(
        id: j['id'] as String,
        type: VerificationType.parse(j['type']),
        state: ValidationState.parse(j['status']),
        rejectionReason: j['rejectionReason'] as String?,
      );
}

/// Fields of EP-015 that changed. Keys are contract names; a cleared optional
/// field is sent as `null` (assumption OP-25).
class ProfileChanges {
  const ProfileChanges(this.values);
  final Map<String, Object?> values;
  bool get isEmpty => values.isEmpty;
}

/// What the form currently holds.
class ProfileDraft {
  const ProfileDraft({
    required this.businessName,
    required this.description,
    required this.portfolioUrl,
    required this.videoUrl,
    required this.workLocation,
    this.coverageMode,
    this.radiusKm = '',
    this.mobileMoneyOperator,
    this.mobileMoneyNumber = '',
  });

  final String businessName;
  final String description;
  final String portfolioUrl;
  final String videoUrl;
  final LocationSuggestion? workLocation;

  /// Null: unchanged (kept as saved).
  final CoverageMode? coverageMode;
  final String radiusKm;
  final String? mobileMoneyOperator;
  final String mobileMoneyNumber;
}

/// "+242 06 123 45 41" -> "+242061234541"; null when it is not an
/// international number.
String? normalizeMobileNumber(String input) {
  final compact = input.replaceAll(RegExp(r'[\s.\-]'), '');
  return RegExp(r'^\+[1-9][0-9]{6,14}$').hasMatch(compact) ? compact : null;
}

/// Limits from the data dictionary (ProfilPrestataire).
class ProfileLimits {
  ProfileLimits._();
  static const businessName = 80;
  static const description = 1000;
  static const url = 300;
}

/// Only http(s) links with a host are accepted (no javascript:, file:, etc.).
bool isHttpUrl(String v) {
  final u = Uri.tryParse(v);
  return u != null && (u.scheme == 'https' || u.scheme == 'http') && u.host.isNotEmpty;
}

/// Local validation mirroring the server rules. Returns field -> key under
/// `provider.profile.validation`. The server stays the authority.
Map<String, String> validateProfileDraft(ProfileDraft d) {
  final errors = <String, String>{};
  final name = d.businessName.trim();
  if (name.isEmpty) {
    errors['businessName'] = 'required';
  } else if (name.length > ProfileLimits.businessName) {
    errors['businessName'] = 'tooLong';
  }
  if (d.description.trim().length > ProfileLimits.description) {
    errors['description'] = 'tooLong';
  }
  for (final (field, value) in [('portfolioUrl', d.portfolioUrl), ('videoUrl', d.videoUrl)]) {
    final v = value.trim();
    if (v.isEmpty) continue;
    if (v.length > ProfileLimits.url) {
      errors[field] = 'tooLong';
    } else if (!isHttpUrl(v)) {
      errors[field] = 'url';
    }
  }
  // A quarter coverage starts from a quarter (D92).
  final place = d.workLocation;
  if (d.coverageMode == CoverageMode.neighborhood && place != null && place.district == null) {
    errors['workLocation'] = 'districtRequired';
  }
  if (d.coverageMode == CoverageMode.radius) {
    final r = int.tryParse(d.radiusKm.trim());
    if (r == null || r < 1 || r > 500) errors['radiusKm'] = 'radiusRange';
  }
  final number = d.mobileMoneyNumber.trim();
  if (number.isNotEmpty && normalizeMobileNumber(number) == null) {
    errors['mobileMoneyNumber'] = 'phone';
  } else if (number.isNotEmpty && d.mobileMoneyOperator == null) {
    errors['mobileMoneyOperator'] = 'required';
  } else if (number.isEmpty && d.mobileMoneyOperator != null) {
    errors['mobileMoneyNumber'] = 'required';
  }
  return errors;
}

/// Fields that differ from the saved profile. Empty optional text is sent as
/// null; the location is sent by id.
ProfileChanges diffProfile(ProviderProfile saved, ProfileDraft d) {
  String? orNull(String s) => s.trim().isEmpty ? null : s.trim();
  final m = <String, Object?>{};
  if (d.businessName.trim() != saved.businessName) m['businessName'] = d.businessName.trim();
  if (d.description.trim() != saved.description.trim()) m['description'] = orNull(d.description);
  if (orNull(d.portfolioUrl) != saved.portfolioUrl) m['portfolioUrl'] = orNull(d.portfolioUrl);
  if (orNull(d.videoUrl) != saved.videoUrl) m['videoUrl'] = orNull(d.videoUrl);
  final newLoc = d.workLocation?.id;
  if (newLoc != null && newLoc != saved.workLocation?.id) m['workLocationId'] = newLoc;
  final mode = d.coverageMode;
  if (mode != null && mode != CoverageMode.unknown) {
    final radius = mode == CoverageMode.radius ? int.tryParse(d.radiusKm.trim()) : null;
    if (mode != saved.coverageMode || (mode == CoverageMode.radius && radius != saved.radiusKm)) {
      m['coverageMode'] = mode.wire;
      if (mode == CoverageMode.radius) m['radiusKm'] = radius;
    }
  }
  final number = d.mobileMoneyNumber.trim().isEmpty ? null : normalizeMobileNumber(d.mobileMoneyNumber);
  final op = number == null ? null : d.mobileMoneyOperator;
  if (number != saved.mobileMoneyNumber || op != saved.mobileMoneyOperator) {
    m['mobileMoneyOperator'] = op;
    m['mobileMoneyNumber'] = number;
  }
  return ProfileChanges(m);
}
