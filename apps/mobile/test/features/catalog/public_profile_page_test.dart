import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/format/money.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/catalog/domain/public_profile.dart';
import 'package:servnova_mobile/features/catalog/presentation/public_profile_page.dart';

import '../../support/stub_catalog_repository.dart';

const summary = ProviderSummary(id: 'p1', businessName: 'Jean', level: VerificationLevel.n2);

const offer = OfferSummary(
  id: 'o1',
  title: 'Réparation de fuite',
  categoryName: 'Plomberie',
  price: Money(amount: 15000, currency: 'XAF'),
  pricingMode: PricingMode.fixed,
  modality: Modality.atHome,
);

PublicProfile profile({VerificationLevel level = VerificationLevel.n2, List<OfferSummary>? offers}) =>
    PublicProfile(
      businessName: 'Jean M. – Plomberie',
      level: level,
      rating: 4.7,
      reviewCount: 52,
      quartier: 'Poto-Poto',
      offers: offers ?? const [offer],
    );

Future<void> pumpPage(
  WidgetTester tester,
  StubCatalogRepository repo, {
  void Function(OfferSummary)? onOpenOffer,
}) async {
  tester.view.physicalSize = const Size(800, 3000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(MaterialApp(
    theme: AppTheme.light(),
    home: PublicProviderPage(repository: repo, provider: summary, onOpenOffer: onOpenOffer),
  ));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  testWidgets('shows name, badge, rating, quartier, offers and reviews', (tester) async {
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => profile(),
      onFetchReviews: (_, __) async => const ReviewPage(items: [
        Review(id: 'r1', rating: 5, comment: 'Parfait', authorName: 'Awa N.'),
        Review(id: 'r2', rating: 3),
      ]),
    );
    await pumpPage(tester, repo);
    expect(repo.fetchedProfiles, ['p1']);
    expect(find.text('Jean M. – Plomberie'), findsOneWidget);
    expect(find.byIcon(Icons.verified), findsOneWidget);
    expect(find.textContaining('4,7'), findsOneWidget);
    expect(find.text(Strings.t('publicProfile.reviewsCount', params: {'count': 52})), findsOneWidget);
    expect(find.text('Poto-Poto'), findsOneWidget);
    expect(find.text('Réparation de fuite'), findsOneWidget);
    expect(find.text('Parfait'), findsOneWidget);
    expect(find.text('Awa N.'), findsOneWidget);
    expect(find.text(Strings.t('publicProfile.anonymous')), findsOneWidget);
  });

  testWidgets('no verified badge below N2', (tester) async {
    final repo = StubCatalogRepository(onFetchProfile: (_) async => profile(level: VerificationLevel.n1));
    await pumpPage(tester, repo);
    expect(find.byIcon(Icons.verified), findsNothing);
  });

  testWidgets('empty offers and empty reviews have their own messages', (tester) async {
    final repo = StubCatalogRepository(onFetchProfile: (_) async => profile(offers: const []));
    await pumpPage(tester, repo);
    expect(find.text(Strings.t('publicProfile.noOffers')), findsOneWidget);
    expect(find.text(Strings.t('publicProfile.noReviews')), findsOneWidget);
    expect(find.byKey(const Key('reviews-more')), findsNothing);
  });

  testWidgets('"Voir plus d\'avis" loads the next page', (tester) async {
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => profile(),
      onFetchReviews: (_, cursor) async => cursor == null
          ? const ReviewPage(items: [Review(id: 'r1', rating: 5, comment: 'Premier')], nextCursor: 'c2')
          : const ReviewPage(items: [Review(id: 'r2', rating: 4, comment: 'Second')]),
    );
    await pumpPage(tester, repo);
    expect(find.text('Second'), findsNothing);
    await tester.tap(find.byKey(const Key('reviews-more')));
    await tester.pumpAndSettle();
    expect(find.text('Premier'), findsOneWidget);
    expect(find.text('Second'), findsOneWidget);
    expect(find.byKey(const Key('reviews-more')), findsNothing);
  });

  testWidgets('a failing reviews call is announced and the profile stays', (tester) async {
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => profile(),
      onFetchReviews: (_, __) async => throw const NetworkException(),
    );
    await pumpPage(tester, repo);
    expect(find.text('Jean M. – Plomberie'), findsOneWidget);
    expect(find.text(Strings.t('publicProfile.reviewsFailed')), findsOneWidget);
  });

  testWidgets('tapping an offer hands it to the caller', (tester) async {
    final opened = <String>[];
    final repo = StubCatalogRepository(onFetchProfile: (_) async => profile());
    await pumpPage(tester, repo, onOpenOffer: (o) => opened.add(o.id));
    await tester.tap(find.byKey(const Key('public-offer-o1')));
    expect(opened, ['o1']);
  });

  testWidgets('an unknown provider shows "introuvable"', (tester) async {
    final repo = StubCatalogRepository(
      onFetchProfile: (_) async => throw const ApiException(status: 404, code: 'NOT_FOUND'),
    );
    await pumpPage(tester, repo);
    expect(find.text(Strings.t('publicProfile.notFound.title')), findsOneWidget);
  });

  testWidgets('a network error can be retried', (tester) async {
    var fail = true;
    final repo = StubCatalogRepository(onFetchProfile: (_) async {
      if (fail) throw const NetworkException();
      return profile();
    });
    await pumpPage(tester, repo);
    expect(find.text(Strings.error('NETWORK')), findsOneWidget);
    fail = false;
    await tester.tap(find.text(Strings.t('common.retry')));
    await tester.pumpAndSettle();
    expect(find.text('Jean M. – Plomberie'), findsOneWidget);
  });
}
