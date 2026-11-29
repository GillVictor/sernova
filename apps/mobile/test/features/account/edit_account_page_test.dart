import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/account/domain/account_summary.dart';
import 'package:servnova_mobile/features/account/presentation/edit_account_page.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';

import '../../support/stub_space.dart';

const current = AccountSummary(
  displayName: 'Awa N.',
  email: 'awa@example.com',
  providerStatus: ProviderStatus.unknown,
);

Future<List<bool>> pumpPage(WidgetTester tester, StubSpace s, {AccountSummary me = current}) async {
  tester.view.physicalSize = const Size(800, 2000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final popped = <bool>[];
  await tester.pumpWidget(MaterialApp(
    theme: AppTheme.light(),
    home: Builder(
      builder: (context) => Scaffold(
        body: TextButton(
          key: const Key('open'),
          onPressed: () async {
            final r = await Navigator.of(context).push<bool>(MaterialPageRoute<bool>(
              builder: (_) => EditAccountPage(account: s, current: me),
            ));
            if (r != null) popped.add(r);
          },
          child: const Text('open'),
        ),
      ),
    ),
  ));
  await tester.tap(find.byKey(const Key('open')));
  await tester.pumpAndSettle();
  return popped;
}

String text(WidgetTester tester, String key) =>
    tester.widget<TextField>(find.byKey(Key(key))).controller!.text;

Future<void> save(WidgetTester tester) async {
  await tester.tap(find.byKey(const Key('edit-account-save')));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  testWidgets('prefills the form and has a help tooltip on each field', (tester) async {
    await pumpPage(tester, StubSpace());
    expect(text(tester, 'edit-account-name'), 'Awa N.');
    expect(text(tester, 'edit-account-email'), 'awa@example.com');
    for (final f in ['displayName', 'email']) {
      expect(find.byTooltip(Strings.t('account.edit.fields.$f.help')), findsOneWidget, reason: f);
    }
  });

  testWidgets('saving a new name sends only the name, confirms and closes', (tester) async {
    final s = StubSpace();
    final popped = await pumpPage(tester, s);
    await tester.enterText(find.byKey(const Key('edit-account-name')), 'Awa Nzila');
    await save(tester);
    expect(s.accountUpdates.single.values, {'displayName': 'Awa Nzila'});
    expect(popped, [true]);
    expect(find.text(Strings.t('account.edit.saved')), findsOneWidget);
  });

  testWidgets('no change: a message, nothing sent, the page stays', (tester) async {
    final s = StubSpace();
    await pumpPage(tester, s);
    await save(tester);
    expect(s.accountUpdates, isEmpty);
    expect(find.text(Strings.t('account.edit.nothingToSave')), findsOneWidget);
    expect(find.byType(EditAccountPage), findsOneWidget);
  });

  testWidgets('an empty name and a malformed e-mail are refused locally', (tester) async {
    final s = StubSpace();
    await pumpPage(tester, s);
    await tester.enterText(find.byKey(const Key('edit-account-name')), '  ');
    await tester.enterText(find.byKey(const Key('edit-account-email')), 'not-an-email');
    await save(tester);
    expect(find.text(Strings.t('account.edit.validation.displayNameRequired')), findsOneWidget);
    expect(find.text(Strings.t('account.edit.validation.emailFormat')), findsOneWidget);
    expect(s.accountUpdates, isEmpty);
  });

  testWidgets('an existing e-mail cannot be emptied (no way to remove it in the contract)', (tester) async {
    final s = StubSpace();
    await pumpPage(tester, s);
    await tester.enterText(find.byKey(const Key('edit-account-email')), '');
    await save(tester);
    expect(find.text(Strings.t('account.edit.validation.emailCannotBeEmpty')), findsOneWidget);
    expect(s.accountUpdates, isEmpty);
  });

  testWidgets('adding an e-mail when there was none is allowed', (tester) async {
    final s = StubSpace();
    await pumpPage(tester, s,
        me: const AccountSummary(displayName: 'Awa N.', providerStatus: ProviderStatus.unknown));
    await tester.enterText(find.byKey(const Key('edit-account-email')), 'awa@example.com');
    await save(tester);
    expect(s.accountUpdates.single.values, {'email': 'awa@example.com'});
  });

  testWidgets('a field rejected by the server is marked; the page stays', (tester) async {
    final s = StubSpace()
      ..updateAccountError = const ApiException(
        status: 422,
        code: 'VALIDATION_FAILED',
        fieldErrors: [FieldError(field: 'email', code: 'INVALID')],
      );
    await pumpPage(tester, s);
    await tester.enterText(find.byKey(const Key('edit-account-email')), 'bad@example.com');
    await save(tester);
    expect(find.text(Strings.t('account.edit.validation.fieldRejected')), findsOneWidget);
    expect(find.byType(EditAccountPage), findsOneWidget);
  });

  testWidgets('a network error is shown and the page stays', (tester) async {
    final s = StubSpace()..updateAccountError = const NetworkException();
    await pumpPage(tester, s);
    await tester.enterText(find.byKey(const Key('edit-account-name')), 'Awa Nzila');
    await save(tester);
    expect(find.text(Strings.error('NETWORK')), findsOneWidget);
    expect(find.byType(EditAccountPage), findsOneWidget);
  });
}
