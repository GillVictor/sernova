import 'dart:async';

import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/features/catalog/data/catalog_repository.dart';
import 'package:servnova_mobile/features/catalog/domain/attribute_definition.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/map_pin.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_search_query.dart';
import 'package:servnova_mobile/features/catalog/domain/public_profile.dart';

OfferSearchItem makeItem(
  String id, {
  String title = 'Réparation fuite d\'eau',
  VerificationLevel level = VerificationLevel.n2,
  double? rating = 4.8,
  int reviews = 124,
  int price = 15000,
  PricingMode mode = PricingMode.fixed,
  double? distanceKm,
}) =>
    OfferSearchItem(
      offer: OfferSummary(
        id: id,
        title: title,
        categoryName: 'Plomberie',
        price: Money(amount: price, currency: 'XAF'),
        pricingMode: mode,
        modality: Modality.atHome,
      ),
      provider: ProviderSummary(
        id: 'p$id',
        businessName: 'P$id',
        level: level,
        rating: rating,
        reviewCount: reviews,
        city: 'Dakar',
        quartier: 'Plateau',
      ),
      distanceKm: distanceKm,
    );

/// Scriptable repository: records queries, answers with [onSearch].
class StubCatalogRepository implements CatalogRepository {
  StubCatalogRepository({
    this.onSearch,
    this.categories = const [],
    this.locations = const [],
    this.categoriesError,
    this.onFetchOffer,
    this.onFetchProfile,
    this.onFetchReviews,
  });

  Future<OfferSearchPage> Function(OfferSearchQuery q)? onSearch;
  List<CategoryNode> categories;
  List<LocationSuggestion> locations;
  Object? categoriesError;

  /// EP-023 with a city: its quarters, by city id.
  Map<String, List<LocationSuggestion>> quarters = {};
  final List<({String countryCode, String? cityId, String? q})> locationCalls = [];
  Map<String, List<AttributeDefinition>> attributes = {};
  Object? attributesError;
  final List<String> attributeCalls = [];
  Future<OfferDetail> Function(String id)? onFetchOffer;
  Future<PublicProfile> Function(String id)? onFetchProfile;
  Future<ReviewPage> Function(String id, String? cursor)? onFetchReviews;
  final List<String> fetchedProfiles = [];
  final List<({String id, String? cursor})> reviewCalls = [];
  final List<String> fetchedOffers = [];

  final List<OfferSearchQuery> queries = [];

  /// EP-036: answers with [pins] (or throws [pinsError]); records each bbox and category.
  List<MapPin> pins = const [];
  Object? pinsError;
  final List<({String bbox, String? categoryId})> mapCalls = [];

  @override
  Future<List<MapPin>> fetchMapPins(MapBounds bounds, {String? categoryId}) async {
    mapCalls.add((bbox: bounds.bbox, categoryId: categoryId));
    if (pinsError != null) throw pinsError!;
    return pins;
  }

  int categoriesCalls = 0;

  @override
  Future<OfferSearchPage> searchOffers(OfferSearchQuery query) {
    queries.add(query);
    return onSearch?.call(query) ?? Future.value(const OfferSearchPage(items: []));
  }

  @override
  Future<OfferDetail> fetchOffer(String id) {
    fetchedOffers.add(id);
    return onFetchOffer!(id);
  }

  @override
  Future<PublicProfile> fetchProviderProfile(String id) {
    fetchedProfiles.add(id);
    return onFetchProfile!(id);
  }

  @override
  Future<ReviewPage> fetchProviderReviews(String id, {int limit = 20, String? cursor}) {
    reviewCalls.add((id: id, cursor: cursor));
    return onFetchReviews?.call(id, cursor) ?? Future.value(const ReviewPage(items: []));
  }

  @override
  Future<List<CategoryNode>> fetchCategories() async {
    categoriesCalls++;
    if (categoriesError != null) throw categoriesError!;
    return categories;
  }

  @override
  Future<List<AttributeDefinition>> fetchCategoryAttributes(String categoryId) async {
    attributeCalls.add(categoryId);
    if (attributesError != null) throw attributesError!;
    return attributes[categoryId] ?? const [];
  }

  @override
  Future<List<LocationSuggestion>> searchLocations({
    required String countryCode,
    String? cityId,
    String? q,
    int limit = 20,
  }) async {
    locationCalls.add((countryCode: countryCode, cityId: cityId, q: q));
    return cityId == null ? locations : quarters[cityId] ?? const [];
  }
}

OfferDetail makeDetail({
  String id = 'o1',
  String description = 'Création de sites web modernes, rapides et sécurisés.',
  List<String> photoUrls = const [],
  List<OfferItem> items = const [],
  double? completionRate = 98,
  VerificationLevel level = VerificationLevel.n2,
  PricingMode mode = PricingMode.fixed,
}) =>
    OfferDetail(
      offer: OfferSummary(
        id: id,
        title: 'Développement web professionnel',
        categoryName: 'Informatique',
        price: const Money(amount: 50000, currency: 'XAF'),
        pricingMode: mode,
        modality: Modality.remote,
      ),
      description: description,
      photoUrls: photoUrls,
      items: items,
      provider: ProviderSummary(
        id: 'p1',
        businessName: 'Mamadou Diop',
        level: level,
        rating: 4.8,
        reviewCount: 256,
        city: 'Dakar',
        completionRate: completionRate,
      ),
    );
