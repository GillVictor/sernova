import 'package:flutter/foundation.dart';

import '../../../core/api/api_failure.dart';
import '../data/auth_repository.dart';
import '../domain/phone_number.dart';

/// Password reset (UC01): EP-007 asks for an SMS code (the server answers 204
/// whether or not the account exists), EP-008 sets the new password. A reset
/// does not sign the user in: the server revokes every token, so the user logs
/// in again with the new password.
class PasswordResetController extends ChangeNotifier {
  PasswordResetController({required AuthRepository auth}) : _auth = auth;

  final AuthRepository _auth;

  /// True while a request is running; further calls are ignored.
  bool busy = false;

  /// Last failure, to show on the current screen.
  ApiFailure? failure;

  bool _disposed = false;

  /// EP-007. True when the request was accepted (it says nothing about the
  /// account, by design).
  Future<bool> requestCode(String phone) =>
      _run(() => _auth.forgotPassword(PhoneNumber.normalize(phone)));

  /// EP-008. True when the password was changed.
  Future<bool> reset({
    required String phone,
    required String code,
    required String newPassword,
  }) =>
      _run(() => _auth.resetPassword(
            phone: PhoneNumber.normalize(phone),
            code: code.trim(),
            newPassword: newPassword,
          ));

  /// Forgets the last failure without notifying (called while a page is built).
  void clearFailure() => failure = null;

  Future<bool> _run(Future<void> Function() action) async {
    if (busy) return false;
    busy = true;
    failure = null;
    _notify();
    try {
      await action();
      busy = false;
      _notify();
      return true;
    } catch (e) {
      failure = ApiFailure.from(e);
      busy = false;
      _notify();
      return false;
    }
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
