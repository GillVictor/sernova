import '../../../core/format/money.dart';
import '../../catalog/domain/enums.dart';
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
  ];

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
        international: draft.international,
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
