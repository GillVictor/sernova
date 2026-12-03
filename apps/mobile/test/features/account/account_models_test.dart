import 'package:flutter_test/flutter_test.dart';
import 'package:servnova_mobile/features/account/domain/account_summary.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';

void main() {
  test('AccountSummary reads the own e-mail when EP-009 gives it', () {
    final a = AccountSummary.fromJson({
      'user': {'displayName': 'Awa N.', 'email': 'awa@example.com'},
      'providerStatus': 'Actif',
    });
    expect(a.displayName, 'Awa N.');
    expect(a.email, 'awa@example.com');
    expect(a.providerStatus, ProviderStatus.active);
  });

  test('a missing e-mail is null', () {
    final a = AccountSummary.fromJson({'user': {'displayName': 'Awa N.'}, 'providerStatus': 'Actif'});
    expect(a.email, isNull);
  });

  group('AccountChanges.between', () {
    const current = AccountSummary(
      displayName: 'Awa N.',
      email: 'awa@example.com',
      providerStatus: ProviderStatus.unknown,
    );

    test('only the changed fields, trimmed', () {
      expect(AccountChanges.between(current, displayName: ' Awa Nzila ', email: 'awa@example.com').values,
          {'displayName': 'Awa Nzila'});
      expect(AccountChanges.between(current, displayName: 'Awa N.', email: ' new@example.com ').values,
          {'email': 'new@example.com'});
    });

    test('nothing changed gives an empty set', () {
      expect(AccountChanges.between(current, displayName: ' Awa N. ', email: 'awa@example.com').isEmpty, isTrue);
    });

    test('an empty e-mail stays "no change" when there was none', () {
      const none = AccountSummary(displayName: 'Awa N.', providerStatus: ProviderStatus.unknown);
      expect(AccountChanges.between(none, displayName: 'Awa N.', email: '  ').isEmpty, isTrue);
    });
  });
}
