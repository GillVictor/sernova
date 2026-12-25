import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/orders/data/fake_order_repository.dart';
import 'package:servnova_mobile/features/orders/domain/order_models.dart';
import 'package:servnova_mobile/features/orders/domain/quote_models.dart';
import 'package:servnova_mobile/features/orders/presentation/order_detail_page.dart';
import 'package:servnova_mobile/features/orders/presentation/prestation_page.dart';
import 'package:servnova_mobile/features/requests/domain/request_models.dart';
import 'package:servnova_mobile/features/requests/presentation/proposal_sheet.dart';

import '../../support/snap.dart';

final _now = DateTime.utc(2026, 12, 25, 9);
const _lines = [
  QuoteLineInput(designation: 'Joint', quantity: 2, unitPrice: 1500),
  QuoteLineInput(designation: 'Siphon en PVC', quantity: 1, unitPrice: 4000),
];

/// The quote of tools and materials (D91): in the terms, in a proposal, and
/// the supplementary quotes of a prestation.
void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  Future<void> pump(WidgetTester tester, Widget page) async {
    tester.view.physicalSize = const Size(390 * 3, 2400 * 3);
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(MaterialApp(theme: AppTheme.light(), home: page));
    await tester.pumpAndSettle();
  }

  Future<void> tap(WidgetTester tester, String key) async {
    await tester.ensureVisible(find.byKey(Key(key)));
    await tester.tap(find.byKey(Key(key)));
    await tester.pumpAndSettle();
  }

  Future<void> line(WidgetTester tester, int i, String designation, String quantity, String price) async {
    await tester.enterText(find.byKey(Key('quote-designation-$i')), designation);
    await tester.enterText(find.byKey(Key('quote-quantity-$i')), quantity);
    await tester.enterText(find.byKey(Key('quote-price-$i')), price);
    await tester.pumpAndSettle();
  }

  testWidgets('the provider details the articles; the deposit stays under their total', (tester) async {
    final orders = FakeOrderRepository(now: () => _now);
    String? opened;
    await pump(
        tester,
        OrderDetailPage(
            orders: orders, orderId: 'o1', now: () => _now, onOpenPrestation: (id, {bool replace = false}) => opened = id));
    await tap(tester, 'order-accept');
    await tester.enterText(find.byKey(const Key('terms-price')), '15000');
    await tester.enterText(find.byKey(const Key('terms-deposit')), '8000');
    await tap(tester, 'quote-add');
    await line(tester, 0, 'Joint', '2', '1500');
    await tap(tester, 'quote-add');
    await tester.enterText(find.byKey(const Key('quote-designation-1')), 'Siphon en PVC');
    await tap(tester, 'terms-submit');
    expect(find.text(Strings.t('quote.invalidLine')), findsOneWidget);

    await tester.enterText(find.byKey(const Key('quote-price-1')), '4000');
    await tap(tester, 'terms-submit');
    expect(find.text(Strings.t('errors.DEPOSIT_EXCEEDS_QUOTE')), findsOneWidget);
    await snap(tester, 'D91a-conditions-devis', height: 1250);

    await tester.enterText(find.byKey(const Key('terms-price')), '6000');
    await tester.enterText(find.byKey(const Key('terms-deposit')), '5000');
    await tap(tester, 'terms-submit');
    expect(find.text(Strings.t('errors.QUOTE_EXCEEDS_PRICE')), findsOneWidget);

    await tester.enterText(find.byKey(const Key('terms-price')), '15000');
    await tester.enterText(find.byKey(const Key('terms-deposit')), '7000');
    await tap(tester, 'terms-submit');
    final terms = (await orders.getPrestation(opened!)).terms;
    expect(terms.quote!.total.amount, 7000);
    expect(terms.quote!.lines.map((l) => l.designation), ['Joint', 'Siphon en PVC']);
  });

  testWidgets('the client reads the articles, or that nothing details the deposit', (tester) async {
    const deposit = Money(amount: 5000, currency: 'XAF');
    final orders = FakeOrderRepository(now: () => _now);
    final detailed = orders.seedPrestation(deposit: deposit, quote: Quote.of(_lines, 'XAF'));
    await pump(tester, PrestationPage(orders: orders, prestationId: detailed.id, now: () => _now));
    expect(find.text('Siphon en PVC'), findsOneWidget);
    expect(find.text(const Money(amount: 7000, currency: 'XAF').format()), findsOneWidget);
    expect(find.text(Strings.t('quote.noneForDeposit')), findsNothing);
    await snap(tester, 'D91b-client-conditions', height: 1100);

    final bare = orders.seedPrestation(deposit: deposit);
    await pump(tester, PrestationPage(key: const Key('bare'), orders: orders, prestationId: bare.id, now: () => _now));
    expect(find.text(Strings.t('quote.noneForDeposit')), findsOneWidget);
  });

  testWidgets('the provider sends one supplementary quote at a time and can withdraw it', (tester) async {
    final orders = FakeOrderRepository(now: () => _now);
    final p = orders.seedPrestation(status: TransactionStatus.inProgress, role: 'provider');
    await pump(tester, PrestationPage(orders: orders, prestationId: p.id, now: () => _now));
    await tap(tester, 'quote-new');
    await tap(tester, 'quote-send');
    expect(find.text(Strings.t('quote.extra.reasonRequired')), findsOneWidget);
    await tester.enterText(find.byKey(const Key('quote-reason')), 'Le tuyau derrière le mur est percé.');
    await tap(tester, 'quote-send');
    expect(find.text(Strings.t('quote.extra.linesRequired')), findsOneWidget);
    await line(tester, 0, 'Tuyau 1 m', '3', '2000');
    await snap(tester, 'D91c-devis-complementaire');
    await tap(tester, 'quote-send');

    final sent = (await orders.getPrestation(p.id)).supplementaryQuotes.single;
    expect((sent.quote.total.amount, sent.status), (6000, QuoteStatus.pending));
    expect(find.byKey(const Key('quote-new')), findsNothing);
    expect(find.byKey(const Key('quote-accept')), findsNothing);
    await tap(tester, 'quote-withdraw');
    expect((await orders.getPrestation(p.id)).supplementaryQuotes.single.status, QuoteStatus.withdrawn);
    expect(find.byKey(const Key('quote-new')), findsOneWidget);
  });

  testWidgets('the client accepts after a confirmation, or refuses with a reason', (tester) async {
    final orders = FakeOrderRepository(now: () => _now, role: 'client');
    final p = orders.seedPrestation(status: TransactionStatus.inProgress);
    orders.seedQuote(p.id, reason: 'Le tuyau derrière le mur est percé.', lines: _lines);
    await pump(tester, PrestationPage(orders: orders, prestationId: p.id, now: () => _now));
    expect(find.byKey(const Key('quote-new')), findsNothing);
    await snap(tester, 'D91d-client-devis', height: 1250);
    await tap(tester, 'quote-accept');
    await tester.tap(find.text(Strings.t('common.cancel')));
    await tester.pumpAndSettle();
    expect((await orders.getPrestation(p.id)).supplementaryQuotes.single.status, QuoteStatus.pending);
    await tap(tester, 'quote-accept');
    await tap(tester, 'quote-accept-confirm');
    expect((await orders.getPrestation(p.id)).supplementaryQuotes.single.status, QuoteStatus.accepted);

    orders.seedQuote(p.id, reason: 'Colle', lines: _lines);
    await pump(tester, PrestationPage(key: const Key('again'), orders: orders, prestationId: p.id, now: () => _now));
    await tap(tester, 'quote-refuse');
    await tester.enterText(find.byKey(const Key('reason-field')), 'Trop cher');
    await tap(tester, 'reason-send');
    expect(find.text(Strings.t('quote.extra.refusal', params: {'reason': 'Trop cher'})), findsOneWidget);
  });

  testWidgets('a proposal keeps its quote when edited, and an emptied one is sent as removed', (tester) async {
    ProposalInput? sent;
    final current = Proposal(
      id: 'p1',
      requestId: 'q1',
      requestTitle: 'Fuite',
      price: const Money(amount: 15000, currency: 'XAF'),
      status: ProposalStatus.active,
      createdAt: _now,
      quote: Quote.of(_lines, 'XAF'),
    );
    await pump(
      tester,
      Scaffold(
        body: Builder(
          builder: (context) => TextButton(
            key: const Key('open'),
            onPressed: () async => sent = await showModalBottomSheet<ProposalInput>(
              context: context,
              isScrollControlled: true,
              builder: (_) => ProposalSheet(currency: 'XAF', current: current, now: () => _now),
            ),
            child: const Text('open'),
          ),
        ),
      ),
    );
    await tap(tester, 'open');
    await tap(tester, 'proposal-submit');
    expect(sent!.toJson()['quote'], [
      {'designation': 'Joint', 'quantity': 2, 'unitPrice': {'amount': 1500}},
      {'designation': 'Siphon en PVC', 'quantity': 1, 'unitPrice': {'amount': 4000}},
    ]);
    await tap(tester, 'open');
    await tap(tester, 'quote-remove-1');
    await tap(tester, 'quote-remove-0');
    await tap(tester, 'proposal-submit');
    expect(sent!.toJson()['quote'], isEmpty);
  });

  test('the prestation reads its quotes from the contract', () {
    final p = Prestation.fromJson({
      'id': 'p',
      'status': 'EnCours',
      'role': 'provider',
      'terms': {
        'price': {'amount': 15000, 'currency': 'XAF'},
        'quote': {
          'lines': [
            {'designation': 'Joint', 'quantity': 2, 'unitPrice': {'amount': 1500, 'currency': 'XAF'}, 'total': {'amount': 3000, 'currency': 'XAF'}},
          ],
          'total': {'amount': 3000, 'currency': 'XAF'},
        },
      },
      'supplementaryQuotes': [
        {
          'id': 'd', 'reason': 'Tuyau', 'status': 'EnAttente', 'createdAt': '2026-12-25T09:00:00Z',
          'lines': <Object>[],
          'total': {'amount': 6000, 'currency': 'XAF'},
        },
      ],
    });
    expect(p.terms.quote!.lines.single.total.amount, 3000);
    expect(p.supplementaryQuotes.single.quote.total.amount, 6000);
    expect(p.canSendQuote, isFalse);
  });
}
