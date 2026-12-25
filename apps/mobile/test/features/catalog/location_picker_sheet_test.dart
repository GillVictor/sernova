import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/shared/widgets/location_picker_sheet.dart';
import 'package:servnova_mobile/shared/widgets/sheet_result.dart';

import '../../support/stub_catalog_repository.dart';

const _douala = LocationSuggestion(id: 'dla', city: 'Douala', districtCount: 2);
const _edea = LocationSuggestion(id: 'edea', city: 'Edéa');
const _akwa = LocationSuggestion(id: 'akwa', city: 'Douala', district: 'Akwa');
const _deido = LocationSuggestion(id: 'deido', city: 'Douala', district: 'Deïdo');

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  late StubCatalogRepository repo;
  SheetResult<LocationSuggestion>? result;

  Future<void> open(WidgetTester tester, {bool quarterRequired = false}) async {
    repo = StubCatalogRepository(locations: const [_douala, _edea])..quarters = {'dla': const [_akwa, _deido]};
    result = null;
    await tester.pumpWidget(MaterialApp(
      theme: AppTheme.light(),
      home: Builder(
        builder: (context) => TextButton(
          onPressed: () async => result = await showModalBottomSheet<SheetResult<LocationSuggestion>>(
            context: context,
            isScrollControlled: true,
            builder: (_) => LocationPickerSheet(
              catalog: repo,
              countryCode: 'CM',
              title: 'Lieu',
              help: 'Aide',
              searchHelp: 'Aide',
              placeholder: 'Ville',
              emptyLabel: 'Rien',
              allLabel: 'Tout le pays',
              quarterRequired: quarterRequired,
            ),
          ),
          child: const Text('ouvrir'),
        ),
      ),
    ));
    await tester.tap(find.text('ouvrir'));
    await tester.pumpAndSettle();
  }

  testWidgets('a city opens its quarters, and a quarter is chosen', (tester) async {
    await open(tester);
    expect(find.text('2 quartiers'), findsOneWidget);

    await tester.tap(find.text('Douala'));
    await tester.pumpAndSettle();
    expect(find.text('Quartiers de Douala'), findsOneWidget);
    expect(find.text('Tout le pays'), findsNothing);
    expect(repo.locationCalls.last, (countryCode: 'CM', cityId: 'dla', q: ''));

    await tester.tap(find.text('Akwa'));
    await tester.pumpAndSettle();
    expect(result!.value!.label, 'Douala, Akwa');
  });

  testWidgets('the whole city can be kept, and the user can go back to the cities', (tester) async {
    await open(tester);
    await tester.tap(find.text('Douala'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('place-back')));
    await tester.pumpAndSettle();
    expect(find.text('Edéa'), findsOneWidget);

    await tester.tap(find.text('Douala'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Toute la ville de Douala'));
    await tester.pumpAndSettle();
    expect(result!.value!.id, 'dla');
  });

  testWidgets('a city without known quarters is chosen at once', (tester) async {
    await open(tester);
    await tester.tap(find.text('Edéa'));
    await tester.pumpAndSettle();
    expect(result!.value!.id, 'edea');
  });

  testWidgets('a quarter coverage does not offer the whole city', (tester) async {
    await open(tester, quarterRequired: true);
    await tester.tap(find.text('Douala'));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('place-whole-city')), findsNothing);
    expect(find.text('Deïdo'), findsOneWidget);
  });
}
