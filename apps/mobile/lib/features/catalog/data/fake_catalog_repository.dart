import '../../../core/api/api_exception.dart';
import '../../../core/format/money.dart';
import '../domain/enums.dart';
import '../domain/attribute_definition.dart';
import '../domain/map_pin.dart';
import '../domain/offer_models.dart';
import '../domain/offer_search_query.dart';
import '../domain/public_profile.dart';
import 'catalog_repository.dart';

/// Development data (`--dart-define=USE_FAKE_API=true`): no network.
/// To be replaced by the mock server generated at P-07.
class FakeCatalogRepository implements CatalogRepository {
  static const _xaf = 'XAF';

  static final _all = <OfferSearchItem>[
    _item('1', 'Réparation fuite d\'eau', 'Plomberie', 15000, 4.8, 124, 'Plateau'),
    _item('2', 'Installation sanitaire', 'Plomberie', 20000, 4.6, 98, 'Almadies'),
    _item('3', 'Débouchage canalisation', 'Plomberie', 12000, 4.7, 76, 'Ngor'),
    _item('4', 'Entretien chauffe-eau', 'Plomberie', 18000, 4.5, 53, 'Sacré-Cœur'),
  ];

  static OfferSearchItem _item(String id, String title, String cat, int price, double rating, int reviews, String quartier) => OfferSearchItem(
        offer: OfferSummary(
          id: id,
          title: title,
          categoryName: cat,
          price: Money(amount: price, currency: _xaf),
          pricingMode: PricingMode.fixed,
          modality: Modality.atHome,
        ),
        provider: ProviderSummary(
          id: 'p$id',
          businessName: 'Prestataire $id',
          level: VerificationLevel.n2,
          rating: rating,
          reviewCount: reviews,
          city: 'Dakar',
          quartier: quartier,
        ),
      );

  @override
  Future<List<MapPin>> fetchMapPins(MapBounds bounds, {String? categoryId}) async {
    await Future<void>.delayed(const Duration(milliseconds: 200));
    // Brazzaville and two of its quartiers (points of the seed's localities).
    const points = [(-4.2634, 15.2429), (-4.2767, 15.2836), (-4.2500, 15.2600)];
    return [
      for (var i = 0; i < _all.length && i < points.length; i++)
        if (points[i].$1 >= bounds.south && points[i].$1 <= bounds.north && points[i].$2 >= bounds.west && points[i].$2 <= bounds.east)
          MapPin(provider: _all[i].provider, lat: points[i].$1, lng: points[i].$2, offerCount: i + 1),
    ];
  }

  @override
  Future<OfferSearchPage> searchOffers(OfferSearchQuery query) async {
    await Future<void>.delayed(const Duration(milliseconds: 300));
    final q = (query.q ?? '').toLowerCase().trim();
    final items = _all.where((i) {
      if (q.isEmpty) return true;
      return i.offer.title.toLowerCase().contains(q) || (i.offer.categoryName ?? '').toLowerCase().contains(q) || 'plombier'.startsWith(q);
    }).toList();
    return OfferSearchPage(items: items);
  }

  @override
  Future<List<AttributeDefinition>> fetchCategoryAttributes(String categoryId) async {
    await Future<void>.delayed(const Duration(milliseconds: 200));
    return const [
      AttributeDefinition(id: 'a-brand', name: 'Marque du matériel', valueType: AttributeValueType.text),
      AttributeDefinition(
        id: 'a-urgent',
        name: 'Intervention urgente',
        valueType: AttributeValueType.boolean,
      ),
    ];
  }

  @override
  Future<OfferDetail> fetchOffer(String id) async {
    await Future<void>.delayed(const Duration(milliseconds: 300));
    final hit = _all.where((i) => i.offer.id == id);
    if (hit.isEmpty) throw const ApiException(status: 404, code: 'NOT_FOUND');
    final i = hit.first;
    return OfferDetail(
      offer: i.offer,
      description: 'Intervention rapide et soignée par un professionnel expérimenté. '
          'Diagnostic sur place, devis annoncé avant le début des travaux et '
          'matériel de qualité. Déplacement possible dans toute la ville.',
      provider: ProviderSummary(
        id: i.provider.id,
        businessName: 'Mamadou Diop',
        level: i.provider.level,
        rating: i.provider.rating,
        reviewCount: i.provider.reviewCount,
        city: i.provider.city,
        quartier: i.provider.quartier,
        completionRate: 98,
      ),
    );
  }

  @override
  Future<PublicProfile> fetchProviderProfile(String id) async {
    await Future<void>.delayed(const Duration(milliseconds: 300));
    final mine = _all.where((i) => i.provider.id == id).toList();
    if (mine.isEmpty) throw const ApiException(status: 404, code: 'NOT_FOUND');
    final p = mine.first.provider;
    return PublicProfile(
      businessName: p.businessName,
      level: p.level,
      rating: p.rating,
      reviewCount: p.reviewCount,
      quartier: p.quartier,
      offers: [for (final i in mine) i.offer],
    );
  }

  @override
  Future<ReviewPage> fetchProviderReviews(String id, {int limit = 20, String? cursor}) async {
    await Future<void>.delayed(const Duration(milliseconds: 300));
    final first = cursor == null;
    return ReviewPage(
      items: [
        Review(
          id: first ? 'r1' : 'r3',
          rating: 5,
          comment: first ? 'Travail soigné et ponctuel.' : 'Très bon contact.',
          authorName: 'Awa N.',
          createdAt: DateTime.utc(2026, 11, 20),
        ),
        Review(id: first ? 'r2' : 'r4', rating: 4),
      ],
      nextCursor: first ? 'page2' : null,
    );
  }

  @override
  Future<List<CategoryNode>> fetchCategories() async => const [
        CategoryNode(id: 'c-dom', name: 'Services à domicile', children: [
          CategoryNode(id: 'c-plomb', name: 'Plomberie'),
          CategoryNode(id: 'c-menage', name: 'Ménage'),
        ]),
        CategoryNode(id: 'c-num', name: 'Services numériques'),
      ];

  @override
  Future<List<LocationSuggestion>> searchLocations({
    required String countryCode,
    String? cityId,
    String? q,
    int limit = 20,
  }) async {
    const all = [
      LocationSuggestion(id: 'l1', city: 'Brazzaville', latitude: -4.2634, longitude: 15.2429, districtCount: 3),
      LocationSuggestion(id: 'l11', city: 'Brazzaville', district: 'Bacongo', latitude: -4.2911, longitude: 15.2546),
      LocationSuggestion(id: 'l12', city: 'Brazzaville', district: 'Moungali', latitude: -4.2491, longitude: 15.2676),
      LocationSuggestion(id: 'l13', city: 'Brazzaville', district: 'Poto-Poto', latitude: -4.2646, longitude: 15.2856),
      LocationSuggestion(id: 'l2', city: 'Pointe-Noire', latitude: -4.7889, longitude: 11.8653),
    ];
    final s = (q ?? '').toLowerCase().trim();
    final city = all.where((l) => l.id == cityId).firstOrNull;
    return all
        .where((l) => switch (city) {
              final c? => l.city == c.city && l.district != null && l.label.toLowerCase().contains(s),
              null => s.isEmpty ? l.district == null : l.label.toLowerCase().contains(s),
            })
        .take(limit)
        .toList();
  }
}
