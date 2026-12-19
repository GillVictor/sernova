import 'package:flutter/foundation.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/files/picked_file.dart';
import '../../catalog/domain/offer_models.dart';
import '../data/my_offers_repository.dart';
import '../domain/item_draft.dart';
import '../domain/offer_draft.dart';

enum ItemsStatus { loading, ready, error }

/// State of "Articles" of a goods offer (EP-037 read, EP-031, EP-032).
class OfferItemsController extends ChangeNotifier {
  OfferItemsController(this._repo, this.offerId, {this.currency = 'XAF'});
  final MyOffersRepository _repo;
  final String offerId;

  /// The offer's currency: articles are priced in it.
  final String currency;

  ItemsStatus status = ItemsStatus.loading;
  List<OfferItem> items = const [];
  ApiFailure? failure;

  /// The item sheet: local issues (by field), server refusal, running call.
  Map<String, String> issues = const {};
  ApiFailure? itemFailure;
  bool itemBusy = false;

  /// Availability switch: row being updated and the last refusal.
  String? busyId;
  ApiFailure? actionFailure;

  bool _disposed = false;

  Future<void> load() async {
    status = ItemsStatus.loading;
    failure = null;
    _notify();
    try {
      items = await _repo.fetchItems(offerId);
      status = ItemsStatus.ready;
    } catch (e) {
      failure = ApiFailure.from(e);
      status = ItemsStatus.error;
    }
    _notify();
  }

  /// Clears the sheet's previous problems; call when it opens.
  void resetSheet() {
    issues = const {};
    itemFailure = null;
  }

  /// True when the item was created. A [photo] is sent first (EP-024,
  /// purpose PhotoArticle, D75), then linked to the article.
  Future<bool> add({
    required String designation,
    required String priceText,
    required bool available,
    PickedFile? photo,
  }) =>
      _save(designation, priceText, (d, p) async {
        final photoId = photo == null ? null : await _repo.uploadItemPhoto(photo);
        await _repo.addItem(offerId, designation: d, price: p, available: available, currency: currency, photoFileId: photoId);
      });

  /// Sends only the changed fields; nothing changed = no call, true.
  /// [photo] replaces the photo, [removePhoto] takes it off.
  Future<bool> edit(OfferItem original,
          {required String designation, required String priceText, PickedFile? photo, bool removePhoto = false}) =>
      _save(designation, priceText, (d, p) async {
        final photoId = photo == null ? null : await _repo.uploadItemPhoto(photo);
        final changes = ItemChanges(
          designation: d == original.designation ? null : d,
          price: p == original.price?.amount ? null : p,
          photoFileId: photoId,
          removePhoto: photoId == null && removePhoto && original.photoUrl != null,
        );
        if (!changes.isEmpty) await _repo.updateItem(offerId, original.id, changes, currency: currency);
      });

  Future<bool> _save(
    String designation,
    String priceText,
    Future<void> Function(String designation, int price) call,
  ) async {
    if (itemBusy) return false;
    itemFailure = null;
    issues = validateItemFields(designation, priceText);
    if (issues.isNotEmpty) {
      _notify();
      return false;
    }
    itemBusy = true;
    _notify();
    try {
      await call(designation.trim(), parseWholeAmount(priceText)!);
      await _refresh();
      itemBusy = false;
      _notify();
      return true;
    } catch (e) {
      itemFailure = ApiFailure.from(e);
    }
    itemBusy = false;
    _notify();
    return false;
  }

  /// Reloads the list without showing the loading state again.
  Future<void> _refresh() async {
    try {
      items = await _repo.fetchItems(offerId);
    } catch (_) {
      // The change itself succeeded; the list is refreshed on the next load.
    }
  }

  Future<bool> setAvailable(String itemId, bool available) async {
    if (busyId != null) return false;
    busyId = itemId;
    actionFailure = null;
    _notify();
    var ok = false;
    try {
      await _repo.updateItem(offerId, itemId, ItemChanges(available: available), currency: currency);
      items = [
        for (final i in items)
          if (i.id == itemId) i.copyWith(available: available) else
            i,
      ];
      ok = true;
    } catch (e) {
      actionFailure = ApiFailure.from(e);
    }
    busyId = null;
    _notify();
    return ok;
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
