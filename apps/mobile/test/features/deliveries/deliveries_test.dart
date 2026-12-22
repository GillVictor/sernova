import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/features/account/domain/account_summary.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/deliveries/data/delivery_repository.dart';
import 'package:servnova_mobile/features/deliveries/domain/delivery_models.dart';
import 'package:servnova_mobile/features/deliveries/presentation/courier_deliveries_page.dart';
import 'package:servnova_mobile/features/deliveries/presentation/delivery_detail_page.dart';
import 'package:servnova_mobile/features/deliveries/presentation/prestation_delivery_card.dart';
import 'package:servnova_mobile/features/orders/data/fake_order_repository.dart';
import 'package:servnova_mobile/features/orders/domain/order_models.dart';
import 'package:servnova_mobile/features/orders/presentation/order_form_page.dart';
import 'package:servnova_mobile/features/payments/data/fake_payment_repository.dart';
import 'package:servnova_mobile/features/payments/domain/payment_models.dart';
import 'package:servnova_mobile/features/payments/presentation/payment_page.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';
import 'package:servnova_mobile/shell/app_role.dart';
import 'package:servnova_mobile/shell/shell_controller.dart';

import '../../support/stub_catalog_repository.dart';
import '../../support/stub_space.dart';
import '../orders/order_screens_test.dart' show good, pump;
import '../payments/payment_test.dart' show paymentJson;
import '../provider/http_repositories_test.dart' show apiWith, json;
import '../../support/snap.dart';

Map<String, dynamic> _deliveryJson({String status = 'PriseEnCharge', String role = 'client'}) => {
      'id': 'd1',
      'prestationId': 'p1',
      'prestationReference': 'PR-2026-000042',
      'title': 'Lot de vaisselle',
      'status': status,
      'role': role,
      'pickupPoint': 'Boutique, avenue de la Paix',
      'pickupLocation': 'Poto-Poto, Brazzaville',
      'dropoffPoint': '12 rue Mbochi',
      'dropoffLocation': 'Bacongo, Brazzaville',
      'fee': {'amount': 1500, 'currency': 'XAF'},
      'expiresAt': '2026-12-20T12:00:00Z',
      'courierName': 'Paul L.',
      'sellerName': 'Démo Plomberie',
      'version': 2,
      'createdAt': '2026-12-20T09:00:00Z',
      'updatedAt': '2026-12-20T09:30:00Z',
    };

Prestation _prestation({required String role, String status = 'EnCours', Map<String, dynamic>? delivery}) => Prestation.fromJson({
      'id': 'p1',
      'reference': 'PR-2026-000042',
      'title': 'Lot de vaisselle',
      'status': status,
      'role': role,
      'terms': {
        'description': 'Quatre assiettes.',
        'price': {'amount': 2000, 'currency': 'XAF'},
        'handoverMode': 'LivraisonPlateforme',
        'deliveryFee': {'amount': 1500, 'currency': 'XAF'},
      },
      'version': 3,
      'delivery': delivery,
    });

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  test('the delivery schema reads the courier name and the hidden drop-off', () {
    final d = Delivery.fromJson({..._deliveryJson(status: 'EnAttenteLivreur', role: 'courier'), 'dropoffPoint': null, 'dropoffLocation': null});
    expect(d.status, DeliveryStatus.awaitingCourier);
    expect(d.isCourier, isTrue);
    expect(d.dropoffLabel, isNull);
    expect(d.fee, const Money(amount: 1500, currency: 'XAF'));
    expect(_prestation(role: 'client', delivery: _deliveryJson()).delivery?.courierName, 'Paul L.');
  });

  test('the HTTP repository calls the contract paths', () async {
    final log = <http.Request>[];
    final repo = HttpDeliveryRepository(apiWith((r) async {
      if (r.url.path.endsWith('/delivery-code')) return json({'code': '048213'});
      if (r.url.path.endsWith('/available')) {
        return json({
          'items': [_deliveryJson(status: 'EnAttenteLivreur', role: 'courier')],
          'nextCursor': null
        });
      }
      return json(_deliveryJson(role: r.url.path.contains('/ready') ? 'provider' : 'courier'));
    }, log));
    expect(await repo.code('p1'), '048213');
    expect((await repo.available()).single.status, DeliveryStatus.awaitingCourier);
    await repo.claim('d1');
    await repo.confirm('d1', '048213');
    await repo.ready('p1', pickupNote: '  Boutique  ');
    expect([
      for (final r in log) '${r.method} ${r.url.path}'
    ], [
      'GET /api/v1/prestations/p1/delivery-code',
      'GET /api/v1/deliveries/available',
      'POST /api/v1/deliveries/d1/claim',
      'POST /api/v1/deliveries/d1/confirm',
      'POST /api/v1/prestations/p1/ready',
    ]);
    expect(log[3].body, '{"code":"048213"}');
    expect(log[4].body, '{"pickupNote":"Boutique"}');
  });

  test('an active courier profile adds the courier role', () async {
    final space = StubSpace()
      ..account = const AccountSummary(displayName: 'Paul L.', providerStatus: ProviderStatus.unknown, courierStatus: ProviderStatus.active);
    final c = ShellController(account: space, preferredRole: AppRole.courier);
    await c.load();
    expect(c.roles, [AppRole.client, AppRole.courier]);
    expect(c.role, AppRole.courier);
    c.selectRole(AppRole.provider); // not held: ignored
    expect(c.role, AppRole.courier);
    c.dispose();
  });

  testWidgets('the order form offers the delivery by ServNova with its fee', (tester) async {
    final offer = OfferDetail(
      offer: good().offer,
      description: good().description,
      provider: good().provider,
      type: 'Bien',
      items: good().items,
      handoverModes: const ['RetraitClient', 'LivraisonPlateforme'],
      platformDeliveryFee: const Money(amount: 1500, currency: 'XAF'),
    );
    final orders = FakeOrderRepository();
    await pump(tester, OrderFormPage(offer: offer, orders: orders, catalog: StubCatalogRepository(), countryCode: 'CG', idempotencyKey: 'k1'));
    await tester.tap(find.byKey(const Key('order-item-plus-i1')));
    await tester.tap(find.byKey(const Key('order-handover-LivraisonPlateforme')));
    await tester.pumpAndSettle();
    // 500 + 1 500: the fee shows on the option and in the summary.
    expect(find.text(const Money(amount: 1500, currency: 'XAF').format()), findsNWidgets(2));
    // The total (500 + 1 500), and the price of the unavailable "Plat".
    expect(find.text(const Money(amount: 2000, currency: 'XAF').format()), findsNWidgets(2));
  });

  testWidgets('the courier takes, picks up, delivers and confirms with the code', (tester) async {
    final repo = FakeDeliveryRepository();
    final first = (await repo.available()).single;
    await pump(tester, DeliveryDetailPage(deliveries: repo, delivery: first));
    // Before taking it, the courier sees the district, not the street.
    expect(find.text('Bacongo, Brazzaville'), findsOneWidget);
    await snap(tester, 'D18b-livraison-detail');

    for (final step in ['awaitingCourier', 'claimed', 'pickedUp']) {
      await tester.tap(find.byKey(Key('delivery-action-$step')));
      await tester.pumpAndSettle();
    }
    expect(find.text('12 rue Mbochi, Bacongo, Brazzaville'), findsOneWidget);

    await tester.tap(find.byKey(const Key('delivery-action-delivered')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('delivery-code-field')), '111111');
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('delivery-code-submit')));
    await tester.pumpAndSettle();
    expect(find.text(Strings.t('errors.INVALID_CODE')), findsOneWidget);
    expect(find.text('4'), findsOneWidget); // attempts left

    await tester.tap(find.byKey(const Key('delivery-action-delivered')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('delivery-code-field')), FakeDeliveryRepository.handoverCode);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('delivery-code-submit')));
    await tester.pumpAndSettle();
    expect(find.text(Strings.t('deliveries.status.confirmed')), findsOneWidget);
    expect(find.byKey(const Key('delivery-action-confirmed')), findsNothing);
  });

  testWidgets('the courier sees the deliveries available in the zone', (tester) async {
    final repo = FakeDeliveryRepository();
    await pump(tester, CourierDeliveriesPage(deliveries: repo, list: CourierList.available, onOpen: (_, __) async {}));
    expect(find.text('Bacongo, Brazzaville'), findsWidgets);
    await snap(tester, 'D18a-livraisons-disponibles');
  });

  testWidgets('the courier lists say honestly when there is nothing', (tester) async {
    final repo = FakeDeliveryRepository(deliveries: []);
    await pump(tester, CourierDeliveriesPage(deliveries: repo, list: CourierList.available, onOpen: (_, __) async {}));
    expect(find.text(Strings.t('deliveries.available.empty')), findsOneWidget);
  });

  testWidgets('the seller declares the article ready, the client reads the code', (tester) async {
    final repo = FakeDeliveryRepository(deliveries: []);
    var reloads = 0;
    await pump(
        tester,
        Scaffold(
            body: PrestationDeliveryCard(
                prestation: _prestation(role: 'provider'), delivery: null, deliveries: repo, onChanged: () async => reloads++)));
    await tester.tap(find.byKey(const Key('delivery-ready')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('delivery-pickup-note')), 'Boutique');
    await tester.tap(find.byKey(const Key('delivery-ready-submit')));
    await tester.pumpAndSettle();
    expect(reloads, 1);
    expect(await repo.available(), hasLength(1));

    final delivery = Delivery.fromJson(_deliveryJson());
    await pump(
        tester,
        Scaffold(
            body: PrestationDeliveryCard(
                prestation: _prestation(role: 'client', delivery: _deliveryJson()), delivery: delivery, deliveries: repo, onChanged: () async {})));
    expect(find.byKey(const Key('delivery-ready')), findsNothing);
    expect(find.text('Paul L.'), findsOneWidget);
    await tester.tap(find.byKey(const Key('delivery-show-code')));
    await tester.pumpAndSettle();
    expect(find.text(FakeDeliveryRepository.handoverCode), findsOneWidget);
    await snap(tester, 'D19-remise-code');
  });

  testWidgets('the client pays the courier in cash: no Mobile Money number is ever shown', (tester) async {
    final payment = Payment.fromJson({...paymentJson(), 'nature': 'FraisLivraison', 'payeeAccount': null, 'counterpartName': 'Livreur Démo'});
    await pump(tester, PaymentPage(payments: FakePaymentRepository(), payment: payment, title: 'Lot de vaisselle'));
    expect(find.text(Strings.t('payments.titlePayCourier')), findsOneWidget);
    expect(find.byKey(const Key('pay-cash')), findsOneWidget);
    expect(find.byKey(const Key('pay-mtn')), findsNothing);
  });
}
