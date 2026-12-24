import '../../../core/format/money.dart';
import '../../provider/domain/provider_activation.dart';

/// `StatutLivraison` (state machine, section 6).
enum DeliveryStatus {
  awaitingCourier('EnAttenteLivreur'),
  claimed('PriseEnCharge'),
  pickedUp('Ramassee'),
  delivered('Livree'),
  confirmed('Confirmee'),
  expired('Expiree'),
  cancelled('Annulee'),
  unknown('');

  const DeliveryStatus(this.wire);
  final String wire;

  static DeliveryStatus parse(Object? v) => values.firstWhere((s) => s.wire == v && s != unknown, orElse: () => unknown);

  /// The courier has the article or is on the way to take it.
  bool get underWay => this == claimed || this == pickedUp || this == delivered;
  /// The courier may share a position (D90).
  bool get trackable => this == claimed || this == pickedUp;
  bool get isFinal => this == confirmed || this == expired || this == cancelled;
}

/// Schema `delivery` (EP-097 to EP-103, EP-128; D78). A courier sees the
/// drop-off address only once they took the delivery; nobody sees a phone number.
class Delivery {
  const Delivery({
    required this.id,
    required this.prestationId,
    required this.reference,
    required this.title,
    required this.status,
    required this.role,
    required this.pickupPoint,
    required this.fee,
    required this.expiresAt,
    required this.version,
    this.pickupLocation,
    this.dropoffPoint,
    this.dropoffLocation,
    this.courierName,
    this.sellerName,
    this.codeAttemptsLeft,
    this.claimedAt,
    this.pickedUpAt,
    this.deliveredAt,
    this.confirmedAt,
  });

  final String id;
  final String prestationId;
  final String reference;
  final String title;
  final DeliveryStatus status;

  /// `client`, `provider` or `courier`.
  final String role;
  final String pickupPoint;
  final String? pickupLocation;
  final String? dropoffPoint;
  final String? dropoffLocation;
  final Money fee;
  final DateTime expiresAt;
  final String? courierName;
  final String? sellerName;

  /// For the courier who holds it: tries left on the handover code.
  final int? codeAttemptsLeft;
  final DateTime? claimedAt;
  final DateTime? pickedUpAt;
  final DateTime? deliveredAt;
  final DateTime? confirmedAt;
  final int version;

  bool get isCourier => role == 'courier';
  bool get isClient => role == 'client';
  bool get isProvider => role == 'provider';

  String get pickupLabel => [pickupPoint, if (pickupLocation != null) pickupLocation!].where((s) => s.isNotEmpty).join(', ');
  String? get dropoffLabel {
    final parts = [if (dropoffPoint != null) dropoffPoint!, if (dropoffLocation != null) dropoffLocation!].where((s) => s.isNotEmpty);
    return parts.isEmpty ? null : parts.join(', ');
  }

  factory Delivery.fromJson(Map<String, dynamic> j) => Delivery(
        id: j['id'] as String,
        prestationId: j['prestationId'] as String,
        reference: (j['prestationReference'] as String?) ?? '',
        title: (j['title'] as String?) ?? '',
        status: DeliveryStatus.parse(j['status']),
        role: (j['role'] as String?) ?? 'courier',
        pickupPoint: (j['pickupPoint'] as String?) ?? '',
        pickupLocation: j['pickupLocation'] as String?,
        dropoffPoint: j['dropoffPoint'] as String?,
        dropoffLocation: j['dropoffLocation'] as String?,
        fee: Money.tryParse(j['fee']) ?? const Money(amount: 0, currency: 'XAF'),
        expiresAt: _date(j['expiresAt']) ?? DateTime.now().toUtc(),
        courierName: j['courierName'] as String?,
        sellerName: j['sellerName'] as String?,
        codeAttemptsLeft: (j['codeAttemptsLeft'] as num?)?.toInt(),
        claimedAt: _date(j['claimedAt']),
        pickedUpAt: _date(j['pickedUpAt']),
        deliveredAt: _date(j['deliveredAt']),
        confirmedAt: _date(j['confirmedAt']),
        version: (j['version'] as num?)?.toInt() ?? 0,
      );

  static Delivery? tryParse(Object? json) => json is Map<String, dynamic> ? Delivery.fromJson(json) : null;
}

/// Body of EP-124 `POST /users/me/courier` (D60, D61).
class CourierActivation {
  const CourierActivation({required this.locationId, required this.coverageMode, this.radiusKm});
  final String locationId;
  final CoverageMode coverageMode;
  final int? radiusKm;

  Map<String, Object?> toJson() => {
        'locationId': locationId,
        'coverageMode': coverageMode.wire,
        if (radiusKm != null) 'radiusKm': radiusKm,
      };
}

DateTime? _date(Object? v) => v is String ? DateTime.tryParse(v) : null;
