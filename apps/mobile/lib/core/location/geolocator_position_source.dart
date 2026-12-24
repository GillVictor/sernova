import 'package:flutter/foundation.dart';
import 'package:geolocator/geolocator.dart';

import 'position_source.dart';

/// The phone's (or the browser's) position, through `geolocator` (D90). The
/// only file that imports the plugin.
class GeolocatorPositionSource implements PositionSource {
  const GeolocatorPositionSource();

  static const _timeLimit = Duration(seconds: 8);

  @override
  Future<PositionAccess> requestAccess() async {
    if (!await Geolocator.isLocationServiceEnabled()) return PositionAccess.serviceOff;
    var p = await Geolocator.checkPermission();
    if (p == LocationPermission.denied || p == LocationPermission.unableToDetermine) p = await Geolocator.requestPermission();
    return switch (p) {
      LocationPermission.always || LocationPermission.whileInUse => PositionAccess.granted,
      LocationPermission.deniedForever => PositionAccess.deniedForever,
      _ => PositionAccess.denied,
    };
  }

  @override
  Stream<GeoFix> watch({required Duration interval, required String notificationTitle, required String notificationText}) {
    final settings = !kIsWeb && defaultTargetPlatform == TargetPlatform.android
        ? AndroidSettings(
            accuracy: LocationAccuracy.high,
            intervalDuration: interval,
            foregroundNotificationConfig: ForegroundNotificationConfig(
              notificationTitle: notificationTitle,
              notificationText: notificationText,
              notificationChannelName: notificationTitle,
              enableWakeLock: true,
              setOngoing: true,
            ),
          )
        : const LocationSettings(accuracy: LocationAccuracy.high);
    return Geolocator.getPositionStream(locationSettings: settings).map(_fix);
  }

  @override
  Future<GeoFix?> current() async {
    try {
      return _fix(await Geolocator.getCurrentPosition(
          locationSettings: const LocationSettings(accuracy: LocationAccuracy.high, timeLimit: _timeLimit)));
    } catch (_) {
      return null;
    }
  }

  static GeoFix _fix(Position p) => GeoFix(lat: p.latitude, lng: p.longitude, accuracy: p.accuracy);
}
