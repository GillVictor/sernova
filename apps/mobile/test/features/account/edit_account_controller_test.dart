import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/features/account/domain/account_summary.dart';
import 'package:servnova_mobile/features/account/presentation/edit_account_controller.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';

import '../../support/stub_space.dart';

const current = AccountSummary(
  displayName: 'Awa N.',
  email: 'awa@example.com',
  providerStatus: ProviderStatus.unknown,
);

void main() {
  test('save sends only what changed and reports success', () async {
    final s = StubSpace();
    final c = EditAccountController(account: s, current: current);
    expect(await c.save(displayName: 'Awa Nzila', email: 'awa@example.com'), isTrue);
    expect(s.accountUpdates.single.values, {'displayName': 'Awa Nzila'});
    expect(c.busy, isFalse);
    expect(c.failure, isNull);
  });

  test('nothing changed: no call, nothingToSave is set', () async {
    final s = StubSpace();
    final c = EditAccountController(account: s, current: current);
    expect(await c.save(displayName: 'Awa N.', email: 'awa@example.com'), isFalse);
    expect(s.accountUpdates, isEmpty);
    expect(c.nothingToSave, isTrue);
  });

  test('a rejected field is kept with the failure', () async {
    final s = StubSpace()
      ..updateAccountError = const ApiException(
        status: 422,
        code: 'VALIDATION_FAILED',
        fieldErrors: [FieldError(field: 'email', code: 'INVALID')],
      );
    final c = EditAccountController(account: s, current: current);
    expect(await c.save(displayName: 'Awa N.', email: 'bad@example.com'), isFalse);
    expect(c.failure?.fieldErrors.single.field, 'email');
  });

  test('another failure keeps its code, and a new attempt clears it', () async {
    final s = StubSpace()..updateAccountError = const NetworkException();
    final c = EditAccountController(account: s, current: current);
    await c.save(displayName: 'Awa Nzila', email: 'awa@example.com');
    expect(c.failure?.code, 'NETWORK');
    s.updateAccountError = null;
    expect(await c.save(displayName: 'Awa Nzila', email: 'awa@example.com'), isTrue);
    expect(c.failure, isNull);
  });

  test('a second call while busy does nothing', () async {
    final s = StubSpace();
    final c = EditAccountController(account: s, current: current);
    final first = c.save(displayName: 'Awa Nzila', email: 'awa@example.com');
    expect(await c.save(displayName: 'Autre', email: 'awa@example.com'), isFalse);
    await first;
    expect(s.accountUpdates, hasLength(1));
  });
}
