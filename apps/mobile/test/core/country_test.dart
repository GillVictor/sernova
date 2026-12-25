import 'package:flutter_test/flutter_test.dart';
import 'package:latlong2/latlong.dart';
import 'package:servnova_mobile/core/domain/country.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/catalog/presentation/provider_map_page.dart';
import 'package:servnova_mobile/features/payments/domain/payment_models.dart';

import '../support/stub_catalog_repository.dart';

void main() {
  test('an unknown country falls back to Congo', () {
    expect(Country.of('cm'), Country.cameroon);
    expect(Country.of('SN'), Country.congo);
    expect(Country.of(null), Country.congo);
  });

  test('each country has its own Mobile Money operators', () {
    expect(MobileOperator.of('CG'), [MobileOperator.mtn, MobileOperator.airtel]);
    expect(MobileOperator.of('CM'), [MobileOperator.mtn, MobileOperator.orange]);
  });

  test('the map opens on the chosen quarter, else on the main city of the country', () {
    final repo = StubCatalogRepository();
    final country = ProviderMapPage(repository: repo, countryCode: 'CM');
    expect(country.initialCenter, const LatLng(4.0511, 9.7679));
    expect(country.initialZoom, ProviderMapPage.cityZoom);

    final quarter = ProviderMapPage(
      repository: repo,
      place: const LocationSuggestion(id: 'l', city: 'Brazzaville', district: 'Moungali', latitude: -4.25, longitude: 15.27),
    );
    expect(quarter.initialCenter, const LatLng(-4.25, 15.27));
    expect(quarter.initialZoom, ProviderMapPage.quarterZoom);
  });
}
