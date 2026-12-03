import '../../../core/api/api_client.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../domain/my_offer.dart';

/// The provider's own offers (UC03). Authenticated, role Prestataire.
abstract class MyOffersRepository {
  /// EP-030 `GET /offers/mine`.
  Future<MyOfferPage> listMine({OfferStatus? status, int limit = 20, String? cursor});

  /// EP-028 `POST /offers/{id}/publish`. PROFILE_NOT_ACTIVE (403),
  /// OFFER_INCOMPLETE (422), INTERNATIONAL_NOT_VALIDATED (409). The 200 body
  /// is not read.
  Future<void> publish(String id);

  /// EP-029 `POST /offers/{id}/deactivate`. The 200 body is not read.
  Future<void> deactivate(String id);
}

class HttpMyOffersRepository implements MyOffersRepository {
  HttpMyOffersRepository(this._api);
  final ApiClient _api;

  @override
  Future<MyOfferPage> listMine({OfferStatus? status, int limit = 20, String? cursor}) async {
    final body = await _api.getJson(ApiRoutes.myOffers, query: {
      if (status?.wire != null) 'status': status!.wire!,
      'limit': '${limit.clamp(1, 100)}',
      if (cursor != null) 'cursor': cursor,
    });
    return MyOfferPage(items: parseItems(body, MyOffer.fromJson), nextCursor: parseNextCursor(body));
  }

  @override
  Future<void> publish(String id) async {
    await _api.postJson(ApiRoutes.offerPublish(id));
  }

  @override
  Future<void> deactivate(String id) async {
    await _api.postJson(ApiRoutes.offerDeactivate(id));
  }
}
