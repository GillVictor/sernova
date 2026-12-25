import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/features/orders/presentation/orders_page.dart';
import 'package:servnova_mobile/app_dependencies.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/account/domain/account_summary.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/public_profile.dart';
import 'package:servnova_mobile/features/catalog/presentation/public_profile_page.dart';
import 'package:servnova_mobile/features/catalog/presentation/search_results_page.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';
import 'package:servnova_mobile/shell/app_role.dart';
import 'package:servnova_mobile/shell/app_shell.dart';
import 'package:servnova_mobile/shell/widgets/shell_header.dart';

import '../support/stub_catalog_repository.dart';
import '../support/stub_space.dart';

Future<void> pumpShell(
  WidgetTester tester,
  StubSpace s, {
  AppRole preferredRole = AppRole.client,
  StubCatalogRepository? catalog,
}) async {
  tester.view.physicalSize = const Size(800, 1500);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(MaterialApp(
    theme: AppTheme.light(),
    home: AppShell(
      deps: AppDependencies(
        catalog: catalog ?? StubCatalogRepository(),
        provider: s,
        account: s,
        orders: s,
        requests: s,
        notifications: s,
      ),
      preferredRole: preferredRole,
    ),
  ));
  await tester.pumpAndSettle();
}

StubSpace simpleClient() => StubSpace()..account = const AccountSummary(displayName: 'Awa N.', providerStatus: ProviderStatus.unknown);

/// The space pill of the header; shown only when the account holds several roles.
Finder rolePill() => find.byTooltip(Strings.t('shell.role.choose'));

/// Opens the choice of space and picks [role] ("Client", "Prestataire"…).
Future<void> switchTo(WidgetTester tester, String role) async {
  await tester.tap(rolePill());
  await tester.pumpAndSettle();
  await tester.tap(find.descendant(of: find.byType(RoleSheet), matching: find.text(role)));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  testWidgets('a simple client sees no choice of space and the 4-entry client menu', (tester) async {
    await pumpShell(tester, simpleClient());

    expect(rolePill(), findsNothing);
    for (final label in ['Accueil', 'Demandes', 'Commandes', 'Compte']) {
      expect(find.text(label), findsOneWidget, reason: label);
    }
    expect(find.text('Mes offres'), findsNothing);
    expect(find.byType(SearchResultsPage), findsOneWidget);
  });

  testWidgets('the country of the account drives the search (D92)', (tester) async {
    final catalog = StubCatalogRepository();
    final s = StubSpace()..account = const AccountSummary(displayName: 'Awa N.', countryCode: 'CM', providerStatus: ProviderStatus.unknown);
    await pumpShell(tester, s, catalog: catalog);

    expect(catalog.queries.last.countryCode, 'CM');
  });

  testWidgets('an active provider gets the choice of space with both roles', (tester) async {
    await pumpShell(tester, StubSpace());

    expect(rolePill(), findsOneWidget);
    expect(find.text('Mes offres'), findsNothing); // still in client mode
    await tester.tap(rolePill());
    await tester.pumpAndSettle();
    expect(find.descendant(of: find.byType(RoleSheet), matching: find.text('Client')), findsOneWidget);
    expect(find.descendant(of: find.byType(RoleSheet), matching: find.text('Prestataire')), findsOneWidget);
  });

  testWidgets('the menu is a bottom bar below the pages', (tester) async {
    await pumpShell(tester, StubSpace());
    expect(find.byType(NavigationBar), findsOneWidget);
    expect(find.byType(NavigationRail), findsNothing);
    final bar = tester.getTopLeft(find.byType(NavigationBar)).dy;
    final page = tester.getBottomLeft(find.byType(SearchResultsPage)).dy;
    expect(bar, greaterThanOrEqualTo(page));
  });

  testWidgets('switching to the provider role changes menu and page', (tester) async {
    await pumpShell(tester, StubSpace());

    await switchTo(tester, 'Prestataire');

    expect(find.text('Mes offres'), findsOneWidget);
    expect(find.text('Tableau de bord'), findsOneWidget);

    await switchTo(tester, 'Client');
    expect(find.text('Mes offres'), findsNothing);
    expect(find.byType(SearchResultsPage), findsOneWidget);
  });

  testWidgets('the preferred provider role opens the dashboard when allowed', (tester) async {
    await pumpShell(tester, StubSpace(), preferredRole: AppRole.provider);
    expect(find.text('Tableau de bord'), findsOneWidget);
  });

  testWidgets('the preferred provider role is ignored without an active profile', (tester) async {
    await pumpShell(tester, simpleClient(), preferredRole: AppRole.provider);
    expect(find.text('Tableau de bord'), findsNothing);
    expect(rolePill(), findsNothing); // still a simple client
  });

  testWidgets('an account that cannot be loaded behaves as a simple client', (tester) async {
    final s = StubSpace()..accountError = const NetworkException();
    await pumpShell(tester, s);
    expect(rolePill(), findsNothing);
    expect(find.byType(SearchResultsPage), findsOneWidget);
  });

  testWidgets('an entry without screen shows the "bientôt disponible" page', (tester) async {
    await pumpShell(tester, simpleClient());
    await tester.tap(find.text('Demandes'));
    await tester.pumpAndSettle();
    expect(find.text(Strings.t('shell.comingSoon.title')), findsOneWidget);
  });

  testWidgets('"Voir les commandes" of the dashboard selects the Commandes tab', (tester) async {
    await pumpShell(tester, StubSpace(), preferredRole: AppRole.provider);

    await tester.tap(find.text('Voir les commandes'));
    await tester.pumpAndSettle();
    expect(find.byType(OrdersPage), findsOneWidget);
  });

  testWidgets('"Mon compte" in the initials menu opens the Compte tab (professional profile)', (tester) async {
    await pumpShell(tester, StubSpace(), preferredRole: AppRole.provider);

    await tester.tap(find.text('JM'));
    await tester.pumpAndSettle();
    await tester.tap(find.text(Strings.t('shell.myAccount')));
    await tester.pumpAndSettle();
    expect(find.text('Mon profil professionnel'), findsOneWidget);
  });

  testWidgets('becoming a provider from the Compte tab reloads the account: the role switch appears', (tester) async {
    final s = simpleClient();
    final catalog = StubCatalogRepository(
      categories: const [CategoryNode(id: 'c1', name: 'Plomberie')],
      locations: const [LocationSuggestion(id: 'l1', city: 'Brazzaville')],
    );
    await pumpShell(tester, s, catalog: catalog);
    expect(rolePill(), findsNothing);

    await tester.tap(find.text('Compte'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('account-become-provider')));
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const Key('become-name')), 'Awa Services');
    await tester.tap(find.byKey(const Key('become-location')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Brazzaville'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('become-categories')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('category-c1')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('categories-done')));
    await tester.pumpAndSettle();

    // The stub does not change the account by itself: do what the server does.
    s.account = const AccountSummary(displayName: 'Awa N.', providerStatus: ProviderStatus.active);
    await tester.tap(find.byKey(const Key('become-submit')));
    await tester.pumpAndSettle();

    expect(s.activations, hasLength(1));
    expect(rolePill(), findsOneWidget);
    expect(find.byKey(const Key('account-provider-active')), findsOneWidget);
  });

  testWidgets('search, offer detail, then the public profile of its provider', (tester) async {
    final catalog = StubCatalogRepository(
      onSearch: (_) async => OfferSearchPage(items: [makeItem('1', title: 'Réparation fuite')]),
      onFetchOffer: (_) async => makeDetail(id: '1'),
      onFetchProfile: (_) async => const PublicProfile(businessName: 'Profil public test', level: VerificationLevel.n1),
    );
    await pumpShell(tester, simpleClient(), catalog: catalog);

    await tester.tap(find.text('Réparation fuite'));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.text(Strings.t('detail.viewProfile')));
    await tester.pumpAndSettle();
    await tester.tap(find.text(Strings.t('detail.viewProfile')));
    await tester.pumpAndSettle();

    expect(find.byType(PublicProviderPage), findsOneWidget);
    expect(find.text('Profil public test'), findsOneWidget);
    expect(catalog.fetchedProfiles, ['p1']);
  });

  testWidgets('a space chosen on the welcome page but not active opens Compte with a hint', (tester) async {
    await pumpShell(tester, simpleClient(), preferredRole: AppRole.provider);
    expect(find.text(Strings.t('shell.preferredMissing.provider')), findsOneWidget);
    expect(find.byKey(const Key('account-become-provider')), findsOneWidget);
  });
}
