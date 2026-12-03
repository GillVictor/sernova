import 'package:flutter/foundation.dart';

import '../../../core/api/api_failure.dart';
import '../data/my_offers_repository.dart';
import '../domain/my_offer.dart';

enum MyOffersStatus { loading, ready, error }

/// State of "Mes offres" (EP-030, EP-028, EP-029).
class MyOffersController extends ChangeNotifier {
  MyOffersController(this._repo);
  final MyOffersRepository _repo;

  MyOffersStatus status = MyOffersStatus.loading;
  List<MyOffer> items = const [];
  String? nextCursor;
  OfferStatus? filter;
  ApiFailure? failure;

  bool loadingMore = false;
  ApiFailure? moreFailure;

  /// Id of the offer an action is running on, and the last action refusal.
  String? busyId;
  ApiFailure? actionFailure;

  bool _disposed = false;
  int _generation = 0;

  bool get hasMore => nextCursor != null;

  Future<void> load() async {
    final gen = ++_generation;
    status = MyOffersStatus.loading;
    failure = null;
    actionFailure = null;
    _notify();
    try {
      final page = await _repo.listMine(status: filter);
      if (gen != _generation) return;
      items = page.items;
      nextCursor = page.nextCursor;
      status = MyOffersStatus.ready;
    } catch (e) {
      if (gen != _generation) return;
      failure = ApiFailure.from(e);
      status = MyOffersStatus.error;
    }
    _notify();
  }

  /// null = all statuses. Reloads from the first page.
  Future<void> setFilter(OfferStatus? value) {
    filter = value;
    return load();
  }

  Future<void> loadMore() async {
    final cursor = nextCursor;
    if (cursor == null || loadingMore) return;
    loadingMore = true;
    moreFailure = null;
    _notify();
    try {
      final page = await _repo.listMine(status: filter, cursor: cursor);
      items = [...items, ...page.items];
      nextCursor = page.nextCursor;
    } catch (e) {
      moreFailure = ApiFailure.from(e);
    }
    loadingMore = false;
    _notify();
  }

  Future<bool> publish(String id) =>
      _act(id, () => _repo.publish(id), OfferStatus.published);

  Future<bool> deactivate(String id) =>
      _act(id, () => _repo.deactivate(id), OfferStatus.deactivated);

  Future<bool> _act(String id, Future<void> Function() call, OfferStatus target) async {
    if (busyId != null) return false;
    busyId = id;
    actionFailure = null;
    _notify();
    var ok = false;
    try {
      await call();
      // The answer is not read (OP-49): the status is the one the action sets.
      items = [
        for (final o in items)
          if (o.id != id)
            o
          else if (filter == null || filter == target)
            o.withStatus(target),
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
