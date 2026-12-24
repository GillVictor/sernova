import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/map_pin.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/catalog/presentation/provider_map_page.dart';

import '../../support/stub_catalog_repository.dart';

const _plumber = ProviderSummary(
  id: 'p1',
  businessName: 'Démo Plomberie',
  level: VerificationLevel.n2,
  rating: 4.5,
  reviewCount: 2,
  city: 'Brazzaville',
  quartier: 'Poto-Poto',
);

Future<void> pumpMap(WidgetTester tester, StubCatalogRepository repo, {CategoryNode? category, void Function(ProviderSummary)? onOpen}) async {
  await tester.pumpWidget(MaterialApp(
    theme: AppTheme.light(),
    home: ProviderMapPage(repository: repo, category: category, onOpenProvider: onOpen, showTiles: false, debounce: Duration.zero),
  ));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  test('a pin reads the locality point and the bbox is minLng,minLat,maxLng,maxLat', () {
    final pin = MapPin.fromJson({
      'providerId': 'p1',
      'businessName': 'Démo Plomberie',
      'level': 'N2',
      'rating': 4.5,
      'reviewCount': 2,
      'city': 'Brazzaville',
      'quartier': null,
      'quartierPoint': {'lat': -4.2634, 'lng': 15.2429},
      'offerCount': 3,
    });
    expect(pin.provider.id, 'p1');
    expect(pin.provider.locationLabel, 'Brazzaville');
    expect(pin.lat, -4.2634);
    expect(pin.offerCount, 3);
    expect(const MapBounds(south: -4.5, west: 15, north: -4, east: 15.5).bbox, '15.00000,-4.50000,15.50000,-4.00000');
  });

  testWidgets('loads the pins of the visible area with the category and opens the provider', (tester) async {
    final repo = StubCatalogRepository()..pins = const [MapPin(provider: _plumber, lat: -4.2634, lng: 15.2429, offerCount: 3)];
    ProviderSummary? opened;
    await pumpMap(tester, repo, category: const CategoryNode(id: 'c1', name: 'Plomberie'), onOpen: (p) => opened = p);

    expect(repo.mapCalls, hasLength(1));
    expect(repo.mapCalls.single.categoryId, 'c1');
    final box = repo.mapCalls.single.bbox.split(',').map(double.parse).toList();
    expect(box[0] < 15.2429 && 15.2429 < box[2] && box[1] < -4.2634 && -4.2634 < box[3], isTrue);
    expect(find.text('1 prestataire(s) dans cette zone'), findsOneWidget);
    expect(find.text('Catégorie : Plomberie'), findsOneWidget);

    await tester.tap(find.text('3'));
    await tester.pumpAndSettle();
    expect(find.text('Brazzaville, Poto-Poto · 3 offre(s) · ★ 4,5 (2)'), findsOneWidget);
    await tester.tap(find.text('Voir le profil et les offres'));
    expect(opened?.id, 'p1');
  });

  testWidgets('an empty area says so and an error offers to retry', (tester) async {
    final repo = StubCatalogRepository();
    await pumpMap(tester, repo);
    expect(find.text('Aucun prestataire dans cette zone. Déplacez ou dézoomez la carte.'), findsOneWidget);
    expect(find.text('Chaque prestataire est placé sur son quartier, jamais à son adresse.'), findsOneWidget);

    repo.pinsError = const ApiException(status: 500, code: 'UNKNOWN');
    await pumpMap(tester, repo);
    await tester.pumpWidget(const SizedBox());
    await pumpMap(tester, repo);
    expect(find.text("Impossible d'afficher les prestataires de cette zone."), findsOneWidget);
    repo.pinsError = null;
    await tester.tap(find.text('Réessayer'));
    await tester.pumpAndSettle();
    expect(find.textContaining('Aucun prestataire'), findsOneWidget);
  });
}
