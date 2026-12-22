import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/requests/data/request_repository.dart';
import 'package:servnova_mobile/features/requests/domain/request_models.dart';
import 'package:servnova_mobile/features/requests/presentation/client_requests_page.dart';
import 'package:servnova_mobile/features/requests/presentation/provider_requests_page.dart';
import 'package:servnova_mobile/features/requests/presentation/request_detail_page.dart';

import '../../support/snap.dart';
import '../../support/stub_catalog_repository.dart';
import '../orders/order_screens_test.dart' show pump;
import '../provider/http_repositories_test.dart' show apiWith, json;

final _now = DateTime.utc(2026, 12, 20, 9);

Map<String, dynamic> _requestJson({String status = 'Ouverte', String role = 'client', String? myProposalId, String? prestationId}) => {
      'id': 'q1',
      'title': "Fuite sous l'évier",
      'description': "L'eau coule depuis hier.",
      'categoryId': 'c1',
      'categoryName': 'Plomberie',
      'locationId': 'l1',
      'location': 'Brazzaville, Poto-Poto',
      'place': 'EnPresentiel',
      'deadline': '2026-12-24',
      'budget': {'amount': 20000, 'currency': 'XAF'},
      'currency': 'XAF',
      'status': status,
      'expiresAt': '2026-12-23T09:00:00Z',
      'recipientCount': 4,
      'proposalCount': 2,
      'maxProposals': 10,
      'role': role,
      'myProposalId': myProposalId,
      'myProposalStatus': myProposalId == null ? null : 'Active',
      'prestationId': prestationId,
      'version': 1,
      'createdAt': '2026-12-20T08:00:00Z',
      'updatedAt': '2026-12-20T08:00:00Z',
    };

ReceivedProposal _line(String id, int price,
        {String name = 'Atelier Ndinga', double? rating, int reviews = 0, ProposalStatus status = ProposalStatus.active}) =>
    ReceivedProposal(
      proposal: Proposal(
        id: id,
        requestId: 'q1',
        requestTitle: "Fuite sous l'évier",
        price: Money(amount: price, currency: 'XAF'),
        deposit: price > 16000 ? const Money(amount: 5000, currency: 'XAF') : null,
        delay: 'Demain matin',
        conditions: 'Joint et siphon compris.',
        status: status,
        createdAt: _now,
      ),
      provider: Proposer(id: 'u-$id', businessName: name, rating: rating, reviewCount: reviews, city: 'Brazzaville', district: 'Bacongo'),
    );

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('models and HTTP', () {
    test('a request and a received proposal read the contract schemas', () {
      final r = ServiceRequest.fromJson(_requestJson(role: 'provider', myProposalId: 'p1'));
      expect(r.status, RequestStatus.open);
      expect(r.place, RequestPlace.inPerson);
      expect(r.budget, const Money(amount: 20000, currency: 'XAF'));
      expect(r.deadline, DateTime(2026, 12, 24));
      expect(r.myProposalStatus, ProposalStatus.active);
      expect(r.isOpenAt(_now), isTrue);
      expect(r.isOpenAt(DateTime.utc(2026, 12, 24)), isFalse);

      final line = ReceivedProposal.fromJson({
        'proposal': {
          'id': 'p1',
          'requestId': 'q1',
          'requestTitle': 'Fuite',
          'price': {'amount': 15000, 'currency': 'XAF'},
          'deposit': null,
          'status': 'NonRetenue',
          'reason': 'Trop tard',
          'createdAt': '2026-12-20T08:00:00Z',
        },
        'provider': {'id': 'u1', 'businessName': 'Atelier', 'level': 'N1', 'rating': 4.5, 'reviewCount': 2, 'city': 'Brazzaville', 'quartier': null},
      });
      expect(line.proposal.status, ProposalStatus.notSelected);
      expect(line.proposal.reason, 'Trop tard');
      expect(line.provider!.place, 'Brazzaville');
    });

    test('the draft and the terms send only what the contract expects', () {
      final draft = RequestDraft(
          categoryId: 'c1',
          title: ' Fuite ',
          description: ' Eau ',
          currency: 'XAF',
          deadline: DateTime(2026, 1, 5),
          budget: 20000,
          place: RequestPlace.remote);
      expect(draft.toJson(), {
        'categoryId': 'c1',
        'place': 'ADistance',
        'title': 'Fuite',
        'description': 'Eau',
        'deadline': '2026-01-05',
        'budget': {'amount': 20000, 'currency': 'XAF'},
        'currency': 'XAF',
      });
      expect(const ProposalInput(price: 18000, deposit: 0, delay: ' ', conditions: 'x').toJson(), {
        'price': {'amount': 18000},
        'deposit': {'amount': 0},
        'conditions': 'x',
      });
    });

    test('publishing and selecting carry an Idempotency-Key; the feed reads request items', () async {
      final log = <http.Request>[];
      final repo = HttpRequestRepository(apiWith((r) async {
        if (r.url.path.endsWith('/select')) return json({'id': 'prest-1', 'status': 'Planifiee'}, 201);
        if (r.url.path == '/api/v1/requests') return json({'requestId': 'q1', 'recipientCount': 4}, 201);
        return json({
          'items': [
            {'request': _requestJson(role: 'provider'), 'proposalCount': 2, 'maxProposals': 10},
          ],
        });
      }, log));

      final created = await repo.publish(const RequestDraft(categoryId: 'c1', title: 't', description: 'd', currency: 'XAF'), idempotencyKey: 'k1');
      expect(created.recipientCount, 4);
      expect(log.last.headers['Idempotency-Key'], 'k1');

      expect(await repo.select('p1'), 'prest-1');
      expect(log.last.url.path, '/api/v1/proposals/p1/select');
      expect(log.last.headers['Idempotency-Key'], isNotEmpty);

      final feed = await repo.feed();
      expect(log.last.url.path, '/api/v1/requests/feed');
      expect(feed.single.title, "Fuite sous l'évier");
    });
  });

  group('client', () {
    testWidgets('the client compares the proposals, refuses one and selects the other, which opens the prestation', (tester) async {
      final repo = FakeRequestRepository(now: () => _now);
      repo.requests.add(ServiceRequest.fromJson(_requestJson()));
      repo.proposals['q1'] = [_line('p1', 18000, rating: 4.5, reviews: 3), _line('p2', 15000, name: 'Plomberie Moukala')];
      final opened = <String>[];

      await pump(
          tester,
          RequestDetailPage(
            requests: repo,
            requestId: 'q1',
            now: () => _now,
            onOpenPrestation: (_, id) async => opened.add(id),
          ));

      expect(find.text("Fuite sous l'évier"), findsOneWidget);
      expect(find.text('Brazzaville, Poto-Poto'), findsOneWidget);
      // Cheapest first; a provider without reviews is shown as new.
      final first = tester.getTopLeft(find.text('Plomberie Moukala')).dy;
      final second = tester.getTopLeft(find.text('Atelier Ndinga')).dy;
      expect(first, lessThan(second));
      expect(find.textContaining('★ 4,5 (3 avis)'), findsOneWidget);
      expect(find.textContaining(Strings.t('requests.detail.newProvider')), findsOneWidget);

      await tester.tap(find.byKey(const Key('proposals-sort-rating')));
      await tester.pumpAndSettle();
      expect(tester.getTopLeft(find.text('Atelier Ndinga')).dy, lessThan(tester.getTopLeft(find.text('Plomberie Moukala')).dy));

      await tester.tap(find.byKey(const Key('proposal-reject-p2')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('reason-field')), 'Trop loin');
      await tester.tap(find.byKey(const Key('reason-send')));
      await tester.pumpAndSettle();
      expect(repo.calls, contains('reject:p2'));
      expect(find.text(Strings.t('requests.proposalStatus.notSelected')), findsOneWidget);
      expect(find.byKey(const Key('proposal-reject-p2')), findsNothing);

      await tester.tap(find.byKey(const Key('proposal-select-p1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('proposal-select-confirm')));
      await tester.pumpAndSettle();
      expect(repo.calls, contains('select:p1'));
      expect(opened, ['prestation-b']);
      expect(find.byKey(const Key('request-open-prestation')), findsOneWidget);
      expect(find.byKey(const Key('request-extend')), findsNothing);
    });

    testWidgets('the client publishes a request: service and texts are required, then it opens', (tester) async {
      final repo = FakeRequestRepository(now: () => _now);
      final catalog = StubCatalogRepository(categories: const [
        CategoryNode(id: 'travaux', name: 'Travaux', children: [CategoryNode(id: 'plomberie', name: 'Plomberie')]),
      ]);

      await pump(
          tester,
          Builder(
            builder: (context) => ClientRequestsPage(
              requests: repo,
              catalog: catalog,
              countryCode: 'CG',
              currency: 'XAF',
              now: () => _now,
              onOpenPrestation: (_, __) async {},
            ),
          ));
      expect(find.text(Strings.t('requests.client.empty')), findsOneWidget);

      await tester.tap(find.byKey(const Key('request-publish')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('request-form-submit')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('requests.form.required')), findsOneWidget);

      await tester.tap(find.byKey(const Key('request-form-category')));
      await tester.pumpAndSettle();
      // A parent category cannot be chosen: a request is for one precise service.
      expect(tester.widget<CheckboxListTile>(find.byKey(const Key('category-travaux'))).onChanged, isNull);
      await tester.tap(find.byKey(const Key('category-plomberie')));
      await tester.pump();
      await tester.tap(find.byKey(const Key('categories-done')));
      await tester.pumpAndSettle();

      await tester.enterText(find.byKey(const Key('request-form-title')), 'Fuite');
      await tester.enterText(find.byKey(const Key('request-form-description')), "L'eau coule.");
      // The town stays a field of its own; the place of work is only indicative (D87).
      expect(find.byKey(const Key('request-form-location')), findsOneWidget);
      await tester.ensureVisible(find.byKey(const Key('request-form-inperson')));
      await tester.tap(find.byKey(const Key('request-form-inperson')));
      await tester.pump();
      await snap(tester, 'D12-publier-demande');
      await tester.enterText(find.byKey(const Key('request-form-budget')), 'abc');
      await tester.tap(find.byKey(const Key('request-form-submit')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('requests.form.invalidBudget')), findsOneWidget);

      await tester.enterText(find.byKey(const Key('request-form-budget')), '20 000');
      await tester.tap(find.byKey(const Key('request-form-submit')));
      await tester.pumpAndSettle();
      expect(repo.calls, ['publish:Fuite']);
      expect(repo.requests.single.budget, const Money(amount: 20000, currency: 'XAF'));
      expect(repo.requests.single.place, RequestPlace.inPerson);
      // The new request opens, without proposals yet.
      expect(find.textContaining('Aucune proposition pour l'), findsOneWidget);
    });
  });

  group('provider', () {
    testWidgets('the provider sees the feed, proposes, then changes and withdraws the proposal', (tester) async {
      final repo = FakeRequestRepository(now: () => _now);
      repo.feedItems.add(ServiceRequest.fromJson(_requestJson(role: 'provider')));

      await pump(tester, ProviderRequestsPage(requests: repo, now: () => _now, onOpenPrestation: (_, __) async {}));
      expect(find.text("Fuite sous l'évier"), findsOneWidget);
      await snap(tester, 'D13a-demandes-domaine');
      await tester.tap(find.byKey(const Key('request-q1')));
      await tester.pumpAndSettle();
      await snap(tester, 'D13b-demande-detail');
      expect(find.text(Strings.t('requests.provider.privacy')), findsOneWidget);

      await tester.tap(find.byKey(const Key('proposal-create')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('proposal-price')), '18000');
      await tester.tap(find.byKey(const Key('proposal-split')));
      await tester.pump();
      await tester.enterText(find.byKey(const Key('proposal-deposit')), '18000');
      await tester.tap(find.byKey(const Key('proposal-submit')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('requests.sheet.invalidDeposit')), findsOneWidget);
      await tester.enterText(find.byKey(const Key('proposal-deposit')), '5000');
      await snap(tester, 'D13c-proposition');
      await tester.tap(find.byKey(const Key('proposal-submit')));
      await tester.pumpAndSettle();
      expect(repo.calls, ['propose:q1:18000']);
      expect(find.text(Strings.t('requests.provider.yourProposal')), findsOneWidget);

      await tester.tap(find.byKey(const Key('proposal-edit')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('proposal-price')), '16000');
      await tester.enterText(find.byKey(const Key('proposal-deposit')), '');
      await tester.tap(find.byKey(const Key('proposal-submit')));
      await tester.pumpAndSettle();
      expect(repo.calls.last, 'update:p1:16000');
      expect(repo.mine.single.deposit, isNull);

      await tester.tap(find.byKey(const Key('proposal-withdraw')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('proposal-withdraw-confirm')));
      await tester.pumpAndSettle();
      expect(repo.calls.last, 'withdraw:p1');
      expect(find.text(Strings.t('requests.provider.withdrawnInfo')), findsOneWidget);
      expect(find.byKey(const Key('proposal-create')), findsNothing);
    });

    testWidgets('an empty feed says why, without an error', (tester) async {
      await pump(tester, ProviderRequestsPage(requests: FakeRequestRepository(), onOpenPrestation: (_, __) async {}));
      expect(find.text(Strings.t('requests.provider.feedEmpty')), findsOneWidget);
      await tester.tap(find.byKey(const Key('requests-tab-mine')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('requests.provider.mineEmpty')), findsOneWidget);
    });
  });
}
