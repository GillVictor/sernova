import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/files/picked_file.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/offers/domain/item_draft.dart';
import 'package:servnova_mobile/features/offers/data/my_offers_repository.dart';
import 'package:servnova_mobile/features/offers/domain/my_offer.dart';
import 'package:servnova_mobile/features/offers/domain/offer_draft.dart';
import 'package:servnova_mobile/features/offers/presentation/my_offers_controller.dart';
import 'package:servnova_mobile/features/offers/presentation/my_offers_page.dart';

import '../provider/http_repositories_test.dart' show apiWith, json;

MyOffer offer(String id, OfferStatus status, {String title = 'Dépannage plomberie', bool good = false}) => MyOffer(
      isGood: good,
      id: id,
      title: title,
      status: status,
      pricingMode: PricingMode.fixed,
      modality: Modality.atHome,
      price: const Money(amount: 15000, currency: 'XAF'),
      categoryName: 'Plomberie',
    );

class StubMyOffers implements MyOffersRepository {
  List<MyOffer> items = [];
  Map<String?, MyOfferPage> pages = {};
  Object? listError;
  Object? actionError;
  Object? createError;
  Map<String, List<OfferItem>> itemsByOffer = {};
  Object? itemsError;
  Object? itemError;
  final List<({String offerId, String designation, int price, bool available})> addedItems = [];
  final List<({String offerId, String itemId, ItemChanges changes})> itemUpdates = [];
  final List<OfferDraft> created = [];
  String? createdCurrency;
  final List<({OfferStatus? status, String? cursor})> listCalls = [];
  final List<String> published = [];
  final List<String> deactivated = [];

  @override
  Future<MyOfferPage> listMine({OfferStatus? status, int limit = 20, String? cursor}) async {
    listCalls.add((status: status, cursor: cursor));
    if (listError != null) throw listError!;
    final page = pages[cursor];
    if (page != null) return page;
    return MyOfferPage(
      items: [
        for (final o in items)
          if (status == null || o.status == status) o
      ],
    );
  }

  @override
  Future<void> createOffer(OfferDraft draft, {required String currency}) async {
    if (createError != null) throw createError!;
    created.add(draft);
    createdCurrency = currency;
  }

  @override
  Future<List<OfferItem>> fetchItems(String offerId) async {
    if (itemsError != null) throw itemsError!;
    return [...?itemsByOffer[offerId]];
  }

  @override
  Future<void> addItem(String offerId,
      {required String designation, required int price, required bool available, required String currency, String? photoFileId}) async {
    if (itemError != null) throw itemError!;
    addedItems.add((offerId: offerId, designation: designation, price: price, available: available));
    addedPhotos.add(photoFileId);
    (itemsByOffer[offerId] ??= []).add(OfferItem(
      id: 'n${addedItems.length}',
      designation: designation,
      available: available,
      price: Money(amount: price, currency: 'XAF'),
      photoUrl: photoFileId == null ? null : 'https://files.test/$photoFileId',
    ));
  }

  final addedPhotos = <String?>[];
  final uploadedPhotos = <String>[];

  @override
  Future<String> uploadItemPhoto(PickedFile file) async {
    uploadedPhotos.add(file.name);
    return 'f${uploadedPhotos.length}';
  }

  @override
  Future<void> updateItem(String offerId, String itemId, ItemChanges changes, {required String currency}) async {
    if (itemError != null) throw itemError!;
    itemUpdates.add((offerId: offerId, itemId: itemId, changes: changes));
    final list = itemsByOffer[offerId] ?? [];
    for (var i = 0; i < list.length; i++) {
      if (list[i].id != itemId) continue;
      list[i] = OfferItem(
        id: itemId,
        designation: changes.designation ?? list[i].designation,
        available: changes.available ?? list[i].available,
        price: changes.price == null ? list[i].price : Money(amount: changes.price!, currency: list[i].price?.currency ?? 'XAF'),
        photoUrl: changes.photoFileId != null
            ? 'https://files.test/${changes.photoFileId}'
            : changes.removePhoto
                ? null
                : list[i].photoUrl,
      );
    }
  }

  @override
  Future<void> publish(String id) async {
    if (actionError != null) throw actionError!;
    published.add(id);
  }

  @override
  Future<void> deactivate(String id) async {
    if (actionError != null) throw actionError!;
    deactivated.add(id);
  }
}

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('model', () {
    test('MyOffer reads the EP-030 item and tolerates unknown enums', () {
      final o = MyOffer.fromJson({
        'id': 'o1',
        'title': 'Réparation',
        'status': 'Publiee',
        'pricingMode': 'Horaire',
        'modality': 'EnLocal',
        'price': {'amount': 5000, 'currency': 'XAF'},
        'categoryName': 'Électricité',
        'currency': 'XAF',
        'rejectionReason': null,
      });
      expect(o.status, OfferStatus.published);
      expect(o.pricingMode, PricingMode.hourly);
      expect(o.price?.amount, 5000);
      expect(o.currency, 'XAF');
      expect(MyOffer.fromJson({'id': 'o3', 'status': 'EnVerification'}).status, OfferStatus.underReview);

      final u = MyOffer.fromJson({'id': 'o2', 'status': 'Nouveau', 'pricingMode': 'X'});
      expect(u.status, OfferStatus.unknown);
      expect(u.title, '');
      expect(u.rejectionReason, isNull);
    });

    test('status wire values', () {
      expect(OfferStatus.draft.wire, 'Brouillon');
      expect(OfferStatus.published.wire, 'Publiee');
      expect(OfferStatus.deactivated.wire, 'Desactivee');
      expect(OfferStatus.unknown.wire, isNull);
    });
  });

  group('HttpMyOffersRepository', () {
    test('GET /offers/mine with status, limit and cursor', () async {
      final log = <http.Request>[];
      final repo = HttpMyOffersRepository(apiWith(
          (r) async => json({
                'items': [
                  {'id': 'o1', 'title': 'A', 'status': 'Brouillon', 'pricingMode': 'Fixe', 'modality': 'ADomicile'}
                ],
                'nextCursor': 'c2',
              }),
          log));
      final page = await repo.listMine(status: OfferStatus.draft, limit: 10, cursor: 'c1');
      expect(log.single.method, 'GET');
      expect(log.single.url.path, '/api/v1/offers/mine');
      expect(log.single.url.queryParameters, {'status': 'Brouillon', 'limit': '10', 'cursor': 'c1'});
      expect(page.items.single.status, OfferStatus.draft);
      expect(page.nextCursor, 'c2');
    });

    test('no status: the parameter is absent; a malformed body is UNKNOWN', () async {
      final log = <http.Request>[];
      await HttpMyOffersRepository(apiWith((r) async => json({'items': []}), log)).listMine();
      expect(log.single.url.queryParameters.containsKey('status'), isFalse);
      await expectLater(
        HttpMyOffersRepository(apiWith((r) async => json([1]), [])).listMine(),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', 'UNKNOWN')),
      );
    });

    test('publish and deactivate: POST without body, answer not read', () async {
      final log = <http.Request>[];
      final repo = HttpMyOffersRepository(apiWith((r) async => json({'whatever': 1}), log));
      await repo.publish('o 1');
      await repo.deactivate('o1');
      expect(log[0].method, 'POST');
      expect(log[0].url.path, '/api/v1/offers/o%201/publish');
      expect(log[0].body, isEmpty);
      expect(log[1].url.path, '/api/v1/offers/o1/deactivate');
    });
  });

  group('MyOffersController', () {
    test('load shows the first page; loadMore appends with the cursor', () async {
      final s = StubMyOffers()
        ..pages = {
          null: MyOfferPage(items: [offer('1', OfferStatus.published)], nextCursor: 'c2'),
          'c2': MyOfferPage(items: [offer('2', OfferStatus.draft)]),
        };
      final c = MyOffersController(s);
      await c.load();
      expect(c.items.map((o) => o.id), ['1']);
      expect(c.hasMore, isTrue);
      await c.loadMore();
      expect(c.items.map((o) => o.id), ['1', '2']);
      expect(c.hasMore, isFalse);
      expect(s.listCalls.last.cursor, 'c2');
    });

    test('changing the filter reloads from the first page', () async {
      final s = StubMyOffers()..items = [offer('1', OfferStatus.published), offer('2', OfferStatus.draft)];
      final c = MyOffersController(s);
      await c.load();
      expect(c.items, hasLength(2));
      await c.setFilter(OfferStatus.draft);
      expect(c.items.map((o) => o.id), ['2']);
      expect(s.listCalls.last.status, OfferStatus.draft);
      expect(s.listCalls.last.cursor, isNull);
    });

    test('a failing list shows the failure', () async {
      final c = MyOffersController(StubMyOffers()..listError = const NetworkException());
      await c.load();
      expect(c.status, MyOffersStatus.error);
      expect(c.failure?.code, 'NETWORK');
    });

    test('publish moves the offer to Publiée; a refusal keeps it and reports the code', () async {
      final s = StubMyOffers()..items = [offer('1', OfferStatus.draft)];
      final c = MyOffersController(s);
      await c.load();
      expect(await c.publish('1'), isTrue);
      expect(s.published, ['1']);
      expect(c.items.single.status, OfferStatus.published);

      final s2 = StubMyOffers()
        ..items = [offer('1', OfferStatus.draft)]
        ..actionError = ApiException(status: 422, code: 'OFFER_INCOMPLETE');
      final c2 = MyOffersController(s2);
      await c2.load();
      expect(await c2.publish('1'), isFalse);
      expect(c2.items.single.status, OfferStatus.draft);
      expect(c2.actionFailure?.code, 'OFFER_INCOMPLETE');
    });

    test('deactivate moves the offer to Désactivée', () async {
      final s = StubMyOffers()..items = [offer('1', OfferStatus.published)];
      final c = MyOffersController(s);
      await c.load();
      expect(await c.deactivate('1'), isTrue);
      expect(c.items.single.status, OfferStatus.deactivated);
    });

    test('with a status filter, an offer that leaves the filter disappears', () async {
      final s = StubMyOffers()..items = [offer('1', OfferStatus.published)];
      final c = MyOffersController(s);
      await c.setFilter(OfferStatus.published);
      await c.deactivate('1');
      expect(c.items, isEmpty);
    });
  });

  group('MyOffersPage', () {
    Future<void> pump(WidgetTester tester, StubMyOffers s, {Future<bool?> Function()? onCreate}) async {
      tester.view.physicalSize = const Size(800, 2400);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await tester.pumpWidget(MaterialApp(
        theme: AppTheme.light(),
        home: MyOffersPage(repository: s, onCreate: onCreate),
      ));
      await tester.pumpAndSettle();
    }

    testWidgets('lists offers with status, price and the right action', (tester) async {
      final s = StubMyOffers()
        ..items = [
          offer('1', OfferStatus.draft, title: 'Brouillon A'),
          offer('2', OfferStatus.published, title: 'Publiée B'),
        ];
      await pump(tester, s);
      expect(find.text('Brouillon A'), findsOneWidget);
      expect(find.text('Publiée B'), findsOneWidget);
      expect(find.byKey(const Key('offer-publish-1')), findsOneWidget);
      expect(find.byKey(const Key('offer-deactivate-2')), findsOneWidget);
      expect(find.byKey(const Key('offer-publish-2')), findsNothing);
      expect(find.textContaining('15'), findsWidgets);
    });

    testWidgets('publish calls the repository and flips the card', (tester) async {
      final s = StubMyOffers()..items = [offer('1', OfferStatus.draft)];
      await pump(tester, s);
      await tester.tap(find.byKey(const Key('offer-publish-1')));
      await tester.pumpAndSettle();
      expect(s.published, ['1']);
      expect(find.byKey(const Key('offer-deactivate-1')), findsOneWidget);
    });

    testWidgets('deactivate asks for confirmation first', (tester) async {
      final s = StubMyOffers()..items = [offer('1', OfferStatus.published)];
      await pump(tester, s);
      await tester.tap(find.byKey(const Key('offer-deactivate-1')));
      await tester.pumpAndSettle();
      expect(s.deactivated, isEmpty);
      await tester.tap(find.byKey(const Key('offer-deactivate-confirm')));
      await tester.pumpAndSettle();
      expect(s.deactivated, ['1']);
    });

    testWidgets('a refused publication shows the contract message', (tester) async {
      final s = StubMyOffers()
        ..items = [offer('1', OfferStatus.draft)]
        ..actionError = ApiException(status: 422, code: 'OFFER_INCOMPLETE');
      await pump(tester, s);
      await tester.tap(find.byKey(const Key('offer-publish-1')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.error('OFFER_INCOMPLETE')), findsOneWidget);
    });

    testWidgets('empty list, error with retry, filter chip, create button only with a handler', (tester) async {
      final s = StubMyOffers();
      await pump(tester, s);
      expect(find.text(Strings.t('offers.mine.empty')), findsOneWidget);
      expect(find.byKey(const Key('offers-create')), findsNothing);

      s.items = [offer('1', OfferStatus.draft)];
      await tester.tap(find.byKey(const Key('offers-filter-Publiee')));
      await tester.pumpAndSettle();
      expect(s.listCalls.last.status, OfferStatus.published);

      s.listError = const NetworkException();
      await tester.tap(find.byKey(const Key('offers-filter-all')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offers-retry')), findsOneWidget);
      s.listError = null;
      await tester.tap(find.byKey(const Key('offers-retry')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-publish-1')), findsOneWidget);
    });

    testWidgets('goods offers have an Articles button, services do not', (tester) async {
      final s = StubMyOffers()
        ..items = [
          offer('1', OfferStatus.draft, title: 'Bien', good: true),
          offer('2', OfferStatus.draft, title: 'Service'),
        ];
      MyOffer? opened;
      tester.view.physicalSize = const Size(800, 2400);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await tester.pumpWidget(MaterialApp(
        theme: AppTheme.light(),
        home: MyOffersPage(repository: s, onOpenItems: (o) => opened = o),
      ));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-items-2')), findsNothing);
      await tester.tap(find.byKey(const Key('offer-items-1')));
      expect(opened?.id, '1');
    });

    testWidgets('create button calls the handler', (tester) async {
      var created = 0;
      final s = StubMyOffers();
      await pump(tester, s, onCreate: () async {
        created++;
        s.items = [offer('9', OfferStatus.draft, title: 'Nouvelle')];
        return true;
      });
      await tester.tap(find.byKey(const Key('offers-create')));
      await tester.pumpAndSettle();
      expect(created, 1);
      // A created offer reloads the list.
      expect(find.text('Nouvelle'), findsOneWidget);
    });
  });
}
