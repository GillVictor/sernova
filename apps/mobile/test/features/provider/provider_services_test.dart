import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/provider/data/provider_repository.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';
import 'package:servnova_mobile/features/provider/presentation/profile_controller.dart';
import 'package:servnova_mobile/features/provider/presentation/profile_page.dart';

import '../../support/stub_catalog_repository.dart';
import '../../support/stub_space.dart';
import 'http_repositories_test.dart' show apiWith, json;
import '../../support/snap.dart';

const plumbing = CategoryRef(id: 'c1', name: 'Plomberie');
const cleaning = CategoryRef(id: 'c2', name: 'Ménage');

ProviderProfile withServices(List<CategoryRef> d) => ProviderProfile(
      businessName: 'Jean',
      level: VerificationLevel.n1,
      status: ProviderStatus.active,
      services: d,
    );

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('model', () {
    test('ProviderProfile reads services [{id, name}] and tolerates their absence', () {
      final p = ProviderProfile.fromJson({
        'businessName': 'Jean',
        'services': [
          {'id': 'c1', 'name': 'Plomberie'},
          {'id': 'c2', 'name': 'Ménage'},
        ],
      });
      expect(p.services.map((d) => d.name), ['Plomberie', 'Ménage']);
      expect(ProviderProfile.fromJson({'businessName': 'A'}).services, isEmpty);
    });

    test('withServices replaces only the services', () {
      final p = withServices([plumbing]).withServices([cleaning]);
      expect(p.services.single.id, 'c2');
      expect(p.businessName, 'Jean');
      expect(p.level, VerificationLevel.n1);
    });
  });

  group('HttpProviderRepository.setServices (EP-016)', () {
    test('PUT /providers/me/services with serviceIds; the 200 body is not read', () async {
      final log = <http.Request>[];
      await HttpProviderRepository(apiWith((r) async => json({'anything': true}), log)).setServices(['c1', 'c2']);
      expect(log.single.method, 'PUT');
      expect(log.single.url.path, '/api/v1/providers/me/services');
      expect(jsonDecode(log.single.body), {
        'serviceIds': ['c1', 'c2']
      });
    });

    for (final code in ['SERVICE_LIMIT_EXCEEDED', 'CATEGORY_INACTIVE']) {
      test('$code (422) keeps its code', () {
        expect(
          HttpProviderRepository(apiWith((r) async => json({'status': 422, 'code': code}, 422), [])).setServices(['c1']),
          throwsA(isA<ApiException>().having((e) => e.code, 'code', code)),
        );
      });
    }
  });

  group('ProfileController.saveServices', () {
    Future<(ProfileController, StubSpace)> loaded([ProviderProfile? p]) async {
      final s = StubSpace()..profile = p ?? withServices([plumbing]);
      final c = ProfileController(provider: s, account: s);
      await c.load();
      return (c, s);
    }

    test('sends the ids and shows the new services', () async {
      final (c, s) = await loaded();
      expect(await c.saveServices([plumbing, cleaning]), isTrue);
      expect(s.serviceCalls.single, ['c1', 'c2']);
      expect(c.profile!.services.map((d) => d.id), ['c1', 'c2']);
      expect(c.servicesSaving, isFalse);
      expect(c.servicesFailure, isNull);
    });

    test('0 or more than 3 services is refused locally, nothing is sent', () async {
      final (c, s) = await loaded();
      expect(await c.saveServices(const []), isFalse);
      final four = [for (var i = 0; i < 4; i++) CategoryRef(id: 'c$i', name: 'n$i')];
      expect(await c.saveServices(four), isFalse);
      expect(s.serviceCalls, isEmpty);
      expect(c.servicesFailure?.code, 'SERVICE_LIMIT_EXCEEDED');
    });

    test('saving the profile form keeps the services shown when the answer has none', () async {
      final (c, s) = await loaded();
      s.profile = withServices(const []);
      final draft = ProfileDraft(
        businessName: 'Jean – nouveau nom',
        description: '',
        portfolioUrl: '',
        videoUrl: '',
        workLocation: c.profile!.workLocation,
      );
      expect(await c.save(draft), isTrue);
      expect(s.updates, hasLength(1));
      expect(c.profile!.services.map((d) => d.id), ['c1']);
    });

    test('a server refusal keeps its code and the previous services', () async {
      final (c, s) = await loaded();
      s.servicesError = const ApiException(status: 422, code: 'CATEGORY_INACTIVE');
      expect(await c.saveServices([cleaning]), isFalse);
      expect(c.servicesFailure?.code, 'CATEGORY_INACTIVE');
      expect(c.profile!.services.map((d) => d.id), ['c1']);
    });
  });

  group('profile page', () {
    final catalog = StubCatalogRepository(categories: const [
      CategoryNode(id: 'c1', name: 'Plomberie'),
      CategoryNode(id: 'c2', name: 'Ménage'),
    ]);

    Future<StubSpace> pump(WidgetTester tester, [ProviderProfile? p]) async {
      tester.view.physicalSize = const Size(800, 3500);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final s = StubSpace()..profile = p ?? withServices([plumbing]);
      await tester.pumpWidget(MaterialApp(
        theme: AppTheme.light(),
        home: ProviderProfilePage(provider: s, account: s, catalog: catalog),
      ));
      await tester.pumpAndSettle();
      return s;
    }

    Future<void> openSheet(WidgetTester tester) async {
      await tester.ensureVisible(find.byKey(const Key('profile-services')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('profile-services')));
      await tester.pumpAndSettle();
    }

    testWidgets('shows the current services and a help tooltip', (tester) async {
      await pump(tester);
      await snap(tester, 'D03-services', height: 1300);
      expect(find.text('Plomberie'), findsOneWidget);
      expect(find.byTooltip(Strings.t('provider.profile.fields.services.help')), findsOneWidget);
    });

    testWidgets('picking other services saves them right away', (tester) async {
      final s = await pump(tester);
      await openSheet(tester);
      expect(tester.widget<CheckboxListTile>(find.byKey(const Key('category-c1'))).value, isTrue);
      await tester.tap(find.byKey(const Key('category-c2')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('categories-done')));
      await tester.pumpAndSettle();
      expect(s.serviceCalls.single, unorderedEquals(['c1', 'c2']));
      expect(find.text('Plomberie'), findsOneWidget);
      expect(find.text('Ménage'), findsOneWidget);
    });

    testWidgets('unticking everything is refused with a message, nothing sent', (tester) async {
      final s = await pump(tester);
      await openSheet(tester);
      await tester.tap(find.byKey(const Key('category-c1')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('categories-done')));
      await tester.pumpAndSettle();
      expect(s.serviceCalls, isEmpty);
      expect(find.text(Strings.error('SERVICE_LIMIT_EXCEEDED')), findsOneWidget);
    });

    testWidgets('CATEGORY_INACTIVE is shown', (tester) async {
      final s = await pump(tester);
      s.servicesError = const ApiException(status: 422, code: 'CATEGORY_INACTIVE');
      await openSheet(tester);
      await tester.tap(find.byKey(const Key('category-c2')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('categories-done')));
      await tester.pumpAndSettle();
      expect(find.text(Strings.error('CATEGORY_INACTIVE')), findsOneWidget);
    });
  });
}
