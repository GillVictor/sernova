import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/files/picked_file.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../../catalog/domain/offer_models.dart';
import '../domain/item_draft.dart';
import '../domain/my_offer.dart';
import '../domain/offer_draft.dart';

/// The provider's own offers (UC03). Authenticated, role Prestataire.
abstract class MyOffersRepository {
  /// EP-030 `GET /offers/mine`.
  Future<MyOfferPage> listMine({OfferStatus? status, int limit = 20, String? cursor});

  /// EP-026 `POST /offers`: creates a draft (Brouillon). PROFILE_NOT_ACTIVE (403),
  /// VERIFICATION_LEVEL_TOO_LOW (403), CATEGORY_NOT_LEAF (422),
  /// ATTRIBUTE_REQUIRED (422). The 201 body is not read.
  Future<void> createOffer(OfferDraft draft, {required String currency});

  /// Items of an offer, read from EP-037 `GET /offers/{id}` (the owner also
  /// sees drafts). There is no dedicated list route.
  Future<List<OfferItem>> fetchItems(String offerId);

  /// EP-031 `POST /offers/{id}/items`. OFFER_NOT_A_GOOD (422). The 201 body is
  /// not read: the app reloads the items.
  Future<void> addItem(String offerId,
      {required String designation, required int price, required bool available, required String currency, String? photoFileId});

  /// EP-024 with the purpose PhotoArticle (an image, D75); returns the file id
  /// to send as `photoFileId`.
  Future<String> uploadItemPhoto(PickedFile file);

  /// EP-032 `PATCH /offers/{id}/items/{itemId}`: only the changed fields.
  /// Prices are in the offer's [currency].
  Future<void> updateItem(String offerId, String itemId, ItemChanges changes, {required String currency});

  /// EP-028 `POST /offers/{id}/publish`. PROFILE_NOT_ACTIVE (403),
  /// OFFER_INCOMPLETE (422). A provider covering the whole country gets
  /// EnVerification (D58). The 200 body is not read.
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
  Future<void> createOffer(OfferDraft draft, {required String currency}) async {
    await _api.postJson(ApiRoutes.offers, body: offerDraftToJson(draft, currency: currency));
  }

  @override
  Future<List<OfferItem>> fetchItems(String offerId) async {
    final body = await _api.getJson(ApiRoutes.offer(offerId));
    return parseBody(() => [
          for (final e in ((body as Map<String, dynamic>)['items'] as List? ?? const []))
            OfferItem.fromJson(e as Map<String, dynamic>),
        ]);
  }

  @override
  Future<void> addItem(String offerId,
      {required String designation, required int price, required bool available, required String currency, String? photoFileId}) async {
    await _api.postJson(ApiRoutes.offerItems(offerId), body: {
      'designation': designation,
      'price': {'amount': price, 'currency': currency},
      'available': available,
      if (photoFileId != null) 'photoFileId': photoFileId,
    });
  }

  @override
  Future<String> uploadItemPhoto(PickedFile file) async {
    final uploaded = await _api.postMultipart(
      ApiRoutes.files,
      FileUpload(field: 'file', filename: file.name, bytes: file.bytes, fields: const {'purpose': 'PhotoArticle'}),
    );
    final fileId = uploaded is Map<String, dynamic> ? uploaded['fileId'] : null;
    if (fileId is! String || fileId.isEmpty) throw const ApiException(status: 201, code: 'UNKNOWN');
    return fileId;
  }

  @override
  Future<void> updateItem(String offerId, String itemId, ItemChanges changes, {required String currency}) async {
    await _api.patchJson(ApiRoutes.offerItem(offerId, itemId), body: changes.toJson(currency: currency));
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
