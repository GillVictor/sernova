import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/api/routes.dart';
import '../domain/attribute_definition.dart';
import '../domain/map_pin.dart';
import '../domain/offer_models.dart';
import '../domain/offer_search_query.dart';
import '../domain/public_profile.dart';
import 'catalog_repository.dart';

class HttpCatalogRepository implements CatalogRepository {
  HttpCatalogRepository(this._api);
  final ApiClient _api;

  @override
  Future<OfferSearchPage> searchOffers(OfferSearchQuery query) async {
    final body = await _api.getJson(ApiRoutes.offers, query: query.toQueryParameters());
    return _parse(() => OfferSearchPage.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<List<MapPin>> fetchMapPins(MapBounds bounds, {String? categoryId}) async {
    final body = await _api.getJson(ApiRoutes.offersMap, query: {
      'bbox': bounds.bbox,
      if (categoryId != null) 'categoryId': categoryId,
    });
    return _parse(() => [for (final e in body as List) MapPin.fromJson(e as Map<String, dynamic>)]);
  }

  @override
  Future<List<AttributeDefinition>> fetchCategoryAttributes(String categoryId) async {
    final body = await _api.getJson(ApiRoutes.categoryAttributes(categoryId));
    return _parse(() => [
          for (final e in body as List) AttributeDefinition.fromJson(e as Map<String, dynamic>),
        ]);
  }

  @override
  Future<OfferDetail> fetchOffer(String id) async {
    final body = await _api.getJson(ApiRoutes.offer(id));
    return _parse(() => OfferDetail.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<PublicProfile> fetchProviderProfile(String id) async {
    final body = await _api.getJson(ApiRoutes.provider(id));
    return _parse(() => PublicProfile.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<ReviewPage> fetchProviderReviews(String id, {int limit = 20, String? cursor}) async {
    final body = await _api.getJson(ApiRoutes.providerReviews(id), query: {
      'limit': '$limit',
      if (cursor != null) 'cursor': cursor,
    });
    return _parse(() => ReviewPage.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<List<CategoryNode>> fetchCategories() async {
    final body = await _api.getJson(ApiRoutes.categories);
    return _parse(() => [
          for (final e in body as List) CategoryNode.fromJson(e as Map<String, dynamic>),
        ]);
  }

  @override
  Future<List<LocationSuggestion>> searchLocations({
    required String countryCode,
    String? cityId,
    String? q,
    int limit = 20,
  }) async {
    final body = await _api.getJson(ApiRoutes.locations, query: {
      'countryCode': countryCode,
      if (cityId != null) 'cityId': cityId,
      if (q != null && q.trim().isNotEmpty) 'q': q.trim(),
      'limit': '$limit',
    });
    return _parse(() => [
          for (final e in body as List) LocationSuggestion.fromJson(e as Map<String, dynamic>),
        ]);
  }

  /// A body that does not match the expected shape is a server/contract
  /// problem: surface it as UNKNOWN instead of crashing the screen.
  T _parse<T>(T Function() parse) {
    try {
      return parse();
    } on TypeError {
      throw const ApiException(status: 200, code: 'UNKNOWN');
    }
  }
}
