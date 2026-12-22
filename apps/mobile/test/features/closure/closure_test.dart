import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/files/picked_file.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/features/closure/data/closure_repository.dart';
import 'package:servnova_mobile/features/closure/domain/closure_models.dart';
import 'package:servnova_mobile/features/orders/data/fake_order_repository.dart';
import 'package:servnova_mobile/features/orders/domain/order_models.dart';
import 'package:servnova_mobile/features/orders/presentation/prestation_page.dart';

import '../orders/order_screens_test.dart' show pump;
import '../../support/snap.dart';

final _now = DateTime.utc(2026, 12, 20, 9);

class _OneFile implements FileSource {
  @override
  Future<PickedFile?> pick({bool imagesOnly = false}) async => PickedFile(name: 'fuite.png', bytes: Uint8List.fromList([1, 2]));
}

Map<String, dynamic> _disputeJson({String status = 'Ouvert', String role = 'provider'}) => {
      'id': 'd1',
      'prestationId': 'p1',
      'reason': 'NonConforme',
      'description': 'La fuite continue.',
      'status': status,
      'openedBy': 'client',
      'role': role,
      'openedAt': '2026-12-19T10:00:00Z',
      if (status == 'Resolu') ...{'decision': 'RevocationPrestation', 'decisionReason': "La réparation n'a pas tenu."},
      'evidence': [
        {'id': 'e1', 'author': 'client', 'fileName': 'fuite.png', 'fileUrl': '/api/v1/files/content/t', 'createdAt': '2026-12-19T10:00:00Z'},
        {'id': 'e2', 'author': 'provider', 'link': 'https://exemple.cg/v', 'description': 'Vidéo', 'createdAt': '2026-12-19T11:00:00Z'},
      ],
    };

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('models', () {
    test('the prestation carries its dispute and the reviews of the reader', () {
      final p = Prestation.fromJson({
        'id': 'p1',
        'reference': 'SN-1',
        'title': 'Fuite',
        'status': 'Contestee',
        'role': 'provider',
        'terms': const <String, dynamic>{},
        'dispute': _disputeJson(),
        'review': {
          'mine': null,
          'received': {'id': 'r1', 'author': 'client', 'rating': 4, 'comment': 'Bien', 'createdAt': '2026-12-19T10:00:00Z'},
          'canReview': true,
          'deadline': '2026-12-26T10:00:00Z',
        },
      });
      expect(p.status, TransactionStatus.disputed);
      expect(p.dispute!.reason, DisputeReason.nonConforme);
      expect(p.dispute!.openedByMe, isFalse);
      expect(p.dispute!.evidence.first.isImage, isTrue);
      expect(p.reviews!.received!.rating, 4);
      expect(p.reviews!.canReview, isTrue);
      expect(p.canContest(_now), isFalse);
    });

    test('who may contest: either party while it runs, the client only once completed and before the deadline', () {
      Prestation p(String status, String role) => Prestation.fromJson({
            'id': 'p',
            'reference': 'r',
            'title': 't',
            'status': status,
            'role': role,
            'terms': const <String, dynamic>{},
            'validationDeadline': _now.add(const Duration(hours: 1)).toIso8601String()
          });
      expect(p('EnCours', 'provider').canContest(_now), isTrue);
      expect(p('Terminee', 'client').canContest(_now), isTrue);
      expect(p('Terminee', 'client').canContest(_now.add(const Duration(hours: 2))), isFalse);
      expect(p('Terminee', 'provider').canContest(_now), isFalse);
      expect(p('Planifiee', 'client').canContest(_now), isFalse);
    });
  });

  group('screens', () {
    testWidgets('the client contests a completed prestation with a reason, a statement and a piece', (tester) async {
      final orders = FakeOrderRepository(now: () => _now, role: 'client');
      final closure = FakeClosureRepository();
      final p = orders.seedPrestation(status: TransactionStatus.completed, validationDeadline: _now.add(const Duration(hours: 48)));
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, closure: closure, files: _OneFile(), now: () => _now));

      expect(find.byKey(const Key('prestation-validate')), findsOneWidget);
      await snap(tester, 'D25-valider', height: 1300);
      await tester.tap(find.byKey(const Key('prestation-contest')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('contest-send')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('closure.contest.noReason')), findsOneWidget);

      await tester.tap(find.byKey(const Key('contest-reason-NonConforme')));
      await tester.enterText(find.byKey(const Key('contest-description')), 'La fuite continue.');
      await tester.tap(find.byKey(const Key('contest-pick')));
      await tester.pumpAndSettle();
      expect(find.text('fuite.png'), findsOneWidget);
      await snap(tester, 'D27-contester');
      await tester.tap(find.byKey(const Key('contest-send')));
      await tester.pumpAndSettle();
      expect(closure.calls, ['dispute:${p.id}:NonConforme:1']);
      expect(find.text(Strings.t('orders.prestation.done.contest')), findsOneWidget);
    });

    testWidgets('without the closing feature nothing can be contested', (tester) async {
      final orders = FakeOrderRepository(now: () => _now, role: 'client');
      final p = orders.seedPrestation(status: TransactionStatus.completed, validationDeadline: _now.add(const Duration(hours: 48)));
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, now: () => _now));
      expect(find.byKey(const Key('prestation-contest')), findsNothing);
    });

    testWidgets('the other party follows the dispute, sees the pieces and adds a link', (tester) async {
      final orders = FakeOrderRepository(now: () => _now, role: 'provider');
      final closure = FakeClosureRepository();
      final p = orders.seedPrestation(status: TransactionStatus.disputed, role: 'provider', dispute: Dispute.fromJson(_disputeJson()));
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, closure: closure, now: () => _now));

      expect(find.text(Strings.t('orders.prestation.info.disputed')), findsOneWidget);
      expect(find.text(Strings.t('closure.reasons.NonConforme')), findsOneWidget);
      expect(find.text('fuite.png'), findsOneWidget);
      expect(find.text('Vidéo'), findsOneWidget);
      await tester.tap(find.byKey(const Key('dispute-add-piece')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('piece-url')), 'https://exemple.cg/photo');
      await tester.tap(find.byKey(const Key('piece-send')));
      await tester.pumpAndSettle();
      expect(closure.calls, ['piece:d1:https://exemple.cg/photo']);
    });

    testWidgets('a decided dispute shows the decision and accepts no more pieces', (tester) async {
      final orders = FakeOrderRepository(now: () => _now, role: 'client');
      final p = orders.seedPrestation(status: TransactionStatus.revoked, dispute: Dispute.fromJson(_disputeJson(status: 'Resolu', role: 'client')));
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, closure: FakeClosureRepository(), now: () => _now));
      expect(find.textContaining(Strings.t('closure.decisions.RevocationPrestation')), findsOneWidget);
      expect(find.byKey(const Key('dispute-add-piece')), findsNothing);
    });

    testWidgets('after the validation each party rates the other once', (tester) async {
      final orders = FakeOrderRepository(now: () => _now, role: 'client');
      final closure = FakeClosureRepository();
      final p = orders.seedPrestation(
          status: TransactionStatus.validated, reviews: PrestationReviews(canReview: true, deadline: _now.add(const Duration(days: 7))));
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, closure: closure, now: () => _now));

      await tester.tap(find.byKey(const Key('review-open')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('review-send')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('closure.review.noRating')), findsOneWidget);
      await tester.tap(find.byKey(const Key('star-4')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.t('closure.review.ratingOf', params: {'n': 4, 'label': Strings.t('closure.review.labels.4')})), findsOneWidget);
      await tester.enterText(find.byKey(const Key('review-comment')), 'Travail propre.');
      await snap(tester, 'D26-evaluer');
      await tester.tap(find.byKey(const Key('review-send')));
      await tester.pumpAndSettle();
      expect(closure.calls, ['review:${p.id}:4']);
    });

    testWidgets('the reviews given and received are shown without the button once rated', (tester) async {
      final orders = FakeOrderRepository(now: () => _now, role: 'provider');
      final p = orders.seedPrestation(
        status: TransactionStatus.validated,
        role: 'provider',
        reviews: PrestationReviews(
          mine: ReviewInfo(id: 'r2', author: 'provider', rating: 5, createdAt: _now),
          received: ReviewInfo(id: 'r1', author: 'client', rating: 4, comment: 'Bien', createdAt: _now),
        ),
      );
      await pump(tester, PrestationPage(orders: orders, prestationId: p.id, closure: FakeClosureRepository(), now: () => _now));
      expect(find.text(Strings.t('closure.review.mine')), findsOneWidget);
      expect(find.text('« Bien »'), findsOneWidget);
      expect(find.byKey(const Key('review-open')), findsNothing);
    });
  });
}
