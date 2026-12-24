/// A position measured by this phone (body of EP-132, D90).
class GeoFix {
  const GeoFix({required this.lat, required this.lng, this.accuracy});
  final double lat;
  final double lng;

  /// Radius of uncertainty in metres.
  final double? accuracy;

  Map<String, Object?> toJson() => {'lat': lat, 'lng': lng, if (accuracy != null) 'accuracy': accuracy};
}

/// Whether this phone may give its position.
enum PositionAccess {
  granted,

  /// Refused this time: asking again is possible.
  denied,

  /// Refused for good: only the settings of the phone can change it.
  deniedForever,

  /// Location is switched off on the phone.
  serviceOff,
}

/// Where the position comes from. The screens depend on this interface only,
/// so the tests need no plugin; production uses `GeolocatorPositionSource` (D90).
abstract class PositionSource {
  /// Asks for the permission when needed.
  Future<PositionAccess> requestAccess();

  /// Positions while someone listens. On Android, a permanent notification
  /// with this title and text keeps it going with the screen off.
  Stream<GeoFix> watch({required Duration interval, required String notificationTitle, required String notificationText});

  /// The position now, or null when the phone cannot tell.
  Future<GeoFix?> current();
}
