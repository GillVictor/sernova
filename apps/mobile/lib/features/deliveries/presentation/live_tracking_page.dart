import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../data/delivery_repository.dart';
import '../domain/delivery_models.dart';
import '../domain/tracking_models.dart';
import 'sharing_card.dart' show positionAge;

/// The courier on a map, while they share their position (EP-134, D90). The
/// page reads the position again at the interval the server gives, only while
/// it is on the screen, and always says how old the position is.
class LiveTrackingPage extends StatefulWidget {
  const LiveTrackingPage({super.key, required this.deliveries, required this.prestationId, this.asSeller = false, this.showTiles = true});

  final DeliveryRepository deliveries;
  final String prestationId;

  /// The seller follows the courier until the pickup only.
  final bool asSeller;

  /// The OpenStreetMap background; the widget tests run without network.
  final bool showTiles;

  /// Beyond this, a position is announced as old.
  static const oldAfter = Duration(minutes: 1);

  @override
  State<LiveTrackingPage> createState() => _LiveTrackingPageState();
}

class _LiveTrackingPageState extends State<LiveTrackingPage> with WidgetsBindingObserver {
  static const _brazzaville = LatLng(-4.2634, 15.2429);

  final _map = MapController();
  final _sinceAnswer = Stopwatch();
  CourierTracking? _tracking;
  bool _offline = false;
  bool _follow = true;
  bool _mapReady = false;
  bool _reading = false;
  bool _paused = false;
  Timer? _next;
  Timer? _clock;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _clock = Timer.periodic(const Duration(seconds: 1), (_) => setState(() {})); // the age grows
    _read();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _next?.cancel();
    _clock?.cancel();
    _map.dispose();
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    // No reading in the background; a fresh one on return.
    _paused = state == AppLifecycleState.paused || state == AppLifecycleState.hidden;
    if (_paused) {
      _next?.cancel();
    } else if (state == AppLifecycleState.resumed) {
      _read();
    }
  }

  bool get _over => _tracking != null && !_tracking!.visible;

  Future<void> _read() async {
    if (_reading || _over) return;
    _reading = true;
    _next?.cancel();
    try {
      final t = await widget.deliveries.track(widget.prestationId);
      if (!mounted) return;
      final first = _tracking?.position == null;
      _sinceAnswer
        ..reset()
        ..start();
      setState(() {
        _tracking = t;
        _offline = false;
      });
      if (_over) {
        _clock?.cancel();
      } else {
        _center(first: first);
      }
    } catch (_) {
      if (mounted) setState(() => _offline = true);
    } finally {
      _reading = false;
      if (mounted && !_over && !_paused) _next = Timer(_tracking?.refresh ?? const Duration(seconds: 10), _read);
    }
  }

  /// First position: the courier and the place they go to; then the map
  /// follows, until the reader moves it.
  void _center({bool first = false}) {
    final p = _tracking?.position;
    if (!_mapReady || !_follow || p == null) return;
    final here = LatLng(p.lat, p.lng);
    final goal = _goal;
    if (first && goal != null) {
      _map.fitCamera(CameraFit.coordinates(
        coordinates: [here, LatLng(goal.lat, goal.lng)],
        padding: const EdgeInsets.fromLTRB(60, 130, 60, 200),
        maxZoom: 16,
      ));
    } else {
      _map.move(here, _map.camera.zoom);
    }
  }

  TrackedPlace? get _goal => _tracking?.status == DeliveryStatus.claimed ? _tracking?.pickup : _tracking?.dropoff;

  (String, String?, Color) get _message {
    final t = _tracking;
    String s(String key, [Map<String, Object>? params]) => Strings.t('deliveries.tracking.$key', params: params ?? const {});
    if (t == null) return (s(_offline ? 'offline' : 'loading'), null, _offline ? AppColors.warning : AppColors.ink);
    if (!t.visible) {
      if (!widget.asSeller && t.status == DeliveryStatus.delivered) return (s('arrived'), s('arrivedDetail'), AppColors.success);
      final picked = widget.asSeller && const {DeliveryStatus.pickedUp, DeliveryStatus.delivered, DeliveryStatus.confirmed}.contains(t.status);
      return (s(picked ? 'sellerEnded' : 'ended'), null, AppColors.ink);
    }
    final p = t.position;
    if (p == null) return (s('waiting'), _offline ? s('offline') : s('waitingDetail'), AppColors.ink);
    final age = Duration(seconds: p.ageSeconds) + _sinceAnswer.elapsed;
    final old = age > LiveTrackingPage.oldAfter;
    return (
      s(t.status == DeliveryStatus.claimed ? 'toPickup' : 'toClient'),
      _offline ? s('offline') : s(old ? 'old' : 'updated', {'age': positionAge(age)}),
      _offline || old ? AppColors.warning : AppColors.success,
    );
  }

  @override
  Widget build(BuildContext context) {
    final t = _tracking;
    final p = t != null && t.visible ? t.position : null;
    final (title, detail, color) = _message;
    final start = p != null
        ? LatLng(p.lat, p.lng)
        : _goal != null
            ? LatLng(_goal!.lat, _goal!.lng)
            : _brazzaville;
    return Scaffold(
      appBar: AppBar(title: Text(Strings.t('deliveries.tracking.title'))),
      body: Stack(children: [
        if (t == null)
          Center(child: _offline ? const Icon(Icons.wifi_off, size: 48, color: AppColors.subtle) : const CircularProgressIndicator())
        else
          FlutterMap(
            mapController: _map,
            options: MapOptions(
              initialCenter: start,
              initialZoom: 14,
              minZoom: 5,
              maxZoom: 18,
              onMapReady: () {
                _mapReady = true;
                _center(first: true);
              },
              onPositionChanged: (_, hasGesture) {
                if (hasGesture && _follow) setState(() => _follow = false);
              },
            ),
            children: [
              if (widget.showTiles)
                TileLayer(urlTemplate: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png', userAgentPackageName: 'cg.servnova.app'),
              MarkerLayer(markers: [
                // Only where the courier is heading: both places are often
                // the same locality, hence the same point.
                if (_goal case final goal?)
                  t.status == DeliveryStatus.claimed
                      ? _place(goal, Icons.storefront_outlined, 'pickup')
                      : _place(goal, Icons.home_outlined, 'dropoff'),
              ]),
              if (p != null) _courier(p),
              if (widget.showTiles) const SimpleAttributionWidget(source: Text('OpenStreetMap')),
            ],
          ),
        Positioned(
          top: 12,
          left: 12,
          right: 12,
          child: _Panel(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
              Text(title, key: const Key('tracking-title'), style: const TextStyle(fontWeight: FontWeight.w700, color: AppColors.ink)),
              if (detail != null) ...[
                const SizedBox(height: 2),
                Text(detail, key: const Key('tracking-detail'), style: TextStyle(color: color, fontSize: 13)),
              ],
            ]),
          ),
        ),
        if (t != null)
          Positioned(
            left: 12,
            right: 12,
            bottom: 28,
            child: Column(crossAxisAlignment: CrossAxisAlignment.end, mainAxisSize: MainAxisSize.min, children: [
              if (p != null && !_follow)
                Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: FloatingActionButton.small(
                    key: const Key('tracking-recenter'),
                    tooltip: Strings.t('deliveries.tracking.recenter'),
                    onPressed: () {
                      setState(() => _follow = true);
                      _center();
                    },
                    child: const Icon(Icons.my_location),
                  ),
                ),
              _Panel(child: _Summary(tracking: t, over: _over, asSeller: widget.asSeller)),
            ]),
          ),
      ]),
    );
  }

  Marker _place(TrackedPlace place, IconData icon, String key) => Marker(
        point: LatLng(place.lat, place.lng),
        width: 40,
        height: 40,
        child: Semantics(
          label: Strings.t('deliveries.tracking.$key', params: {'place': place.label ?? ''}),
          child: DecoratedBox(
            decoration: BoxDecoration(
              color: Colors.white,
              shape: BoxShape.circle,
              border: Border.all(color: AppColors.primary, width: 2),
            ),
            child: Icon(icon, size: 22, color: AppColors.primary),
          ),
        ),
      );

  /// The marker glides to the new position instead of jumping.
  Widget _courier(TrackedPosition p) => TweenAnimationBuilder<LatLng>(
        tween: _LatLngTween(end: LatLng(p.lat, p.lng)),
        duration: const Duration(milliseconds: 900),
        curve: Curves.easeInOut,
        builder: (context, at, _) => MarkerLayer(markers: [
          Marker(
            key: const Key('tracking-courier'),
            point: at,
            width: 52,
            height: 52,
            child: Semantics(
              label: Strings.t('deliveries.tracking.courier'),
              child: DecoratedBox(
                decoration: BoxDecoration(
                  color: AppColors.primary,
                  shape: BoxShape.circle,
                  border: Border.all(color: Colors.white, width: 3),
                  boxShadow: const [BoxShadow(color: Colors.black38, blurRadius: 6, offset: Offset(0, 2))],
                ),
                child: const Icon(Icons.delivery_dining, color: Colors.white, size: 28),
              ),
            ),
          ),
        ]),
      );
}

class _LatLngTween extends Tween<LatLng> {
  _LatLngTween({super.end});

  @override
  LatLng lerp(double t) =>
      LatLng(begin!.latitude + (end!.latitude - begin!.latitude) * t, begin!.longitude + (end!.longitude - begin!.longitude) * t);
}

class _Panel extends StatelessWidget {
  const _Panel({required this.child});
  final Widget child;

  @override
  Widget build(BuildContext context) => Material(
        elevation: 3,
        borderRadius: BorderRadius.circular(14),
        color: Colors.white,
        child: Container(width: double.infinity, padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12), child: child),
      );
}

class _Summary extends StatelessWidget {
  const _Summary({required this.tracking, required this.over, required this.asSeller});
  final CourierTracking tracking;
  final bool over;
  final bool asSeller;

  @override
  Widget build(BuildContext context) {
    final t = tracking;
    const muted = TextStyle(color: AppColors.muted, fontSize: 13);
    Widget place(IconData icon, String key, TrackedPlace p) => Padding(
          padding: const EdgeInsets.only(top: 6),
          child: Row(children: [
            Icon(icon, size: 18, color: AppColors.primary),
            const SizedBox(width: 8),
            Expanded(child: Text(Strings.t('deliveries.tracking.$key', params: {'place': p.label ?? ''}), style: const TextStyle(color: AppColors.ink))),
          ]),
        );
    return Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
      if (t.courierName != null)
        Text(t.courierName!, style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 16, color: AppColors.ink)),
      if (t.pickup != null) place(Icons.storefront_outlined, 'pickup', t.pickup!),
      if (t.dropoff != null) place(Icons.home_outlined, 'dropoff', t.dropoff!),
      const SizedBox(height: 6),
      Text(Strings.t('deliveries.tracking.zoneNote'), style: muted),
      if (over && !asSeller) ...[
        const SizedBox(height: 10),
        FilledButton(
          key: const Key('tracking-back'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(46)),
          onPressed: () => Navigator.of(context).pop(),
          child: Text(Strings.t('deliveries.tracking.back')),
        ),
      ],
    ]);
  }
}
