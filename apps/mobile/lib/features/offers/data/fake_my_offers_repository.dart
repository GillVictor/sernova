import '../../../core/format/money.dart';
import '../../../core/files/picked_file.dart';
import '../../catalog/domain/offer_models.dart';
import '../../catalog/domain/enums.dart';
import '../domain/item_draft.dart';
import '../domain/my_offer.dart';
import '../domain/offer_draft.dart';
import 'my_offers_repository.dart';

/// Development data (`--dart-define=USE_FAKE_API=true`).
class FakeMyOffersRepository implements MyOffersRepository {
  final List<MyOffer> _offers = [
    const MyOffer(
      id: 'mo1',
      title: 'Dépannage plomberie à domicile',
      status: OfferStatus.published,
      pricingMode: PricingMode.fixed,
      modality: Modality.atHome,
      price: Money(amount: 15000, currency: 'XAF'),
      categoryName: 'Plomberie',
    ),
    const MyOffer(
      id: 'mo2',
      title: 'Installation sanitaire',
      status: OfferStatus.draft,
      pricingMode: PricingMode.onQuote,
      modality: Modality.atHome,
      categoryName: 'Plomberie',
    ),
    const MyOffer(
      id: 'mo3',
      title: 'Recherche de fuite',
      status: OfferStatus.deactivated,
      pricingMode: PricingMode.hourly,
      modality: Modality.onSite,
      price: Money(amount: 5000, currency: 'XAF'),
      categoryName: 'Plomberie',
    ),
    const MyOffer(
      id: 'mo4',
      title: 'Épicerie : riz et huile',
      status: OfferStatus.draft,
      pricingMode: PricingMode.fixed,
      modality: Modality.onSite,
      isGood: true,
      categoryName: 'Alimentation',
    ),
  ];

  final Map<String, List<OfferItem>> _items = {
    'mo4': [
      const OfferItem(
        id: 'it1',
        designation: 'Sac de riz 25 kg',
        available: true,
        price: Money(amount: 15000, currency: 'XAF'),
      ),
    ],
  };

  @override
  Future<List<OfferItem>> fetchItems(String offerId) async {
    await Future<void>.delayed(const Duration(milliseconds: 250));
    return [...?_items[offerId]];
  }

  @override
  Future<void> addItem(String offerId,
      {required String designation, required int price, required bool available, required String currency, String? photoFileId}) async {
    final list = _items.putIfAbsent(offerId, () => []);
    list.add(OfferItem(
      id: 'it${list.length + 1}',
      designation: designation,
      available: available,
      price: Money(amount: price, currency: currency),
    ));
  }

  /// The demo has no file server: a photo is accepted but not shown.
  @override
  Future<String> uploadItemPhoto(PickedFile file) async => 'demo-photo-${file.name}';

  @override
  Future<void> updateItem(String offerId, String itemId, ItemChanges changes, {required String currency}) async {
    final list = _items[offerId] ?? [];
    for (var i = 0; i < list.length; i++) {
      if (list[i].id != itemId) continue;
      list[i] = OfferItem(
        id: itemId,
        designation: changes.designation ?? list[i].designation,
        available: changes.available ?? list[i].available,
        price: changes.price == null
            ? list[i].price
            : Money(amount: changes.price!, currency: currency),
      );
    }
  }

  @override
  Future<MyOfferPage> listMine({OfferStatus? status, int limit = 20, String? cursor}) async {
    await Future<void>.delayed(const Duration(milliseconds: 250));
    return MyOfferPage(items: [for (final o in _offers) if (status == null || o.status == status) o]);
  }

  int _next = 1;

  @override
  Future<void> createOffer(OfferDraft draft, {required String currency}) async {
    await Future<void>.delayed(const Duration(milliseconds: 250));
    final price = int.tryParse(draft.priceText.replaceAll(RegExp(r'\s'), ''));
    _offers.insert(
      0,
      MyOffer(
        id: 'new${_next++}',
        title: draft.title.trim(),
        status: OfferStatus.draft,
        pricingMode: draft.pricingMode,
        modality: draft.modality,
        price: draft.pricingMode.needsPrice && price != null ? Money(amount: price, currency: currency) : null,
        currency: currency,
      ),
    );
  }

  void _set(String id, OfferStatus s) {
    final i = _offers.indexWhere((o) => o.id == id);
    if (i >= 0) _offers[i] = _offers[i].withStatus(s);
  }

  @override
  Future<void> publish(String id) async => _set(id, OfferStatus.published);

  @override
  Future<void> deactivate(String id) async => _set(id, OfferStatus.deactivated);
}
