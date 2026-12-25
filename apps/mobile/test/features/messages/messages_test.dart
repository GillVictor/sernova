import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:servnova_mobile/core/api/api_client.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/messages/data/message_repository.dart';
import 'package:servnova_mobile/features/messages/presentation/conversation_page.dart';
import 'package:servnova_mobile/features/orders/data/fake_order_repository.dart';
import 'package:servnova_mobile/features/orders/domain/order_models.dart';
import 'package:servnova_mobile/features/orders/presentation/prestation_page.dart';

import '../../support/snap.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  setUpAll(Strings.load);

  var now = DateTime(2026, 12, 24, 9);
  setUp(() => now = DateTime(2026, 12, 24, 9));

  Future<void> open(WidgetTester tester, FakeMessageRepository repo) async {
    await tester.pumpWidget(MaterialApp(
      theme: AppTheme.light(),
      home: ConversationPage(messages: repo, prestationId: 'p1', title: 'Réparation de fuite', counterpartName: 'Jordan M.'),
    ));
    await tester.pumpAndSettle();
  }

  Future<void> say(WidgetTester tester, String text) async {
    await tester.enterText(find.byKey(const Key('messages-text')), text);
    await tester.tap(find.byKey(const Key('messages-send')));
    await tester.pumpAndSettle();
  }

  String field(WidgetTester tester) => tester.widget<TextField>(find.byKey(const Key('messages-text'))).controller!.text;

  test('the repository calls EP-129 to EP-131 and reads the schema conversation', () async {
    final seen = <http.Request>[];
    final repo = HttpMessageRepository(ApiClient(
      baseUrl: Uri.parse('https://api.test/api/v1'),
      httpClient: MockClient((r) async {
        seen.add(r);
        final message = {'id': 'm1', 'author': 'client', 'mine': true, 'text': 'Bonjour', 'sentAt': '2026-12-24T09:00:00Z', 'readAt': null};
        if (r.url.path.endsWith('/read')) return http.Response('', 204);
        if (r.method == 'POST') return http.Response(jsonEncode(message), 201, headers: {'content-type': 'application/json'});
        return http.Response(
            jsonEncode({
              'prestationId': 'p1', 'role': 'client', 'counterpartName': 'Jordan', 'canWrite': true, 'unreadCount': 2,
              'messages': [message], 'nextCursor': 'c2',
            }),
            200,
            headers: {'content-type': 'application/json'});
      }),
    ));
    final page = await repo.conversation('p1', cursor: 'c1');
    expect((page.messages.single.text, page.unreadCount, page.canWrite, page.nextCursor), ('Bonjour', 2, true, 'c2'));
    await repo.send('p1', ' Bonjour ', idempotencyKey: 'k1');
    await repo.markRead('p1');

    expect(seen[0].url.path, '/api/v1/prestations/p1/messages');
    expect(seen[0].url.queryParameters['cursor'], 'c1');
    expect(jsonDecode(seen[1].body), {'text': 'Bonjour'});
    expect(seen[1].headers['Idempotency-Key'], 'k1');
    expect(seen[2].url.path, '/api/v1/prestations/p1/messages/read');
  });

  testWidgets('a party reads, answers, and sees new messages without doing anything', (tester) async {
    final repo = FakeMessageRepository(now: () => now);
    repo.receive('p1', 'Bonjour, à quelle heure venez-vous ?');
    await open(tester, repo);
    expect(find.text('Bonjour, à quelle heure venez-vous ?'), findsOneWidget);
    expect((await repo.conversation('p1')).unreadCount, 0);

    now = now.add(const Duration(minutes: 2));
    await say(tester, '  Vers 10 h. Le portail est-il ouvert ?  ');
    expect(find.text('Vers 10 h. Le portail est-il ouvert ?'), findsOneWidget);
    expect(field(tester), isEmpty);

    now = now.add(const Duration(minutes: 1));
    repo.receive('p1', 'Oui, sonnez deux fois.');
    expect(find.text('Oui, sonnez deux fois.'), findsNothing);
    await tester.pump(const Duration(seconds: 5));
    await tester.pumpAndSettle();
    expect(find.text('Oui, sonnez deux fois.'), findsOneWidget);
    await snap(tester, 'messages-conversation');
  });

  testWidgets('a message that failed stays in the field and is sent again with the same key', (tester) async {
    final repo = FakeMessageRepository(now: () => now);
    await open(tester, repo);
    expect(find.text(Strings.t('messages.empty')), findsOneWidget);
    await say(tester, '   ');
    expect(repo.keys, isEmpty);

    repo.failNext = const ApiException(status: 500, code: 'INTERNAL_ERROR');
    await say(tester, 'Je suis en route');
    expect(find.byKey(const Key('messages-send-error')), findsOneWidget);
    expect(field(tester), 'Je suis en route');
    await tester.tap(find.byKey(const Key('messages-send')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('messages-send-error')), findsNothing);
    expect(repo.keys, hasLength(2));
    expect(repo.keys.toSet(), hasLength(1));

    await say(tester, 'Je suis là');
    expect(repo.keys.toSet(), hasLength(2));
  });

  testWidgets('older messages are loaded on demand, each shown once', (tester) async {
    final repo = FakeMessageRepository(now: () => now);
    for (var i = 1; i <= 35; i++) {
      now = now.add(const Duration(minutes: 1));
      repo.receive('p1', 'Message $i');
    }
    await open(tester, repo);
    await tester.scrollUntilVisible(find.byKey(const Key('messages-older')), 400,
        scrollable: find.descendant(of: find.byKey(const Key('messages-list')), matching: find.byType(Scrollable)));
    await tester.tap(find.byKey(const Key('messages-older')));
    await tester.pumpAndSettle();
    await tester.pump(const Duration(seconds: 5));
    await tester.scrollUntilVisible(find.text(Strings.t('messages.kept')), 400,
        scrollable: find.descendant(of: find.byKey(const Key('messages-list')), matching: find.byType(Scrollable)));
    expect(find.text('Message 1'), findsOneWidget);
    expect(find.byKey(const Key('messages-older')), findsNothing);
  });

  testWidgets('a closed conversation is read only, also when it closes while open', (tester) async {
    final repo = FakeMessageRepository(now: () => now);
    repo.receive('p1', 'La fuite continue.');
    await open(tester, repo);
    expect(find.byKey(const Key('messages-text')), findsOneWidget);
    repo.canWrite = false;
    await say(tester, 'Un instant');
    expect(find.byKey(const Key('messages-closed')), findsOneWidget);
    expect(find.byKey(const Key('messages-text')), findsNothing);
    expect(find.text('La fuite continue.'), findsOneWidget);
  });

  testWidgets('a lost connection keeps the messages on screen and is told', (tester) async {
    final repo = FakeMessageRepository(now: () => now);
    repo.receive('p1', 'Bonjour');
    await open(tester, repo);
    repo.failNext = const ApiException(status: 503, code: 'NETWORK');
    await tester.pump(const Duration(seconds: 5));
    await tester.pump();
    expect(find.text('Bonjour'), findsOneWidget);
    expect(find.text(Strings.t('messages.offline')), findsOneWidget);
    await tester.pump(const Duration(seconds: 5));
    await tester.pump();
    expect(find.text(Strings.t('messages.offline')), findsNothing);
  });

  testWidgets('the prestation opens its conversation; the card is hidden without the feature', (tester) async {
    final orders = FakeOrderRepository(now: () => now, role: 'client');
    final p = orders.seedPrestation(status: TransactionStatus.scheduled);
    final repo = FakeMessageRepository(now: () => now);
    await tester.pumpWidget(MaterialApp(theme: AppTheme.light(), home: PrestationPage(orders: orders, prestationId: p.id, messages: repo, now: () => now)));
    await tester.pumpAndSettle();
    await snap(tester, 'messages-prestation', height: 1300);
    await tester.tap(find.byKey(const Key('prestation-messages')));
    await tester.pumpAndSettle();
    expect(find.byType(ConversationPage), findsOneWidget);

    await tester.pumpWidget(MaterialApp(theme: AppTheme.light(), home: PrestationPage(key: UniqueKey(), orders: orders, prestationId: p.id, now: () => now)));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('prestation-messages')), findsNothing);
  });

  test('the lists and the detail carry the unread messages', () {
    final row = OrderSummary.fromPrestationJson({'id': 'p1', 'status': 'EnCours', 'unreadMessages': 3});
    expect(row.unreadMessages, 3);
    expect(OrderSummary.fromPrestationJson({'id': 'p1', 'status': 'EnCours'}).unreadMessages, 0);
  });
}
