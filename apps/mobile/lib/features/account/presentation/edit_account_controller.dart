import 'package:flutter/foundation.dart';

import '../../../core/api/api_failure.dart';
import '../data/account_repository.dart';
import '../domain/account_summary.dart';

/// State of "Modifier mes informations" (EP-010). Sends only what changed.
class EditAccountController extends ChangeNotifier {
  EditAccountController({required AccountRepository account, required this.current}) : _account = account;

  final AccountRepository _account;

  /// The account as loaded (EP-009), the reference for "what changed".
  final AccountSummary current;

  bool busy = false;
  ApiFailure? failure;

  /// True when the last save found nothing to send.
  bool nothingToSave = false;

  bool _disposed = false;

  /// True when the server accepted the changes. False when nothing changed
  /// (no call is made), when it failed, or when a save is already running.
  Future<bool> save({required String displayName, required String email}) async {
    if (busy) return false;
    final changes = AccountChanges.between(current, displayName: displayName, email: email);
    failure = null;
    nothingToSave = changes.isEmpty;
    if (changes.isEmpty) {
      _notify();
      return false;
    }
    busy = true;
    _notify();
    try {
      await _account.updateMe(changes);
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
