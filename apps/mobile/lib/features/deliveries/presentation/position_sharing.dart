import 'dart:async';

import 'package:flutter/foundation.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/location/position_source.dart';
import '../data/delivery_repository.dart';

/// Sends the courier's position while they agree to share it (EP-132, D90).
///
/// - The courier starts and stops it, delivery by delivery.
/// - A position is sent at the interval the server gives. When the phone has
///   not moved, it is asked again: an old position is never sent as a new one.
/// - A network failure is retried at the next turn; a refusal of the server
///   (delivery arrived, cancelled, session ended) stops the sharing.
class PositionSharing extends ChangeNotifier {
  PositionSharing({required DeliveryRepository deliveries, required PositionSource source})
      : _deliveries = deliveries,
        _source = source;

  final DeliveryRepository _deliveries;
  final PositionSource _source;

  final Set<String> _ids = {};
  StreamSubscription<GeoFix>? _subscription;
  Timer? _timer;
  GeoFix? _fresh;
  Duration _interval = const Duration(seconds: 10);
  bool _sending = false;

  /// Local time of the last position accepted by the server.
  DateTime? lastSentAt;

  /// The last sending failed (network, or no position); a new try follows.
  bool interrupted = false;

  bool isSharing(String deliveryId) => _ids.contains(deliveryId);

  /// Asks for the permission, then shares. Nothing starts unless the answer is
  /// [PositionAccess.granted].
  Future<PositionAccess> start(String deliveryId) async {
    final access = await _source.requestAccess();
    if (access != PositionAccess.granted) return access;
    _ids.add(deliveryId);
    _subscription ??= _source
        .watch(
          interval: _interval,
          notificationTitle: Strings.t('deliveries.sharing.notificationTitle'),
          notificationText: Strings.t('deliveries.sharing.notificationText'),
        )
        .listen((fix) => _fresh = fix, onError: (Object _) => _set(interrupted: true));
    notifyListeners();
    unawaited(_send());
    return access;
  }

  /// Stops, and has the server erase the last position. [tellServer] is false
  /// when the server already did it (arrival).
  Future<void> stop(String deliveryId, {bool tellServer = true}) async {
    if (!_ids.remove(deliveryId)) return;
    _releaseIfIdle();
    notifyListeners();
    if (!tellServer) return;
    try {
      await _deliveries.stopSharing(deliveryId);
    } catch (_) {
      // Unreachable: the server erases the position by itself after a while.
    }
  }

  Future<void> stopAll() async {
    if (_ids.isNotEmpty) await Future.wait([for (final id in _ids.toList()) stop(id)]);
  }

  void _releaseIfIdle() {
    if (_ids.isNotEmpty) return;
    _timer?.cancel();
    _timer = null;
    unawaited(_subscription?.cancel());
    _subscription = null;
    _fresh = null;
    lastSentAt = null;
    interrupted = false;
  }

  Future<void> _send() async {
    if (_sending || _ids.isEmpty) return;
    _sending = true;
    _timer?.cancel();
    try {
      final fix = _fresh ?? await _source.current();
      _fresh = null;
      if (fix == null) {
        _set(interrupted: true);
        return;
      }
      for (final id in _ids.toList()) {
        if (!_ids.contains(id)) continue; // stopped meanwhile
        try {
          _interval = await _deliveries.sharePosition(id, fix);
          if (_ids.contains(id)) {
            lastSentAt = DateTime.now();
            _set(interrupted: false);
          } else {
            // Stopped while this position was on its way: erase it again.
            await _deliveries.stopSharing(id);
          }
        } on ApiException catch (e) {
          // A 401 is not a refusal: the renewal of the token may just have failed. The
          // end of the session stops everything (AppShell).
          if (const {403, 404, 409}.contains(e.status)) {
            await stop(id, tellServer: false);
          } else {
            _set(interrupted: true);
          }
        } catch (_) {
          _set(interrupted: true);
        }
      }
    } finally {
      _sending = false;
      if (_ids.isNotEmpty) _timer = Timer(_interval, _send);
    }
  }

  void _set({required bool interrupted}) {
    if (_ids.isEmpty) return;
    this.interrupted = interrupted;
    notifyListeners();
  }
}
