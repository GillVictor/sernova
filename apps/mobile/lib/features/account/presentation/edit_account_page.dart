import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/field_label.dart';
import '../data/account_repository.dart';
import '../domain/account_summary.dart';
import 'edit_account_controller.dart';

/// "Modifier mes informations" (EP-010): display name and e-mail. The phone
/// number and the language cannot be changed here (OP-46).
class EditAccountPage extends StatefulWidget {
  const EditAccountPage({super.key, required this.account, required this.current});

  final AccountRepository account;
  final AccountSummary current;

  @override
  State<EditAccountPage> createState() => _EditAccountPageState();
}

class _EditAccountPageState extends State<EditAccountPage> {
  late final EditAccountController _c =
      EditAccountController(account: widget.account, current: widget.current);
  late final _name = TextEditingController(text: widget.current.displayName);
  late final _email = TextEditingController(text: widget.current.email ?? '');
  bool _submitted = false;

  @override
  void dispose() {
    _c.dispose();
    _name.dispose();
    _email.dispose();
    super.dispose();
  }

  String _v(String key) => Strings.t('account.edit.validation.$key');

  String? get _nameLocal => _name.text.trim().isEmpty ? _v('displayNameRequired') : null;

  String? get _emailLocal {
    final e = _email.text.trim();
    if (e.isEmpty) return (widget.current.email ?? '').isEmpty ? null : _v('emailCannotBeEmpty');
    return (e.contains('@') && !e.contains(RegExp(r'\s'))) ? null : _v('emailFormat');
  }

  String? _server(String field) =>
      (_c.failure?.fieldErrors.any((e) => e.field.toLowerCase() == field.toLowerCase()) ?? false)
          ? _v('fieldRejected')
          : null;

  Future<void> _save() async {
    setState(() => _submitted = true);
    if (_nameLocal != null || _emailLocal != null) return;
    final messenger = ScaffoldMessenger.of(context);
    final navigator = Navigator.of(context);
    final ok = await _c.save(displayName: _name.text, email: _email.text);
    if (!ok || !mounted) return;
    navigator.pop(true);
    messenger.showSnackBar(SnackBar(content: Text(Strings.t('account.edit.saved'))));
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: Text(Strings.t('account.edit.title'))),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 420),
              child: ListenableBuilder(
                listenable: _c,
                builder: (context, _) {
                  final failure = _c.failure;
                  return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    FieldLabel(
                      label: Strings.t('account.edit.fields.displayName.label'),
                      help: Strings.t('account.edit.fields.displayName.help'),
                    ),
                    const SizedBox(height: 4),
                    TextField(
                      key: const Key('edit-account-name'),
                      controller: _name,
                      enabled: !_c.busy,
                      textInputAction: TextInputAction.next,
                      textCapitalization: TextCapitalization.words,
                      inputFormatters: [LengthLimitingTextInputFormatter(60)],
                      decoration: InputDecoration(
                        hintText: Strings.t('account.edit.fields.displayName.placeholder'),
                        errorText: _submitted ? (_nameLocal ?? _server('displayName')) : null,
                      ),
                    ),
                    const SizedBox(height: 16),
                    FieldLabel(
                      label: Strings.t('account.edit.fields.email.label'),
                      help: Strings.t('account.edit.fields.email.help'),
                      optional: true,
                    ),
                    const SizedBox(height: 4),
                    TextField(
                      key: const Key('edit-account-email'),
                      controller: _email,
                      enabled: !_c.busy,
                      keyboardType: TextInputType.emailAddress,
                      textInputAction: TextInputAction.done,
                      inputFormatters: [LengthLimitingTextInputFormatter(254)],
                      onSubmitted: (_) => _save(),
                      decoration: InputDecoration(
                        hintText: Strings.t('account.edit.fields.email.placeholder'),
                        errorText: _submitted ? (_emailLocal ?? _server('email')) : null,
                      ),
                    ),
                    if (failure != null) ...[
                      const SizedBox(height: 16),
                      Semantics(
                        liveRegion: true,
                        child: Text(
                          Strings.error(failure.code, retryAfterSeconds: failure.retryAfterSeconds),
                          style: t.bodyMedium?.copyWith(color: AppColors.danger),
                        ),
                      ),
                    ],
                    if (_c.nothingToSave && failure == null) ...[
                      const SizedBox(height: 16),
                      Semantics(
                        liveRegion: true,
                        child: Text(Strings.t('account.edit.nothingToSave'), style: t.bodyMedium),
                      ),
                    ],
                    const SizedBox(height: 24),
                    FilledButton(
                      key: const Key('edit-account-save'),
                      onPressed: _c.busy ? null : _save,
                      child: _c.busy
                          ? const SizedBox(
                              height: 20,
                              width: 20,
                              child: CircularProgressIndicator(strokeWidth: 2),
                            )
                          : Text(Strings.t('account.edit.save')),
                    ),
                  ]);
                },
              ),
            ),
          ),
        ),
      ),
    );
  }
}
