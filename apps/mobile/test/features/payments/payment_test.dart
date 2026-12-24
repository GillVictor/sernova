import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/payments/data/fake_payment_repository.dart';
import 'package:servnova_mobile/features/payments/data/payment_repository.dart';
import 'package:servnova_mobile/features/payments/domain/payment_models.dart';
import 'package:servnova_mobile/features/payments/presentation/commissions_page.dart';
import 'package:servnova_mobile/features/payments/presentation/payment_page.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';

import '../provider/http_repositories_test.dart' show apiWith, json;
import '../../support/snap.dart';

/// A payment as the server sends it (schema payment).
Map<String, dynamic> paymentJson({String status = 'Attendu', String role = 'payer', Map<String, dynamic>? commission}) => {
      'id': 'pay1',
      'prestationId': 'p1',
      'prestationReference': 'SN-2026-000007',
      'nature': 'Acompte',
      'amount': {'amount': 8000, 'currency': 'XAF'},
      'status': status,
      'mode': status == 'Attendu' ? null : 'MobileMoney',
      'operator': status == 'Attendu' ? null : 'MTN',
      'role': role,
      'counterpartName': 'Nadège',
      'payeeAccount': role == 'payer' ? {'operator': 'MTN', 'number': '+242061234541', 'masked': false} : null,
      'declaredAt': status == 'Attendu' ? null : '2026-12-19T10:58:00Z',
      'confirmedAt': null,
      'notReceivedAt': null,
      'commission': commission,
      'version': 1,
      'createdAt': '2026-12-19T09:00:00Z',
      'updatedAt': '2026-12-19T09:00:00Z',
    };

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

  group('HTTP (EP-055 to EP-060, EP-121, EP-122)', () {
    test('a cash declaration sends the mode only, Mobile Money sends the operator', () async {
      final log = <http.Request>[];
      final repo = HttpPaymentRepository(apiWith((r) async => json(paymentJson(status: 'Declare')), log));
      await repo.declare('pay1', PayMode.cash, operator: MobileOperator.mtn);
      await repo.declare('pay1', PayMode.mobileMoney, operator: MobileOperator.airtel);
      expect(log[0].url.path, endsWith('/payments/pay1/declare'));
      expect(log[0].headers['Idempotency-Key'], isNotEmpty);
      expect(jsonDecode(log[0].body), {'mode': 'Especes'});
      expect(jsonDecode(log[1].body), {'mode': 'MobileMoney', 'operator': 'Airtel'});
    });

    test('the payments of a prestation and the commissions overview are read', () async {
      final log = <http.Request>[];
      final repo = HttpPaymentRepository(apiWith((r) async {
        if (r.url.path.endsWith('/payments')) return json([paymentJson()]);
        return json({
          'exemptionsUsed': 2,
          'exemptionsTotal': 2,
          'blocked': true,
          'mandate': {'id': null, 'status': 'NonDemande'},
          'items': [
            {
              'id': 'c1',
              'paymentId': 'pay1',
              'prestationId': 'p1',
              'prestationReference': 'SN-2026-000007',
              'base': {'amount': 5000, 'currency': 'XAF'},
              'rate': 5,
              'amount': {'amount': 250, 'currency': 'XAF'},
              'status': 'Due',
              'rank': 3,
              'dueAt': '2026-12-19T10:00:00Z',
              'settledAt': null,
              'lastCollection': {'attempt': 1, 'status': 'Echoue', 'cause': 'solde insuffisant', 'at': '2026-12-19T11:00:00Z'},
              'createdAt': '2026-12-19T10:00:00Z'
            },
          ],
          'nextCursor': null,
        });
      }, log));
      final payments = await repo.listForPrestation('p1');
      expect(payments.single.payeeAccount!.number, '+242061234541');
      expect(payments.single.needsMe, isTrue);
      final o = await repo.commissions(status: CommissionStatus.due);
      expect(log.last.url.queryParameters['status'], 'Due');
      expect(o.blocked, isTrue);
      expect(o.mandate.status, MandateStatus.none);
      expect(o.items.single.lastCollection!.cause, 'solde insuffisant');
      expect(o.totalDue.amount, 250);
    });
  });

  group('screens (mockups D20, D21, D23)', () {
    testWidgets('D20: the client chooses Mobile Money MTN, sees the number and declares', (tester) async {
      final repo = FakePaymentRepository();
      final p = repo.seed('p1');
      await pump(tester, PaymentPage(payments: repo, payment: p, title: 'Robe en wax'));
      expect(find.text('Montant dû à Atelier Nadège'), findsOneWidget);
      expect(find.textContaining('+242061234541'), findsOneWidget);
      expect(find.text('À déclarer'), findsOneWidget);
      await tester.tap(find.byKey(const Key('pay-mtn')));
      await tester.pumpAndSettle();
      await snap(tester, 'D20-regler', height: 1100);
      await tester.tap(find.byKey(const Key('payment-declare')));
      await tester.pumpAndSettle();
      final saved = (await repo.listForPrestation('p1')).single;
      expect(saved.status, PaymentStatus.declared);
      expect(saved.operator, MobileOperator.mtn);
      expect(find.text('En attente de confirmation'), findsOneWidget);
      expect(find.byKey(const Key('payment-declare')), findsNothing);
    });

    testWidgets('D21 then D23: the beneficiary confirms and sees the exempted commission', (tester) async {
      final repo = FakePaymentRepository();
      final p = repo.seed('p1', role: 'beneficiary', status: PaymentStatus.declared);
      var opened = false;
      await pump(tester, PaymentPage(payments: repo, payment: p, title: 'Robe en wax', onOpenCommissions: () => opened = true));
      expect(find.text('Jordan M. déclare avoir payé'), findsOneWidget);
      expect(find.text('Mobile Money MTN'), findsOneWidget);
      await snap(tester, 'D21-confirmer', height: 1100);
      await tester.tap(find.byKey(const Key('payment-confirm')));
      await tester.pumpAndSettle();
      await snap(tester, 'D23a-commission-paiement', height: 1100);
      expect(find.text('Calcul de la commission'), findsOneWidget);
      expect(find.text('Exonération (1re opération)'), findsOneWidget);
      expect(find.text('1 sur 2 utilisée'), findsOneWidget);
      expect(find.textContaining('400'), findsWidgets);
      await tester.tap(find.byKey(const Key('payment-open-commissions')));
      expect(opened, isTrue);
    });

    testWidgets('« Je n\'ai rien reçu » asks first, then the client must declare again', (tester) async {
      final repo = FakePaymentRepository();
      final p = repo.seed('p1', role: 'beneficiary', status: PaymentStatus.declared);
      await pump(tester, PaymentPage(payments: repo, payment: p, title: 'Robe en wax'));
      await tester.tap(find.byKey(const Key('payment-not-received')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('payment-not-received-sure')));
      await tester.pumpAndSettle();
      expect((await repo.listForPrestation('p1')).single.status, PaymentStatus.contested);
      expect(find.text('Signalé non reçu'), findsOneWidget);
    });

    testWidgets('my commissions: the third operation is due, the mandate is asked for', (tester) async {
      final repo = FakePaymentRepository();
      for (var i = 0; i < 3; i++) {
        await repo.confirm(repo.seed('p$i', role: 'beneficiary', status: PaymentStatus.declared).id);
      }
      await pump(tester, CommissionsPage(payments: repo));
      expect(find.textContaining('vous ne pouvez plus accepter de commande'), findsOneWidget);
      expect(find.text('2 sur 2 utilisées'), findsOneWidget);
      expect(find.text('Non demandé'), findsOneWidget);
      await snap(tester, 'D23b-mes-commissions', height: 1100);
      await tester.tap(find.byKey(const Key('mandate-request')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('mandate-phone')), '+242 06 123 45 67');
      await tester.tap(find.byKey(const Key('mandate-send')));
      await tester.pumpAndSettle();
      expect(find.text('En attente'), findsOneWidget);
      expect(find.text('06 ••• •• 67'), findsOneWidget);
      expect(find.byKey(const Key('mandate-request')), findsNothing);
    });
  });

  group('provider Mobile Money (EP-015)', () {
    const saved = ProviderProfile(businessName: 'Atelier', level: VerificationLevel.n0, status: ProviderStatus.active);
    ProfileDraft draft({String? op, String number = ''}) => ProfileDraft(
        businessName: 'Atelier',
        description: '',
        portfolioUrl: '',
        videoUrl: '',
        workLocation: null,
        mobileMoneyOperator: op,
        mobileMoneyNumber: number);

    test('operator and number go together, in international form', () {
      expect(validateProfileDraft(draft(number: '0612')), {'mobileMoneyNumber': 'phone'});
      expect(validateProfileDraft(draft(number: '+242 06 123 45 41')), {'mobileMoneyOperator': 'required'});
      expect(validateProfileDraft(draft(op: 'MTN')), {'mobileMoneyNumber': 'required'});
      expect(diffProfile(saved, draft(op: 'MTN', number: '+242 06 123 45 41')).values,
          {'mobileMoneyOperator': 'MTN', 'mobileMoneyNumber': '+242061234541'});
      expect(diffProfile(saved, draft()).isEmpty, isTrue);
    });
  });
}
