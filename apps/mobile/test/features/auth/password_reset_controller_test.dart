import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/features/auth/presentation/password_reset_controller.dart';

import '../../support/stub_auth.dart';

void main() {
  test('requestCode normalizes the number and reports success', () async {
    final auth = StubAuthRepository();
    final c = PasswordResetController(auth: auth);
    expect(await c.requestCode(' +242 06 123-45.67 '), isTrue);
    expect(auth.forgotCalls, ['+242061234567']);
    expect(c.busy, isFalse);
    expect(c.failure, isNull);
  });

  test('a rate-limited request keeps its code and delay', () async {
    final auth = StubAuthRepository()
      ..forgotError = const ApiException(status: 429, code: 'RATE_LIMITED', retryAfterSeconds: 60);
    final c = PasswordResetController(auth: auth);
    expect(await c.requestCode('+242061234567'), isFalse);
    expect(c.failure?.code, 'RATE_LIMITED');
    expect(c.failure?.retryAfterSeconds, 60);
  });

  test('reset sends phone, code and new password, and does not sign in', () async {
    final auth = StubAuthRepository();
    final c = PasswordResetController(auth: auth);
    expect(await c.reset(phone: '+242 061234567', code: ' 123456 ', newPassword: 'new-pw'), isTrue);
    expect(auth.resetCalls.single, (phone: '+242061234567', code: '123456', newPassword: 'new-pw'));
    expect(auth.loginCalls, isEmpty);
  });

  test('CODE_INVALID and CODE_EXPIRED are surfaced', () async {
    for (final code in ['CODE_INVALID', 'CODE_EXPIRED']) {
      final auth = StubAuthRepository()..resetError = ApiException(status: 422, code: code);
      final c = PasswordResetController(auth: auth);
      expect(await c.reset(phone: '+242061234567', code: '1', newPassword: 'x'), isFalse);
      expect(c.failure?.code, code);
    }
  });

  test('a new attempt clears the previous failure', () async {
    final auth = StubAuthRepository()..resetError = const ApiException(status: 422, code: 'CODE_INVALID');
    final c = PasswordResetController(auth: auth);
    await c.reset(phone: '+242061234567', code: '1', newPassword: 'x');
    auth.resetError = null;
    expect(await c.reset(phone: '+242061234567', code: '2', newPassword: 'x'), isTrue);
    expect(c.failure, isNull);
  });

  test('a second call while busy does nothing', () async {
    final auth = StubAuthRepository();
    final c = PasswordResetController(auth: auth);
    final first = c.requestCode('+242061234567');
    expect(await c.requestCode('+242061234567'), isFalse);
    await first;
    expect(auth.forgotCalls, hasLength(1));
  });
}
