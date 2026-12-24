import 'delivery_models.dart';

/// The interval given by the server (`intervallePositionLivreur`), kept
/// between 3 seconds and 5 minutes whatever is configured.
Duration refreshDelay(Object? seconds) => Duration(seconds: (seconds as num? ?? 10).toInt().clamp(3, 300));

class TrackedPosition {
  const TrackedPosition({required this.lat, required this.lng, required this.ageSeconds, this.accuracy});
  final double lat;
  final double lng;
  final int? accuracy;

  /// Age when the server answered: no comparison with this phone's clock.
  final int ageSeconds;

  static TrackedPosition? tryParse(Object? j) => j is Map<String, dynamic>
      ? TrackedPosition(
          lat: (j['lat'] as num).toDouble(),
          lng: (j['lng'] as num).toDouble(),
          accuracy: (j['accuracy'] as num?)?.toInt(),
          ageSeconds: (j['ageSeconds'] as num).toInt(),
        )
      : null;
}

/// The point of a locality, never an address.
class TrackedPlace {
  const TrackedPlace({required this.lat, required this.lng, this.label});
  final String? label;
  final double lat;
  final double lng;

  static TrackedPlace? tryParse(Object? j) => j is Map<String, dynamic>
      ? TrackedPlace(label: j['label'] as String?, lat: (j['lat'] as num).toDouble(), lng: (j['lng'] as num).toDouble())
      : null;
}

/// Schema `courierTracking` (EP-134).
class CourierTracking {
  const CourierTracking({
    required this.status,
    required this.visible,
    this.courierName,
    this.position,
    this.pickup,
    this.dropoff,
    this.refresh = const Duration(seconds: 10),
  });

  final DeliveryStatus status;

  /// False when the reader may no longer (or not yet) see the courier.
  final bool visible;
  final String? courierName;
  final TrackedPosition? position;
  final TrackedPlace? pickup;
  final TrackedPlace? dropoff;
  final Duration refresh;

  factory CourierTracking.fromJson(Map<String, dynamic> j) => CourierTracking(
        status: DeliveryStatus.parse(j['status']),
        visible: j['visible'] as bool? ?? false,
        courierName: j['courierName'] as String?,
        position: TrackedPosition.tryParse(j['position']),
        pickup: TrackedPlace.tryParse(j['pickup']),
        dropoff: TrackedPlace.tryParse(j['dropoff']),
        refresh: refreshDelay(j['refreshSeconds']),
      );
}
