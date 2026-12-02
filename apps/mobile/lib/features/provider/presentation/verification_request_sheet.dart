import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/files/picked_file.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/help_tooltip.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../data/provider_repository.dart';
import '../domain/provider_models.dart';
import 'verification_request_controller.dart';

/// Bottom sheet to ask for a verification (UC02, EP-024 + EP-017). Pops `true`
/// once the request is accepted; dismissing it returns null.
class VerificationRequestSheet extends StatefulWidget {
  const VerificationRequestSheet({
    super.key,
    required this.provider,
    required this.files,
    required this.type,
  });

  final ProviderRepository provider;
  final FileSource files;
  final VerificationType type;

  @override
  State<VerificationRequestSheet> createState() => _VerificationRequestSheetState();
}

class _VerificationRequestSheetState extends State<VerificationRequestSheet> {
  late final VerificationRequestController _c = VerificationRequestController(
    provider: widget.provider,
    files: widget.files,
    type: widget.type,
  );

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  String get _kind => widget.type == VerificationType.identity ? 'identity' : 'activity';

  Future<void> _send() async {
    final navigator = Navigator.of(context);
    if (await _c.send() && mounted) navigator.pop(true);
  }

  String? _error() {
    if (_c.missingFile) return Strings.t('provider.profile.verification.request.missingFile');
    if (_c.emptyFile) return Strings.t('provider.profile.verification.request.emptyFile');
    final f = _c.failure;
    return f == null ? null : Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds);
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return SheetFrame(
      title: Strings.t('provider.profile.verification.request.$_kind.title'),
      help: Strings.t('provider.profile.verification.request.$_kind.help'),
      child: ListenableBuilder(
        listenable: _c,
        builder: (context, _) {
          final error = _error();
          return SingleChildScrollView(
            padding: const EdgeInsets.fromLTRB(20, 4, 20, 20),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(Strings.t('provider.profile.verification.request.$_kind.intro'),
                  style: t.bodyMedium?.copyWith(color: AppColors.muted)),
              const SizedBox(height: 16),
              Row(children: [
                Expanded(
                  child: OutlinedButton.icon(
                    key: const Key('verification-pick'),
                    onPressed: _c.busy ? null : _c.pick,
                    icon: const Icon(Icons.attach_file),
                    label: Text(Strings.t(_c.file == null
                        ? 'provider.profile.verification.request.pick'
                        : 'provider.profile.verification.request.change')),
                  ),
                ),
                HelpTooltip(Strings.t('provider.profile.verification.request.fileHelp')),
              ]),
              if (_c.file != null)
                Padding(
                  padding: const EdgeInsets.only(top: 8),
                  child: Text(_c.file!.name, style: t.bodyMedium?.copyWith(fontWeight: FontWeight.w600)),
                ),
              if (error != null)
                Padding(
                  padding: const EdgeInsets.only(top: 8),
                  child: Text(error, style: const TextStyle(color: AppColors.danger)),
                ),
              const SizedBox(height: 20),
              FilledButton(
                key: const Key('verification-send'),
                onPressed: _c.busy ? null : _send,
                child: _c.busy
                    ? const SizedBox(
                        height: 20,
                        width: 20,
                        child: CircularProgressIndicator(strokeWidth: 2),
                      )
                    : Text(Strings.t('provider.profile.verification.request.send')),
              ),
            ]),
          );
        },
      ),
    );
  }
}
