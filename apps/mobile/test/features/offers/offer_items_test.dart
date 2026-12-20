import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/offers/data/my_offers_repository.dart';
import 'package:servnova_mobile/features/offers/domain/item_draft.dart';
import 'package:servnova_mobile/features/offers/domain/my_offer.dart';
import 'package:servnova_mobile/features/offers/presentation/offer_items_controller.dart';
import 'package:servnova_mobile/features/offers/presentation/offer_items_page.dart';

import '../provider/http_repositories_test.dart' show apiWith, json;
import 'my_offers_test.dart' show StubMyOffers, offer;

OfferItem item(String id, String name, {int price = 1000, bool available = true}) => OfferItem(
      id: id,
      designation: name,
      available: available,
      price: Money(amount: price, currency: 'XAF'),
    );

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('validateItemFields', () {
    test('designation required (<= 120), price a whole number > 0', () {
      expect(validateItemFields('Riz 25 kg', '15000'), isEmpty);
      expect(validateItemFields(' ', '15 000'), {'designation': 'required'});
      expect(validateItemFields('x' * 121, '10')['designation'], 'tooLong');
      expect(validateItemFields('A', '')['price'], 'required');
      expect(validateItemFields('A', '0')['price'], 'invalid');
      expect(validateItemFields('A', '1,5')['price'], 'invalid');
    });

    test('ItemChanges sends only what is set', () {
      expect(const ItemChanges(available: false).toJson(currency: 'XAF'), {'available': false});
      expect(const ItemChanges(designation: 'B', price: 5).toJson(currency: 'XAF'), {
        'designation': 'B',
        'price': {'amount': 5, 'currency': 'XAF'},
      });
      expect(const ItemChanges().isEmpty, isTrue);
    });
  });

  test('MyOffer reads the type (OP-63): isGood only for Bien', () {
    MyOffer from(Object? type) => MyOffer.fromJson({'id': 'o', 'type': type});
    expect(from('Bien').isGood, isTrue);
    expect(from('Service').isGood, isFalse);
    expect(from(null).isGood, isFalse);
  });

  group('HttpMyOffersRepository items', () {
    test('fetchItems reads items of EP-037; absent items = empty', () async {
      final log = <http.Request>[];
      final repo = HttpMyOffersRepository(apiWith(
          (r) async => json({
                'offer': {'id': 'o1'},
                'items': [
                  {
                    'id': 'i1',
                    'designation': 'Riz',
                    'price': {'amount': 500, 'currency': 'XAF'},
                    'available': true
                  }
                ],
              }),
          log));
      final items = await repo.fetchItems('o1');
      expect(log.single.url.path, '/api/v1/offers/o1');
      expect(items.single.designation, 'Riz');
      expect(await HttpMyOffersRepository(apiWith((r) async => json({'offer': {}}), [])).fetchItems('o'), isEmpty);
    });

    test('EP-031 POST items, EP-032 PATCH only the changes', () async {
      final log = <http.Request>[];
      final repo = HttpMyOffersRepository(apiWith((r) async => json({'id': 'i'}, 201), log));
      await repo.addItem('o 1', designation: 'Riz', price: 500, available: true, currency: 'XAF');
      expect(log[0].method, 'POST');
      expect(log[0].url.path, '/api/v1/offers/o%201/items');
      expect(jsonDecode(log[0].body), {
        'designation': 'Riz',
        'price': {'amount': 500, 'currency': 'XAF'},
        'available': true,
      });

      await repo.updateItem('o1', 'i/2', const ItemChanges(available: false), currency: 'XAF');
      expect(log[1].method, 'PATCH');
      expect(log[1].url.path, '/api/v1/offers/o1/items/i%2F2');
      expect(jsonDecode(log[1].body), {'available': false});
    });

    test('OFFER_NOT_A_GOOD reaches the caller', () async {
      final repo = HttpMyOffersRepository(apiWith(
          (r) async => http.Response(jsonEncode({'code': 'OFFER_NOT_A_GOOD'}), 422, headers: {'content-type': 'application/problem+json'}), []));
      await expectLater(
        repo.addItem('o', designation: 'A', price: 1, available: true, currency: 'XAF'),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', 'OFFER_NOT_A_GOOD')),
      );
    });
  });

  group('OfferItemsController', () {
    test('load lists the items; a failure is shown', () async {
      final s = StubMyOffers()
        ..itemsByOffer = {
          'o1': [item('i1', 'Riz')]
        };
      final c = OfferItemsController(s, 'o1');
      await c.load();
      expect(c.items.single.designation, 'Riz');
      expect(c.status, ItemsStatus.ready);

      s.itemsError = const NetworkException();
      await c.load();
      expect(c.status, ItemsStatus.error);
      expect(c.failure?.code, 'NETWORK');
    });

    test('add validates locally, then creates and reloads', () async {
      final s = StubMyOffers()..itemsByOffer = {'o1': []};
      final c = OfferItemsController(s, 'o1');
      await c.load();
      expect(await c.add(designation: '', priceText: '10', available: true), isFalse);
      expect(c.issues['designation'], 'required');
      expect(s.addedItems, isEmpty);

      expect(await c.add(designation: ' Riz ', priceText: '1 500', available: true), isTrue);
      expect(s.addedItems.single, (offerId: 'o1', designation: 'Riz', price: 1500, available: true));
      expect(c.items.single.designation, 'Riz'); // reloaded
    });

    test('a refusal keeps the sheet data and reports the code', () async {
      final s = StubMyOffers()
        ..itemsByOffer = {'o1': []}
        ..itemError = ApiException(status: 422, code: 'OFFER_NOT_A_GOOD');
      final c = OfferItemsController(s, 'o1');
      await c.load();
      expect(await c.add(designation: 'Riz', priceText: '10', available: true), isFalse);
      expect(c.itemFailure?.code, 'OFFER_NOT_A_GOOD');
    });

    test('edit sends only the changed fields; nothing changed = no call', () async {
      final s = StubMyOffers()
        ..itemsByOffer = {
          'o1': [item('i1', 'Riz', price: 500)]
        };
      final c = OfferItemsController(s, 'o1');
      await c.load();
      final original = c.items.single;
      expect(await c.edit(original, designation: 'Riz', priceText: '500'), isTrue);
      expect(s.itemUpdates, isEmpty);
      expect(await c.edit(original, designation: 'Riz blanc', priceText: '500'), isTrue);
      expect(s.itemUpdates.single.changes.toJson(currency: 'XAF'), {'designation': 'Riz blanc'});
      expect(c.items.single.designation, 'Riz blanc');
    });

    test('setAvailable updates the row; a refusal puts it back', () async {
      final s = StubMyOffers()
        ..itemsByOffer = {
          'o1': [item('i1', 'Riz')]
        };
      final c = OfferItemsController(s, 'o1');
      await c.load();
      expect(await c.setAvailable('i1', false), isTrue);
      expect(c.items.single.available, isFalse);
      expect(s.itemUpdates.single.changes.toJson(currency: 'XAF'), {'available': false});

      s.itemError = ApiException(status: 500, code: 'UNKNOWN');
      expect(await c.setAvailable('i1', true), isFalse);
      expect(c.items.single.available, isFalse);
      expect(c.actionFailure?.code, 'UNKNOWN');
    });
  });

  group('OfferItemsPage', () {
    Future<StubMyOffers> pump(WidgetTester tester, {List<OfferItem> items = const []}) async {
      tester.view.physicalSize = const Size(800, 2400);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final s = StubMyOffers()
        ..itemsByOffer = {
          'o1': [...items]
        };
      await tester.pumpWidget(MaterialApp(
        theme: AppTheme.light(),
        home: OfferItemsPage(
          repository: s,
          offer: offer('o1', OfferStatus.draft, title: 'Épicerie'),
        ),
      ));
      await tester.pumpAndSettle();
      return s;
    }

    testWidgets('empty state, then add an item through the sheet', (tester) async {
      final s = await pump(tester);
      expect(find.text(Strings.t('offers.items.empty')), findsOneWidget);

      await tester.tap(find.byKey(const Key('item-add')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('item-designation')), 'Sac de riz');
      await tester.enterText(find.byKey(const Key('item-price')), '15000');
      await tester.tap(find.byKey(const Key('item-save')));
      await tester.pumpAndSettle();

      expect(s.addedItems.single.designation, 'Sac de riz');
      expect(s.addedItems.single.price, 15000);
      expect(find.text('Sac de riz'), findsOneWidget);
      expect(find.byKey(const Key('item-save')), findsNothing); // sheet closed
    });

    testWidgets('the sheet marks invalid fields and sends nothing', (tester) async {
      final s = await pump(tester);
      await tester.tap(find.byKey(const Key('item-add')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('item-save')));
      await tester.pumpAndSettle();
      expect(s.addedItems, isEmpty);
      expect(find.text(Strings.t('offers.items.errors.designation.required')), findsOneWidget);
      expect(find.text(Strings.t('offers.items.errors.price.required')), findsOneWidget);
    });

    testWidgets('availability switch calls EP-032', (tester) async {
      final s = await pump(tester, items: [item('i1', 'Riz')]);
      await tester.tap(find.byKey(const Key('item-available-i1')));
      await tester.pumpAndSettle();
      expect(s.itemUpdates.single.changes.toJson(currency: 'XAF'), {'available': false});
      expect(tester.widget<Switch>(find.byKey(const Key('item-available-i1'))).value, isFalse);
    });

    testWidgets('tapping an item edits its name', (tester) async {
      final s = await pump(tester, items: [item('i1', 'Riz', price: 500)]);
      await tester.tap(find.byKey(const Key('item-edit-i1')));
      await tester.pumpAndSettle();
      expect(tester.widget<TextField>(find.byKey(const Key('item-designation'))).controller!.text, 'Riz');
      await tester.enterText(find.byKey(const Key('item-designation')), 'Riz blanc');
      await tester.tap(find.byKey(const Key('item-save')));
      await tester.pumpAndSettle();
      expect(s.itemUpdates.single.changes.toJson(currency: 'XAF'), {'designation': 'Riz blanc'});
    });

    testWidgets('a server refusal shows its message in the sheet', (tester) async {
      final s = await pump(tester);
      s.itemError = ApiException(status: 422, code: 'OFFER_NOT_A_GOOD');
      await tester.tap(find.byKey(const Key('item-add')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('item-designation')), 'A');
      await tester.enterText(find.byKey(const Key('item-price')), '10');
      await tester.tap(find.byKey(const Key('item-save')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.error('OFFER_NOT_A_GOOD')), findsOneWidget);
      expect(find.byKey(const Key('item-save')), findsOneWidget);
    });
  });
}
