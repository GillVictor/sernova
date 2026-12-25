import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';

import '../../../core/domain/country.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../data/catalog_repository.dart';
import '../domain/map_pin.dart';
import '../domain/offer_models.dart';
import 'catalog_format.dart';

/// Map of the providers (F19, EP-036). Each marker is a provider with at least one offer « valable »,
/// at the point of its declared locality (quartier or city): never an address (D80). Moving the map
/// loads the markers of the visible area.
class ProviderMapPage extends StatefulWidget {
  const ProviderMapPage({
    super.key,
    required this.repository,
    this.category,
    this.place,
    this.countryCode = 'CG',
    this.onOpenProvider,
    this.showTiles = true,
    this.debounce = const Duration(milliseconds: 350),
  });

  final CatalogRepository repository;

  /// Category chosen in the search, kept on the map.
  final CategoryNode? category;

  /// Place chosen in the search: the map opens on it (D92).
  final LocationSuggestion? place;

  /// Without a place, the map opens on the main city of this country.
  final String countryCode;
  final void Function(ProviderSummary provider)? onOpenProvider;

  /// The OpenStreetMap background; the widget tests run without network.
  final bool showTiles;
  final Duration debounce;

  static const cityZoom = 12.0;
  static const quarterZoom = 14.0;

  LatLng get initialCenter {
    if (place case LocationSuggestion(:final latitude?, :final longitude?)) return LatLng(latitude, longitude);
    final country = Country.of(countryCode);
    return LatLng(country.mapLatitude, country.mapLongitude);
  }

  double get initialZoom => place?.district == null ? cityZoom : quarterZoom;

  @override
  State<ProviderMapPage> createState() => _ProviderMapPageState();
}

enum _MapLoad { loading, ready, error }

class _ProviderMapPageState extends State<ProviderMapPage> {
  final _map = MapController();
  Timer? _timer;
  List<MapPin> _pins = const [];
  MapPin? _selected;
  _MapLoad _load = _MapLoad.loading;
  int _request = 0;

  @override
  void dispose() {
    _timer?.cancel();
    _map.dispose();
    super.dispose();
  }

  MapBounds _bounds() {
    final b = _map.camera.visibleBounds;
    return MapBounds(south: b.south, west: b.west, north: b.north, east: b.east);
  }

  void _schedule() {
    _timer?.cancel();
    _timer = Timer(widget.debounce, _fetch);
  }

  Future<void> _fetch() async {
    final ticket = ++_request;
    setState(() => _load = _MapLoad.loading);
    try {
      final pins = await widget.repository.fetchMapPins(_bounds(), categoryId: widget.category?.id);
      if (!mounted || ticket != _request) return;
      setState(() {
        _pins = pins;
        _load = _MapLoad.ready;
        if (_selected != null && !pins.any((p) => p.provider.id == _selected!.provider.id)) _selected = null;
      });
    } catch (_) {
      if (!mounted || ticket != _request) return;
      setState(() => _load = _MapLoad.error);
    }
  }

  @override
  Widget build(BuildContext context) {
    final category = widget.category;
    return Scaffold(
      appBar: AppBar(
        title: Text(Strings.t('map.title')),
      ),
      body: Stack(children: [
        FlutterMap(
          mapController: _map,
          options: MapOptions(
            initialCenter: widget.initialCenter,
            initialZoom: widget.initialZoom,
            minZoom: 5,
            maxZoom: 17,
            onMapReady: _fetch,
            onPositionChanged: (_, hasGesture) {
              if (hasGesture) _schedule();
            },
            onTap: (tapPosition, point) => setState(() => _selected = null),
          ),
          children: [
            if (widget.showTiles)
              TileLayer(
                urlTemplate: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png',
                userAgentPackageName: 'cg.servnova.app',
              ),
            MarkerLayer(markers: [
              for (final pin in _pins)
                Marker(
                  point: LatLng(pin.lat, pin.lng),
                  width: 44,
                  height: 44,
                  child: _PinButton(
                    pin: pin,
                    selected: _selected?.provider.id == pin.provider.id,
                    onTap: () => setState(() => _selected = pin),
                  ),
                ),
            ]),
            if (widget.showTiles) const SimpleAttributionWidget(source: Text('OpenStreetMap')),
          ],
        ),
        Positioned(
          top: 12,
          left: 12,
          right: 12,
          child: _Banner(
            text: switch (_load) {
              _MapLoad.loading => Strings.t('map.loading'),
              _MapLoad.error => Strings.t('map.error'),
              _MapLoad.ready when _pins.isEmpty => Strings.t('map.empty'),
              _MapLoad.ready => Strings.t('map.count', params: {'count': _pins.length}),
            },
            detail: category == null ? Strings.t('map.privacy') : Strings.t('map.category', params: {'name': category.name}),
            onRetry: _load == _MapLoad.error ? _fetch : null,
          ),
        ),
        if (_selected case final pin?)
          Positioned(
            left: 12,
            right: 12,
            bottom: 24,
            child: _ProviderCard(pin: pin, onOpen: widget.onOpenProvider == null ? null : () => widget.onOpenProvider!(pin.provider)),
          ),
      ]),
    );
  }
}

class _PinButton extends StatelessWidget {
  const _PinButton({required this.pin, required this.selected, required this.onTap});

  final MapPin pin;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      button: true,
      label: Strings.t('map.pinLabel', params: {'name': pin.provider.businessName, 'count': pin.offerCount}),
      child: GestureDetector(
        onTap: onTap,
        child: Container(
          alignment: Alignment.center,
          decoration: BoxDecoration(
            color: selected ? AppColors.navy : AppColors.primary,
            shape: BoxShape.circle,
            border: Border.all(color: Colors.white, width: 3),
            boxShadow: const [BoxShadow(color: Colors.black26, blurRadius: 4, offset: Offset(0, 2))],
          ),
          child: Text('${pin.offerCount}', style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w800, fontSize: 15)),
        ),
      ),
    );
  }
}

class _Banner extends StatelessWidget {
  const _Banner({required this.text, required this.detail, this.onRetry});

  final String text;
  final String detail;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) {
    return Material(
      elevation: 2,
      borderRadius: BorderRadius.circular(12),
      color: Colors.white,
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
        child: Row(children: [
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
              Text(text, style: const TextStyle(fontWeight: FontWeight.w700, color: AppColors.ink)),
              const SizedBox(height: 2),
              Text(detail, style: const TextStyle(color: AppColors.muted, fontSize: 12)),
            ]),
          ),
          if (onRetry != null) TextButton(onPressed: onRetry, child: Text(Strings.t('map.retry'))),
        ]),
      ),
    );
  }
}

class _ProviderCard extends StatelessWidget {
  const _ProviderCard({required this.pin, this.onOpen});

  final MapPin pin;
  final VoidCallback? onOpen;

  @override
  Widget build(BuildContext context) {
    final p = pin.provider;
    final rating = p.rating;
    return Material(
      elevation: 4,
      borderRadius: BorderRadius.circular(16),
      color: Colors.white,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
          Text(p.businessName, style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 17, color: AppColors.ink)),
          const SizedBox(height: 4),
          Text(
            [
              if (p.locationLabel case final place?) place,
              Strings.t('map.offers', params: {'count': pin.offerCount}),
              if (rating != null) '★ ${formatRating(rating)} (${p.reviewCount})',
            ].join(' · '),
            style: const TextStyle(color: AppColors.muted),
          ),
          if (onOpen != null) ...[
            const SizedBox(height: 12),
            SizedBox(
              width: double.infinity,
              child: FilledButton(onPressed: onOpen, child: Text(Strings.t('map.openProfile'))),
            ),
          ],
        ]),
      ),
    );
  }
}
