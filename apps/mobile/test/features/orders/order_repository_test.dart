import 'dart:convert';
import 'dart:math';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/files/picked_file.dart';
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/features/orders/data/order_repository.dart';
import 'package:servnova_mobile/features/orders/domain/order_models.dart';

import '../provider/http_repositories_test.dart' show apiWith, json;

Map<String, dynamic> orderJson({String status = 'EnAttente', String role = 'provider', String? address}) => {
      'id': 'o1',
      'reference': 'CMD-2026-000012',
      'offerId': 'off1',
      'title': 'Réparation de fuite',
      'status': status,
      'role': role,
      'counterpartName': 'Jordan M.',
      'lines': [],
      'linesTotal': null,
      'handoverMode': null,
      'address': address,
      'locationId': 'l1',
      'locationName': 'Bacongo',
      'desiredStart': '2026-12-19T10:00:00Z',
      'plannedPaymentMode': 'Especes',
      'details': 'Fuite',
      'expiresAt': '2026-12-20T09:00:00Z',
      'cancelledBy': null,
      'reason': null,
      'prestationId': null,
      'version': 1,
      'createdAt': '2026-12-18T09:00:00Z',
      'updatedAt': '2026-12-18T09:00:00Z',
    };

Map<String, dynamic> prestationJson({String status = 'EnAttenteDeValidation', String role = 'client'}) => {
      'id': 'p1',
      'reference': 'SN-2026-000007',
      'origin': 'Commande',
      'orderId': 'o1',
      'title': 'Réparation de fuite',
      'status': status,
      'role': role,
      'counterpartName': 'Démo Plomberie',
      'terms': {
        'description': 'Joint et siphon',
        'price': {'amount': 15000, 'currency': 'XAF'},
        'deposit': null,
        'delay': '2 h',
        'startsAt': '2026-12-19T10:30:00Z',
        'modality': 'ADomicile',
        'place': null,
        'handoverMode': null,
        'deliveryFee': null,
        'commissionRate': null,
      },
      'termsDeadline': '2026-12-20T09:00:00Z',
      'validationDeadline': null,
      'payments': [],
      'version': 1,
      'createdAt': '2026-12-18T09:00:00Z',
      'updatedAt': '2026-12-18T09:00:00Z',
    };

void main() {
  test('an order is sent to EP-051 with its Idempotency-Key and only the useful fields', () async {
    final log = <http.Request>[];
    final repo = HttpOrderRepository(apiWith((r) async => json(orderJson(role: 'client'), 201), log));
    final order = await repo.createOrder(
      'off1',
      OrderInput(
          paymentMode: PaymentMode.mobileMoney,
          address: ' 12 rue Mbochi ',
          locationId: 'l1',
          desiredStart: DateTime.utc(2026, 12, 19, 10),
          details: '  '),
      idempotencyKey: 'key-1',
    );
    expect(log.single.method, 'POST');
    expect(log.single.url.path, '/api/v1/offers/off1/orders');
    expect(log.single.headers['Idempotency-Key'], 'key-1');
    expect(jsonDecode(log.single.body), {
      'address': '12 rue Mbochi',
      'locationId': 'l1',
      'desiredStart': '2026-12-19T10:00:00.000Z',
      'plannedPaymentMode': 'MobileMoney',
    });
    expect(order.status, TransactionStatus.pending);
    expect(order.plannedPaymentMode, PaymentMode.cash);
  });

  test('a goods order sends its lines and handover', () {
    final input = OrderInput(paymentMode: PaymentMode.cash, quantities: {'i1': 2, 'i2': 0}, handover: Handover.pickup);
    expect(input.toJson(), {
      'items': [
        {'itemId': 'i1', 'quantity': 2}
      ],
      'handoverMode': 'RetraitClient',
      'plannedPaymentMode': 'Especes',
    });
  });

  test('accepting sends amounts only (the order currency applies) and returns the prestation', () async {
    final log = <http.Request>[];
    final repo = HttpOrderRepository(apiWith((r) async => json(prestationJson(role: 'provider'), 201), log));
    final p = await repo.acceptOrder(
      'o1',
      TermsInput(
          price: const Money(amount: 15000, currency: 'XAF'),
          deposit: const Money(amount: 0, currency: 'XAF'),
          delay: '2 h',
          startDate: DateTime.utc(2026, 12, 19, 10, 30),
          description: ' Joint et siphon '),
    );
    expect(log.single.url.path, '/api/v1/orders/o1/accept');
    expect(jsonDecode(log.single.body), {
      'price': {'amount': 15000},
      'delay': '2 h',
      'startDate': '2026-12-19T10:30:00.000Z',
      'description': 'Joint et siphon',
    });
    expect(p.status, TransactionStatus.awaitingTerms);
    expect(p.terms.price.format(), contains('15'));
  });

  test('the prestation actions go to their contract paths, with a reason when needed', () async {
    final log = <http.Request>[];
    final repo = HttpOrderRepository(apiWith((r) async => json(prestationJson(status: 'Revoquee')), log));
    await repo.act('p1', PrestationAction.acceptTerms);
    await repo.act('p1', PrestationAction.revoke, reason: ' Empêchement ');
    expect(log.map((r) => r.url.path), ['/api/v1/prestations/p1/conditions/accept', '/api/v1/prestations/p1/revoke']);
    expect(log.first.body, isEmpty);
    expect(jsonDecode(log.last.body), {'reason': 'Empêchement'});
  });

  test('orders list (EP-116) and history (EP-067) are read', () async {
    final log = <http.Request>[];
    final repo = HttpOrderRepository(apiWith((r) async {
      if (r.url.path.endsWith('/history')) {
        return json([
          {'from': null, 'to': 'EnAttente', 'actor': 'client', 'reason': null, 'at': '2026-12-18T09:00:00Z'},
        ]);
      }
      return json({
        'items': [orderJson()],
        'nextCursor': null
      });
    }, log));
    final page = await repo.listOrders(role: 'provider', status: TransactionStatus.pending, limit: 4);
    expect(log.first.url.path, '/api/v1/orders');
    expect(log.first.url.queryParameters, {'role': 'provider', 'status': 'EnAttente', 'limit': '4'});
    expect(page.items.single.kind, RowKind.order);
    final history = await repo.history('p1');
    expect(history.single.status, TransactionStatus.pending);
  });

  test('an evidence file is uploaded as Justificatif, then attached', () async {
    final log = <http.Request>[];
    final repo = HttpOrderRepository(apiWith((r) async {
      if (r.url.path == '/api/v1/files') return json({'fileId': 'f1'}, 201);
      return json({'id': 'e1', 'type': 'Photo', 'fileId': 'f1', 'author': 'provider', 'createdAt': '2026-12-19T11:00:00Z'}, 201);
    }, log));
    final e = await repo.addFileEvidence('p1', type: EvidenceType.photo, file: PickedFile(name: 'joint.png', bytes: Uint8List.fromList([1, 2, 3])));
    expect(log.map((r) => r.url.path), ['/api/v1/files', '/api/v1/prestations/p1/evidence']);
    expect(utf8.decode(log.first.bodyBytes), contains('Justificatif'));
    expect(jsonDecode(log.last.body), {'type': 'Photo', 'fileId': 'f1'});
    expect(e.author, 'provider');
  });

  test('a body of the wrong shape is UNKNOWN, not a crash', () async {
    await expectLater(
      HttpOrderRepository(apiWith((r) async => json([1]), [])).getOrder('x'),
      throwsA(isA<ApiException>().having((e) => e.code, 'code', 'UNKNOWN')),
    );
  });

  test('idempotency keys are version 4 identifiers', () {
    final key = newIdempotencyKey(Random(1));
    expect(RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$').hasMatch(key), isTrue);
    expect(newIdempotencyKey(), isNot(newIdempotencyKey()));
  });

  test('the provider does not see the address of a pending order', () {
    final o = Order.fromJson(orderJson());
    expect(o.address, isNull);
    expect(o.isProvider, isTrue);
    expect(TransactionStatus.parse('Revoquee').isFinal, isTrue);
  });
}
