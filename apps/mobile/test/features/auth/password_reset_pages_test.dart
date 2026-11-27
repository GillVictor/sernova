import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/theme/app_theme.dart';
import 'package:servnova_mobile/features/auth/data/token_store.dart';
import 'package:servnova_mobile/features/auth/presentation/login_page.dart';
import 'package:servnova_mobile/features/auth/presentation/password_reset_controller.dart';
import 'package:servnova_mobile/features/auth/presentation/reset_password_page.dart';
import 'package:servnova_mobile/features/auth/presentation/forgot_password_page.dart';
import 'package:servnova_mobile/features/auth/presentation/session_controller.dart';

import '../../support/stub_auth.dart';

const forgotLink = Key('login-forgot-password');

Future<PasswordResetController> pumpLogin(
  WidgetTester tester,
  StubAuthRepository auth, {
  bool withReset = true,
}) async {
  tester.view.physicalSize = const Size(800, 2200);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final session = SessionController(auth: auth, store: InMemoryTokenStore());
  final reset = PasswordResetController(auth: auth);
  addTearDown(() {
    reset.dispose();
    session.dispose();
  });
  await tester.pumpWidget(MaterialApp(
    theme: AppTheme.light(),
    home: LoginPage(session: session, passwordReset: withReset ? reset : null),
  ));
  await tester.pumpAndSettle();
  return reset;
}

Future<void> openForgot(WidgetTester tester, {String? typedPhone}) async {
  if (typedPhone != null) await tester.enterText(find.byKey(const Key('login-phone')), typedPhone);
  await tester.tap(find.byKey(forgotLink));
  await tester.pumpAndSettle();
}

Future<void> requestCode(WidgetTester tester, String phone) async {
  await tester.enterText(find.byKey(const Key('forgot-phone')), phone);
  await tester.tap(find.byKey(const Key('forgot-submit')));
  await tester.pumpAndSettle();
}

Future<void> fillReset(WidgetTester tester, {String code = '123456', String pw = 'new-pw', String? confirm}) async {
  await tester.enterText(find.byKey(const Key('reset-code')), code);
  await tester.enterText(find.byKey(const Key('reset-password')), pw);
  await tester.enterText(find.byKey(const Key('reset-confirm')), confirm ?? pw);
}

Future<void> submitReset(WidgetTester tester) async {
  await tester.tap(find.byKey(const Key('reset-submit')));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  group('login link', () {
    testWidgets('"Mot de passe oublié ?" opens the request page, with the typed number', (tester) async {
      await pumpLogin(tester, StubAuthRepository());
      await openForgot(tester, typedPhone: '+242 06 123 45 67');
      expect(find.byType(ForgotPasswordPage), findsOneWidget);
      expect(tester.widget<TextField>(find.byKey(const Key('forgot-phone'))).controller!.text,
          '+242061234567');
    });

    testWidgets('no link without the reset flow', (tester) async {
      await pumpLogin(tester, StubAuthRepository(), withReset: false);
      expect(find.byKey(forgotLink), findsNothing);
    });
  });

  group('forgot password page', () {
    testWidgets('has a help tooltip on the phone field', (tester) async {
      await pumpLogin(tester, StubAuthRepository());
      await openForgot(tester);
      expect(find.byTooltip(Strings.t('auth.forgot.fields.phone.help')), findsOneWidget);
    });

    testWidgets('an empty or non-international number is refused locally', (tester) async {
      final auth = StubAuthRepository();
      await pumpLogin(tester, auth);
      await openForgot(tester);
      await requestCode(tester, '');
      expect(find.text(Strings.t('auth.forgot.validation.phoneRequired')), findsOneWidget);
      await requestCode(tester, '0612345');
      expect(find.text(Strings.t('auth.forgot.validation.phoneFormat')), findsOneWidget);
      expect(auth.forgotCalls, isEmpty);
    });

    testWidgets('a valid number requests the code and opens the reset page', (tester) async {
      final auth = StubAuthRepository();
      await pumpLogin(tester, auth);
      await openForgot(tester);
      await requestCode(tester, '+242 061234567');
      expect(auth.forgotCalls, ['+242061234567']);
      expect(find.byType(ResetPasswordPage), findsOneWidget);
      expect(find.textContaining('+242061234567'), findsOneWidget);
    });

    testWidgets('RATE_LIMITED is shown and the page stays', (tester) async {
      final auth = StubAuthRepository()
        ..forgotError = const ApiException(status: 429, code: 'RATE_LIMITED', retryAfterSeconds: 30);
      await pumpLogin(tester, auth);
      await openForgot(tester);
      await requestCode(tester, '+242061234567');
      expect(find.text(Strings.error('RATE_LIMITED', retryAfterSeconds: 30)), findsOneWidget);
      expect(find.byType(ResetPasswordPage), findsNothing);
    });
  });

  group('reset password page', () {
    Future<StubAuthRepository> toResetPage(WidgetTester tester, [StubAuthRepository? a]) async {
      final auth = a ?? StubAuthRepository();
      await pumpLogin(tester, auth);
      await openForgot(tester);
      await requestCode(tester, '+242061234567');
      return auth;
    }

    testWidgets('every field has its help tooltip', (tester) async {
      await toResetPage(tester);
      for (final f in ['code', 'newPassword', 'confirmPassword']) {
        expect(find.byTooltip(Strings.t('auth.reset.fields.$f.help')), findsOneWidget, reason: f);
      }
    });

    testWidgets('missing code, missing password and mismatch are refused locally', (tester) async {
      final auth = await toResetPage(tester);
      await submitReset(tester);
      expect(find.text(Strings.t('auth.reset.validation.codeRequired')), findsOneWidget);
      expect(find.text(Strings.t('auth.reset.validation.passwordRequired')), findsOneWidget);

      await fillReset(tester, pw: 'one', confirm: 'two');
      await submitReset(tester);
      expect(find.text(Strings.t('auth.reset.validation.passwordMismatch')), findsOneWidget);
      expect(auth.resetCalls, isEmpty);
    });

    testWidgets('the show button toggles both password fields', (tester) async {
      await toResetPage(tester);
      bool obscured(String key) => tester.widget<TextField>(find.byKey(Key(key))).obscureText;
      expect(obscured('reset-password'), isTrue);
      expect(obscured('reset-confirm'), isTrue);
      await tester.tap(find.byTooltip(Strings.t('auth.reset.fields.newPassword.show')));
      await tester.pump();
      expect(obscured('reset-password'), isFalse);
      expect(obscured('reset-confirm'), isFalse);
    });

    testWidgets('success: back to the login page with a confirmation, nothing signed in', (tester) async {
      final auth = await toResetPage(tester);
      await fillReset(tester);
      await submitReset(tester);

      expect(auth.resetCalls.single, (phone: '+242061234567', code: '123456', newPassword: 'new-pw'));
      expect(find.byType(ResetPasswordPage), findsNothing);
      expect(find.byType(ForgotPasswordPage), findsNothing);
      expect(find.byType(LoginPage), findsOneWidget);
      expect(find.text(Strings.t('auth.reset.done')), findsOneWidget);
      expect(auth.loginCalls, isEmpty);
    });

    for (final code in ['CODE_INVALID', 'CODE_EXPIRED']) {
      testWidgets('$code is shown and the page stays', (tester) async {
        final auth = await toResetPage(
            tester, StubAuthRepository()..resetError = ApiException(status: 422, code: code));
        await fillReset(tester);
        await submitReset(tester);
        expect(find.text(Strings.error(code)), findsOneWidget);
        expect(find.byType(ResetPasswordPage), findsOneWidget);
        expect(auth.resetCalls, hasLength(1));
      });
    }

    testWidgets('"Renvoyer le code" asks for a new code and says so', (tester) async {
      final auth = await toResetPage(tester);
      expect(auth.forgotCalls, hasLength(1));
      await tester.tap(find.byKey(const Key('reset-resend')));
      await tester.pumpAndSettle();
      expect(auth.forgotCalls, ['+242061234567', '+242061234567']);
      expect(find.text(Strings.t('auth.reset.resent')), findsOneWidget);
    });
  });
}
