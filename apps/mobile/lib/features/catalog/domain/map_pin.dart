import 'offer_models.dart';

/// Visible area of the map, sent as the bbox of EP-036 ("minLng,minLat,maxLng,maxLat").
class MapBounds {
  const MapBounds({required this.south, required this.west, required this.north, required this.east});

  final double south;
  final double west;
  final double north;
  final double east;

  String get bbox => [west, south, east, north].map((v) => v.toStringAsFixed(5)).join(',');
}

/// EP-036 element (schema mapPin): one provider with at least one offer « valable », placed at the
/// point of its declared locality (quartier, or city), never at an address (D80).
class MapPin {
  const MapPin({required this.provider, required this.lat, required this.lng, required this.offerCount});

  final ProviderSummary provider;
  final double lat;
  final double lng;
  final int offerCount;

  factory MapPin.fromJson(Map<String, dynamic> j) {
    final point = j['quartierPoint'] as Map<String, dynamic>;
    return MapPin(
      provider: ProviderSummary.fromJson({...j, 'id': j['providerId']}),
      lat: (point['lat'] as num).toDouble(),
      lng: (point['lng'] as num).toDouble(),
      offerCount: (j['offerCount'] as num).toInt(),
    );
  }
}
