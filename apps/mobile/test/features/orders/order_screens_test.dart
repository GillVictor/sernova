import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/orders/data/fake_order_repository.dart';
import 'package:servnova_mobile/features/orders/domain/order_models.dart';
import 'package:servnova_mobile/features/orders/presentation/order_detail_page.dart';
import 'package:servnova_mobile/features/orders/presentation/order_form_page.dart';
import 'package:servnova_mobile/features/orders/presentation/orders_page.dart';
import 'package:servnova_mobile/features/orders/presentation/prestation_page.dart';

import '../../support/snap.dart';
import '../../support/stub_catalog_repository.dart';

final _now = DateTime.utc(2026, 12, 18, 9);

const _provider = ProviderSummary(id: 'pr1', businessName: 'Démo Plomberie', level: VerificationLevel.n1, city: 'Brazzaville');

OfferDetail service() => const OfferDetail(
      offer: OfferSummary(
          id: 'off1',
          title: 'Réparation de fuite',
          pricingMode: PricingMode.fixed,
          modality: Modality.atHome,
          price: Money(amount: 15000, currency: 'XAF')),
      description: 'Intervention rapide.',
      provider: _provider,
    );

OfferDetail good() => const OfferDetail(
      offer: OfferSummary(
          id: 'off2',
          title: 'Lot de vaisselle',
          pricingMode: PricingMode.fixed,
          modality: Modality.onSite,
          price: Money(amount: 5000, currency: 'XAF')),
      description: 'Assiettes.',
      provider: _provider,
      type: 'Bien',
      handoverModes: ['RetraitClient', 'LivraisonVendeur'],
      deliveryFee: Money(amount: 1000, currency: 'XAF'),
      items: [
        OfferItem(id: 'i1', designation: 'Assiette', price: Money(amount: 500, currency: 'XAF'), available: true),
        OfferItem(id: 'i2', designation: 'Plat', price: Money(amount: 2000, currency: 'XAF'), available: false),
      ],
    );

Future<void> pump(WidgetTester tester, Widget page) async {
  tester.view.physicalSize = const Size(900, 2400);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(MaterialApp(theme: AppTheme.light(), home: page));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('order form (EP-051)', () {
    testWidgets('a sale needs an article; the total adds the seller delivery fee', (tester) async {
      final orders = FakeOrderRepository(now: () => _now);
      await pump(tester, OrderFormPage(offer: good(), orders: orders, catalog: StubCatalogRepository(), countryCode: 'CG', idempotencyKey: 'k1'));

      expect(find.text('Indisponible'), findsOneWidget);
      await tester.tap(find.byKey(const Key('order-submit')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('orders.form.chooseItem')), findsOneWidget);
      expect(orders.created, isEmpty);

      await tester.tap(find.byKey(const Key('order-item-plus-i1')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('order-item-plus-i1')));
      await tester.tap(find.byKey(const Key('order-handover-LivraisonVendeur')));
      await tester.pumpAndSettle();
      await snap(tester, 'D09-commander', height: 1300);
      // 2 × 500 + 1 000 (the unavailable "Plat" also costs 2 000)
      expect(find.text(const Money(amount: 2000, currency: 'XAF').format()), findsNWidgets(2));
      // The seller brings the goods: the address is now asked.
      await tester.tap(find.byKey(const Key('order-submit')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('errors.ADDRESS_REQUIRED')), findsOneWidget);

      await tester.tap(find.byKey(const Key('order-handover-RetraitClient')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('order-submit')));
      await tester.pumpAndSettle();
      final sent = orders.created.single;
      expect(sent.key, 'k1');
      expect(sent.input.quantities, {'i1': 2});
      expect(sent.input.handover, Handover.pickup);
    });

    testWidgets('a service at home sends the address, the locality and the payment mode', (tester) async {
      final orders = FakeOrderRepository(now: () => _now);
      await pump(
          tester,
          OrderFormPage(
              offer: service(),
              orders: orders,
              catalog: StubCatalogRepository(locations: [const LocationSuggestion(id: 'l1', city: 'Brazzaville', district: 'Bacongo')]),
              countryCode: 'CG',
              idempotencyKey: 'k2'));

      expect(find.text(Strings.t('orders.form.priceOnAccept')), findsOneWidget);
      await tester.enterText(find.byKey(const Key('order-address')), '12 rue Mbochi');
      await tester.tap(find.byKey(const Key('order-location')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Brazzaville, Bacongo').last);
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('order-payment-MobileMoney')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('order-submit')));
      await tester.pumpAndSettle();

      final sent = orders.created.single.input;
      expect(sent.address, '12 rue Mbochi');
      expect(sent.locationId, isNotNull);
      expect(sent.paymentMode, PaymentMode.mobileMoney);
    });
  });

  group('order received (EP-052, EP-053)', () {
    testWidgets('the provider sees the deadline, accepts with terms and lands on the prestation', (tester) async {
      final orders = FakeOrderRepository(now: () => _now);
      String? opened;
      bool? replaced;
      await pump(
        tester,
        OrderDetailPage(
          orders: orders,
          orderId: 'o1',
          now: () => _now,
          onOpenPrestation: (id, {bool replace = false}) {
            opened = id;
            replaced = replace;
          },
        ),
      );
      expect(find.text(Strings.t('orders.detail.answerBefore', params: {'left': '23 h 41'})), findsOneWidget);
      expect(find.textContaining("l'adresse précise s'affiche après acceptation"), findsOneWidget);
      await snap(tester, 'D10-commande-recue', height: 1100);

      await tester.tap(find.byKey(const Key('order-accept')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('terms-price')), '15000');
      await tester.enterText(find.byKey(const Key('terms-deposit')), '20000');
      await tester.tap(find.byKey(const Key('terms-submit')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('orders.terms.invalidDeposit')), findsOneWidget);

      await tester.enterText(find.byKey(const Key('terms-deposit')), '');
      await tester.tap(find.byKey(const Key('terms-submit')));
      await tester.pumpAndSettle();
      expect(opened, isNotNull);
      expect(replaced, isTrue);
      expect((await orders.getPrestation(opened!)).terms.price.amount, 15000);
    });

    testWidgets('declining needs a reason', (tester) async {
      final orders = FakeOrderRepository(now: () => _now);
      await pump(tester, OrderDetailPage(orders: orders, orderId: 'o1', now: () => _now, onOpenPrestation: (_, {bool replace = false}) {}));
      await tester.tap(find.byKey(const Key('order-decline')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('reason-send')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('orders.reason.required')), findsOneWidget);
      await tester.enterText(find.byKey(const Key('reason-field')), 'Pas disponible');
      await tester.tap(find.byKey(const Key('reason-send')));
      await tester.pumpAndSettle();
      expect((await orders.getOrder('o1')).status, TransactionStatus.cancelled);
      expect(find.text('Annulée'), findsOneWidget);
    });
  });

  group('prestation follow-up', () {
    testWidgets('the client validates the terms, then sees it planned', (tester) async {
      final orders = FakeOrderRepository(now: () => _now);
      final p = orders.seedPrestation();
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, now: () => _now));

      expect(find.text('Conditions convenues'), findsOneWidget);
      await snap(tester, 'D11-suivi-prestation', height: 1300);
      expect(find.byKey(const Key('prestation-add-evidence')), findsNothing);
      await tester.tap(find.byKey(const Key('prestation-acceptTerms')));
      await tester.pumpAndSettle();
      expect((await orders.getPrestation(p.id)).status, TransactionStatus.scheduled);
      expect(find.text(Strings.t('orders.prestation.info.scheduledClient')), findsOneWidget);
      expect(find.byKey(const Key('prestation-revoke')), findsOneWidget);
    });

    testWidgets('the provider needs an evidence to complete, then the client can validate', (tester) async {
      final orders = FakeOrderRepository(now: () => _now);
      final p = orders.seedPrestation(status: TransactionStatus.inProgress, role: 'provider');
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, now: () => _now));

      await tester.tap(find.byKey(const Key('prestation-complete')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('errors.EVIDENCE_REQUIRED')), findsOneWidget);

      await tester.tap(find.byKey(const Key('prestation-add-evidence')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('evidence-url')), 'http://exemple.cg');
      await tester.tap(find.byKey(const Key('evidence-send')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('orders.evidence.urlInvalid')), findsOneWidget);
      await tester.enterText(find.byKey(const Key('evidence-url')), 'https://exemple.cg/photo');
      await tester.tap(find.byKey(const Key('evidence-send')));
      await tester.pumpAndSettle();
      expect(find.text('https://exemple.cg/photo'), findsOneWidget);
      await snap(tester, 'D16-statut-justificatifs', height: 1300);

      await tester.tap(find.byKey(const Key('prestation-complete')));
      await tester.pumpAndSettle();
      expect((await orders.getPrestation(p.id)).status, TransactionStatus.completed);
      expect(find.byKey(const Key('prestation-validate')), findsNothing); // the client validates, not the provider
    });
  });

  testWidgets('the orders tab shows an honest empty state for a new client', (tester) async {
    final orders = FakeOrderRepository(now: () => _now, role: 'provider');
    await pump(tester, OrdersPage(orders: orders, role: 'client', onOpen: (_) async {}));
    expect(find.text(Strings.t('orders.list.emptyClientOrders')), findsOneWidget);
    await tester.tap(find.byKey(const Key('orders-tab-prestations')));
    await tester.pumpAndSettle();
    expect(find.text(Strings.t('orders.list.emptyPrestations')), findsOneWidget);
  });
}
