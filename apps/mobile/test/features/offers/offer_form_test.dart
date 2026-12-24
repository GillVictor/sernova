import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/data/http_catalog_repository.dart';
import 'package:servnova_mobile/features/catalog/domain/attribute_definition.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/offers/data/my_offers_repository.dart';
import 'package:servnova_mobile/features/offers/domain/offer_draft.dart';
import 'package:servnova_mobile/features/offers/presentation/offer_form_controller.dart';
import 'package:servnova_mobile/features/offers/presentation/offer_form_page.dart';

import '../../support/stub_catalog_repository.dart';
import '../provider/http_repositories_test.dart' show apiWith, json;
import 'my_offers_test.dart' show StubMyOffers;
import '../../support/snap.dart';

const brand = AttributeDefinition(id: 'a1', name: 'Marque', valueType: AttributeValueType.text, required: true);
const power = AttributeDefinition(id: 'a2', name: 'Puissance', valueType: AttributeValueType.number);
const color = AttributeDefinition(id: 'a3', name: 'Couleur', valueType: AttributeValueType.list, options: ['Rouge', 'Bleu']);

OfferDraft draft({
  String? categoryId = 'c1',
  String title = 'Plombier',
  String description = 'Intervention rapide.',
  OfferType type = OfferType.service,
  PricingMode pricing = PricingMode.fixed,
  String price = '15000',
  String fee = '',
  Set<HandoverMode> handover = const {},
  Map<String, String> attributes = const {},
}) =>
    OfferDraft(
      categoryId: categoryId,
      title: title,
      description: description,
      type: type,
      pricingMode: pricing,
      priceText: price,
      deliveryFeeText: fee,
      handoverModes: handover,
      attributes: attributes,
    );

const leaf = CategoryNode(id: 'c1', name: 'Plomberie');
const tree = [
  CategoryNode(id: 'root', name: 'Maison', children: [leaf]),
];

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('validateOfferDraft', () {
    test('a complete service passes', () {
      expect(validateOfferDraft(draft(), const []), isEmpty);
    });

    test('required texts, lengths and category', () {
      final v = validateOfferDraft(draft(categoryId: null, title: ' ', description: 'x' * 2001), const []);
      expect(v, {'category': 'required', 'title': 'required', 'description': 'tooLong'});
      expect(validateOfferDraft(draft(title: 'x' * 121), const [])['title'], 'tooLong');
    });

    test('price: required and > 0 for Fixe and Horaire, ignored for SurDevis', () {
      expect(validateOfferDraft(draft(price: ''), const [])['price'], 'required');
      expect(validateOfferDraft(draft(price: '0'), const [])['price'], 'invalid');
      expect(validateOfferDraft(draft(price: '12,5'), const [])['price'], 'invalid');
      expect(validateOfferDraft(draft(pricing: PricingMode.hourly, price: ''), const [])['price'], 'required');
      expect(validateOfferDraft(draft(pricing: PricingMode.onQuote, price: ''), const []), isEmpty);
      expect(validateOfferDraft(draft(price: '15 000'), const []), isEmpty);
    });

    test('delivery fee only checked for goods, >= 0', () {
      expect(validateOfferDraft(draft(fee: 'abc'), const []), isEmpty);
      expect(validateOfferDraft(draft(type: OfferType.good, fee: 'abc'), const [])['deliveryFee'], 'invalid');
      expect(validateOfferDraft(draft(type: OfferType.good, fee: '0'), const []), isEmpty);
    });

    test('characteristics: required, number, list', () {
      final defs = [brand, power, color];
      final v = validateOfferDraft(draft(attributes: {'a2': 'beaucoup', 'a3': 'Vert'}), defs);
      expect(v, {'attr-a1': 'required', 'attr-a2': 'invalid', 'attr-a3': 'notInList'});
      expect(validateOfferDraft(draft(attributes: {'a1': 'Grohe', 'a2': '2,5', 'a3': 'Bleu'}), defs), isEmpty);
    });
  });

  group('offerDraftToJson', () {
    test('service: no delivery fields, empty characteristics left out', () {
      final j = offerDraftToJson(draft(attributes: {'a1': ' Grohe ', 'a2': ''}), currency: 'XAF');
      expect(j, {
        'categoryId': 'c1',
        'title': 'Plombier',
        'description': 'Intervention rapide.',
        'type': 'Service',
        'modality': 'ADomicile',
        'pricingMode': 'Fixe',
        'price': {'amount': 15000, 'currency': 'XAF'},
        'currency': 'XAF',
        'attributes': [
          {'definitionId': 'a1', 'value': 'Grohe'}
        ],
      });
    });

    test('good: fee and handover modes as amounts; quote: no price', () {
      final j = offerDraftToJson(
        draft(
          type: OfferType.good,
          pricing: PricingMode.onQuote,
          price: '',
          fee: '2 500',
          handover: {HandoverMode.sellerDelivery, HandoverMode.pickup},
        ),
        currency: 'XAF',
      );
      expect(j.containsKey('price'), isFalse);
      expect(j['deliveryFee'], {'amount': 2500, 'currency': 'XAF'});
      expect(j['handoverModes'], ['RetraitClient', 'LivraisonVendeur']);
      expect(j.containsKey('scope'), isFalse);
      expect(j['type'], 'Bien');
    });
  });

  test('defaultCurrencyFor: CFA franc zones, XAF when unknown (OP-62)', () {
    expect(defaultCurrencyFor('CG'), 'XAF');
    expect(defaultCurrencyFor('cm'), 'XAF');
    expect(defaultCurrencyFor('SN'), 'XOF');
    expect(defaultCurrencyFor('CI'), 'XOF');
    expect(defaultCurrencyFor('ZZ'), 'XAF');
  });

  group('AttributeDefinition', () {
    test('reads the assumed EP-022 item; options split on commas; unknown type tolerated', () {
      final d = AttributeDefinition.fromJson({
        'id': 'a',
        'name': 'Couleur',
        'valueType': 'Liste',
        'required': true,
        'options': 'Rouge, Bleu ,,',
      });
      expect(d.valueType, AttributeValueType.list);
      expect(d.required, isTrue);
      expect(d.options, ['Rouge', 'Bleu']);
      final u = AttributeDefinition.fromJson({'id': 'b', 'valueType': 'Date'});
      expect(u.valueType, AttributeValueType.unknown);
      expect(u.required, isFalse);
    });
  });

  group('repositories', () {
    test('EP-022: GET /categories/{id}/attributes', () async {
      final log = <http.Request>[];
      final repo = HttpCatalogRepository(apiWith(
          (r) async => json([
                {'id': 'a1', 'name': 'Marque', 'valueType': 'Texte', 'required': true}
              ]),
          log));
      final defs = await repo.fetchCategoryAttributes('c 1');
      expect(log.single.url.path, '/api/v1/categories/c%201/attributes');
      expect(defs.single.name, 'Marque');
      await expectLater(
        HttpCatalogRepository(apiWith((r) async => json({'x': 1}), [])).fetchCategoryAttributes('c'),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', 'UNKNOWN')),
      );
    });

    test('EP-026: POST /offers with the draft body; the 201 body is not read', () async {
      final log = <http.Request>[];
      final repo = HttpMyOffersRepository(apiWith((r) async => json({'id': 'o1'}, 201), log));
      await repo.createOffer(draft(), currency: 'XAF');
      expect(log.single.method, 'POST');
      expect(log.single.url.path, '/api/v1/offers');
      expect(jsonDecode(log.single.body)['categoryId'], 'c1');
      expect(jsonDecode(log.single.body)['price'], {'amount': 15000, 'currency': 'XAF'});
    });
  });

  group('OfferFormController', () {
    OfferFormController make(StubMyOffers offers, StubCatalogRepository catalog) =>
        OfferFormController(offers: offers, catalog: catalog, currency: 'XAF');

    test('a parent category is refused locally; a leaf loads its characteristics', () async {
      final catalog = StubCatalogRepository(categories: tree)
        ..attributes = {
          'c1': [brand]
        };
      final c = make(StubMyOffers(), catalog);
      await c.selectCategory(tree.first);
      expect(c.category, isNull);
      expect(c.categoryIssue, 'notLeaf');
      expect(catalog.attributeCalls, isEmpty);

      await c.selectCategory(leaf);
      expect(c.category?.id, 'c1');
      expect(c.categoryIssue, isNull);
      expect(c.definitions.single.name, 'Marque');
      expect(c.definitionsStatus, DefinitionsStatus.ready);
    });

    test('a failing EP-022 blocks the form and can be retried', () async {
      final catalog = StubCatalogRepository()..attributesError = const NetworkException();
      final c = make(StubMyOffers(), catalog);
      await c.selectCategory(leaf);
      expect(c.definitionsStatus, DefinitionsStatus.error);
      catalog.attributesError = null;
      catalog.attributes = {'c1': []};
      await c.reloadDefinitions();
      expect(c.definitionsStatus, DefinitionsStatus.ready);
    });

    test('submit with local errors does not call the server', () async {
      final offers = StubMyOffers();
      final c = make(
          offers,
          StubCatalogRepository()
            ..attributes = {
              'c1': [brand]
            });
      await c.selectCategory(leaf);
      expect(await c.submit(draft(title: '')), isFalse);
      expect(c.issues.keys, containsAll(['title', 'attr-a1']));
      expect(offers.created, isEmpty);
    });

    test('submit creates the draft offer once', () async {
      final offers = StubMyOffers();
      final c = make(offers, StubCatalogRepository()..attributes = {'c1': []});
      await c.selectCategory(leaf);
      expect(await c.submit(draft()), isTrue);
      expect(offers.created.single.title, 'Plombier');
      expect(offers.createdCurrency, 'XAF');
    });

    test('server refusals: field errors on fields, other codes as failure', () async {
      final offers = StubMyOffers()
        ..createError = ApiException(status: 422, code: 'VALIDATION_FAILED', fieldErrors: [FieldError(field: 'title', code: 'INVALID')]);
      final c = make(offers, StubCatalogRepository()..attributes = {'c1': []});
      await c.selectCategory(leaf);
      expect(await c.submit(draft()), isFalse);
      expect(c.issues['title'], 'INVALID');

      offers.createError = ApiException(status: 403, code: 'VERIFICATION_LEVEL_TOO_LOW');
      expect(await c.submit(draft()), isFalse);
      expect(c.failure?.code, 'VERIFICATION_LEVEL_TOO_LOW');

      offers.createError = ApiException(status: 422, code: 'CATEGORY_NOT_LEAF');
      await c.submit(draft());
      expect(c.categoryIssue, 'notLeaf');
    });
  });

  group('OfferFormPage', () {
    late StubMyOffers offers;
    late StubCatalogRepository catalog;

    Future<void> pump(WidgetTester tester) async {
      tester.view.physicalSize = const Size(800, 4000);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      offers = StubMyOffers();
      catalog = StubCatalogRepository(categories: tree)
        ..attributes = {
          'c1': [brand, color]
        };
      await tester.pumpWidget(MaterialApp(
        theme: AppTheme.light(),
        home: Builder(
          builder: (context) => Scaffold(
            body: TextButton(
              key: const Key('open'),
              onPressed: () => Navigator.of(context).push(MaterialPageRoute<bool>(
                builder: (_) => OfferFormPage(offers: offers, catalog: catalog),
              )),
              child: const Text('open'),
            ),
          ),
        ),
      ));
      await tester.tap(find.byKey(const Key('open')));
      await tester.pumpAndSettle();
    }

    Future<void> chooseCategory(WidgetTester tester) async {
      await tester.tap(find.byKey(const Key('offer-form-category')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('category-c1')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('categories-done')));
      await tester.pumpAndSettle();
    }

    testWidgets('fills the form, shows the characteristics of the category and creates the draft', (tester) async {
      await pump(tester);
      await chooseCategory(tester);
      expect(find.byKey(const Key('offer-form-attr-a1')), findsOneWidget);
      expect(find.byKey(const Key('offer-form-attr-a3')), findsOneWidget);

      await tester.enterText(find.byKey(const Key('offer-form-title')), 'Dépannage');
      await tester.enterText(find.byKey(const Key('offer-form-description')), 'Fuites et robinets.');
      await tester.enterText(find.byKey(const Key('offer-form-price')), '15000');
      await tester.enterText(find.byKey(const Key('offer-form-attr-a1')), 'Grohe');
      await snap(tester, 'D05-offre', height: 1500);
      await tester.ensureVisible(find.byKey(const Key('offer-form-submit')));
      await tester.tap(find.byKey(const Key('offer-form-submit')));
      await tester.pumpAndSettle();

      final d = offers.created.single;
      expect(d.categoryId, 'c1');
      expect(d.title, 'Dépannage');
      expect(d.priceText, '15000');
      expect(d.attributes, {'a1': 'Grohe'});
      expect(find.byKey(const Key('offer-form-submit')), findsNothing); // page closed
    });

    testWidgets('submitting an empty form marks the fields and sends nothing', (tester) async {
      await pump(tester);
      await tester.ensureVisible(find.byKey(const Key('offer-form-submit')));
      await tester.tap(find.byKey(const Key('offer-form-submit')));
      await tester.pumpAndSettle();
      expect(offers.created, isEmpty);
      expect(find.text(Strings.t('offers.form.errors.category.required')), findsOneWidget);
      expect(find.text(Strings.t('offers.form.errors.title.required')), findsOneWidget);
    });

    testWidgets('goods show delivery fields; quote hides the price', (tester) async {
      await pump(tester);
      expect(find.byKey(const Key('offer-form-delivery-fee')), findsNothing);
      await tester.ensureVisible(find.byKey(const Key('offer-form-type-Bien')));
      await tester.tap(find.byKey(const Key('offer-form-type-Bien')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-form-delivery-fee')), findsOneWidget);
      expect(find.byKey(const Key('offer-form-handover-RetraitClient')), findsOneWidget);

      await tester.ensureVisible(find.byKey(const Key('offer-form-pricing-SurDevis')));
      await tester.tap(find.byKey(const Key('offer-form-pricing-SurDevis')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('offer-form-price')), findsNothing);
    });

    testWidgets('a parent category is refused with a message', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('offer-form-category')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('category-root')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('categories-done')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('offers.form.errors.category.notLeaf')), findsOneWidget);
    });
  });
}
