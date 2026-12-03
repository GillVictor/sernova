import 'package:flutter/foundation.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/files/picked_file.dart';
import '../data/provider_repository.dart';
import '../domain/provider_models.dart';

/// State of the verification request sheet (EP-024 + EP-017): choose one file,
/// send it. The chosen file is kept after a refusal so the user can retry.
class VerificationRequestController extends ChangeNotifier {
  VerificationRequestController({
    required ProviderRepository provider,
    required FileSource files,
    required this.type,
  })  : _provider = provider,
        _files = files;

  final ProviderRepository _provider;
  final FileSource _files;
  final VerificationType type;

  PickedFile? file;
  bool busy = false;
  ApiFailure? failure;

  /// Local checks, shown on the file field.
  bool missingFile = false;
  bool emptyFile = false;

  bool _disposed = false;

  Future<void> pick() async {
    if (busy) return;
    failure = null;
    try {
      final picked = await _files.pick();
      if (picked != null) {
        file = picked;
        missingFile = false;
        emptyFile = false;
      }
    } catch (_) {
      failure = const ApiFailure('UNKNOWN');
    }
    _notify();
  }

  /// True when the request was accepted. A second call while one is running
  /// does nothing.
  Future<bool> send() async {
    final f = file;
    if (busy) return false;
    missingFile = f == null;
    emptyFile = f != null && f.bytes.isEmpty;
    failure = null;
    if (f == null || emptyFile) {
      _notify();
      return false;
    }
    busy = true;
    _notify();
    try {
      await _provider.requestVerification(type: type, file: f);
      busy = false;
      _notify();
      return true;
    } catch (e) {
      failure = ApiFailure.from(e);
    }
    busy = false;
    _notify();
    return false;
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
