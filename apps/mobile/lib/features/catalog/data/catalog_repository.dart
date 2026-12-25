import '../domain/attribute_definition.dart';
import '../domain/map_pin.dart';
import '../domain/offer_models.dart';
import '../domain/offer_search_query.dart';
import '../domain/public_profile.dart';

/// Read access to the public catalog. Only contract routes are behind it.
abstract class CatalogRepository {
  /// EP-035 `GET /offers`.
  Future<OfferSearchPage> searchOffers(OfferSearchQuery query);

  /// EP-036 `GET /offers/map` (public): providers of the visible area, at their locality.
  Future<List<MapPin>> fetchMapPins(MapBounds bounds, {String? categoryId});

  /// EP-037 `GET /offers/{id}` (public). Throws ApiException NOT_FOUND (404)
  /// when the offer does not exist or is not visible.
  Future<OfferDetail> fetchOffer(String id);

  /// EP-019 `GET /providers/{id}` (public). ApiException NOT_FOUND (404) when
  /// the provider does not exist or is not visible.
  Future<PublicProfile> fetchProviderProfile(String id);

  /// EP-020 `GET /providers/{id}/reviews` (public, cursor pagination).
  Future<ReviewPage> fetchProviderReviews(String id, {int limit = 20, String? cursor});

  /// EP-021 `GET /categories` (tree of active categories).
  Future<List<CategoryNode>> fetchCategories();

  /// EP-022 `GET /categories/{id}/attributes` (public): the characteristics a
  /// category asks for. ApiException NOT_FOUND (404) for an unknown category.
  Future<List<AttributeDefinition>> fetchCategoryAttributes(String categoryId);

  /// EP-023 `GET /locations` (assisted entry). Without [q], the cities; with
  /// [cityId], the quarters of that city (D92).
  Future<List<LocationSuggestion>> searchLocations({
    required String countryCode,
    String? cityId,
    String? q,
    int limit = 20,
  });
}
