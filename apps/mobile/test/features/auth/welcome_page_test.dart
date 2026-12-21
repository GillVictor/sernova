import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/auth/data/token_store.dart';
import 'package:servnova_mobile/features/auth/presentation/auth_gate.dart';
import 'package:servnova_mobile/features/auth/presentation/login_page.dart';
import 'package:servnova_mobile/features/auth/presentation/session_controller.dart';
import 'package:servnova_mobile/features/auth/presentation/welcome_page.dart';
import 'package:servnova_mobile/shell/app_role.dart';

import '../../support/stub_auth.dart';

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  late SessionController session;
  late ValueNotifier<AppRole?> chosen;
  AppRole? openedWith;

  Future<void> pumpGate(WidgetTester tester) async {
    tester.view.physicalSize = const Size(800, 1500);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(MaterialApp(
      theme: AppTheme.light(),
      home: AuthGate(
        session: session,
        chosenRole: chosen,
        signedInBuilder: (_) {
          openedWith = chosen.value;
          return const Scaffold(body: Text('signed-in-area'));
        },
      ),
    ));
    await session.restore();
    await tester.pumpAndSettle();
  }

  setUp(() {
    session = SessionController(auth: StubAuthRepository(), store: InMemoryTokenStore());
    chosen = ValueNotifier(null);
    openedWith = null;
  });

  tearDown(() {
    session.dispose();
    chosen.dispose();
  });

  testWidgets('signed out: "Qui êtes-vous ?" first, with the three actors and the admin note', (tester) async {
    await pumpGate(tester);
    expect(find.byType(WelcomePage), findsOneWidget);
    expect(find.byType(LoginPage), findsNothing);
    for (final r in AppRole.values) {
      expect(find.text(Strings.t('auth.welcome.${r.name}.title')), findsOneWidget);
    }
    expect(find.text(Strings.t('auth.welcome.admin')), findsOneWidget);
  });

  testWidgets('choosing an actor opens the login of that space, which can go back', (tester) async {
    await pumpGate(tester);
    await tester.tap(find.byKey(const Key('welcome-provider')));
    await tester.pumpAndSettle();

    expect(find.byType(LoginPage), findsOneWidget);
    expect(find.text(Strings.t('auth.login.as.provider')), findsOneWidget);

    await tester.tap(find.byKey(const Key('login-change-role')));
    await tester.pumpAndSettle();
    expect(find.byType(WelcomePage), findsOneWidget);
    expect(chosen.value, isNull);
  });

  testWidgets('the chosen actor reaches the signed-in area and is kept after logout', (tester) async {
    await pumpGate(tester);
    await tester.tap(find.byKey(const Key('welcome-courier')));
    await tester.pumpAndSettle();
    await session.login(phone: 'p', password: 'x');
    await tester.pumpAndSettle();
    expect(find.text('signed-in-area'), findsOneWidget);
    expect(openedWith, AppRole.courier);

    await session.logout();
    await tester.pumpAndSettle();
    expect(find.byType(LoginPage), findsOneWidget);
    expect(find.text(Strings.t('auth.login.as.courier')), findsOneWidget);
  });
}
