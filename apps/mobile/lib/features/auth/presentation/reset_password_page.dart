import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/field_label.dart';
import 'password_reset_controller.dart';

/// "Nouveau mot de passe" (UC01, EP-008): the SMS code and the new password.
/// On success the user goes back to the login page, where a message confirms
/// the change (the reset does not sign in).
class ResetPasswordPage extends StatefulWidget {
  const ResetPasswordPage({super.key, required this.controller, required this.phone});

  final PasswordResetController controller;

  /// The normalized (E.164) number the code was sent to.
  final String phone;

  @override
  State<ResetPasswordPage> createState() => _ResetPasswordPageState();
}

class _ResetPasswordPageState extends State<ResetPasswordPage> {
  final _code = TextEditingController();
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  bool _showPassword = false;
  bool _submitted = false;
  bool _resent = false;

  @override
  void initState() {
    super.initState();
    widget.controller.clearFailure();
  }

  @override
  void dispose() {
    _code.dispose();
    _password.dispose();
    _confirm.dispose();
    super.dispose();
  }

  String _v(String key) => Strings.t('auth.reset.validation.$key');

  String? get _codeIssue => _submitted && _code.text.trim().isEmpty ? _v('codeRequired') : null;
  String? get _passwordIssue => _submitted && _password.text.isEmpty ? _v('passwordRequired') : null;
  String? get _confirmIssue =>
      _submitted && _password.text.isNotEmpty && _confirm.text != _password.text
          ? _v('passwordMismatch')
          : null;

  bool get _valid =>
      _code.text.trim().isNotEmpty && _password.text.isNotEmpty && _confirm.text == _password.text;

  Future<void> _submit() async {
    setState(() {
      _submitted = true;
      _resent = false;
    });
    if (!_valid) return;
    final messenger = ScaffoldMessenger.of(context);
    final navigator = Navigator.of(context);
    final ok = await widget.controller.reset(
      phone: widget.phone,
      code: _code.text,
      newPassword: _password.text,
    );
    if (!ok || !mounted) return;
    navigator.popUntil((route) => route.isFirst);
    messenger.showSnackBar(SnackBar(content: Text(Strings.t('auth.reset.done'))));
  }

  Future<void> _resend() async {
    final ok = await widget.controller.requestCode(widget.phone);
    if (mounted) setState(() => _resent = ok);
  }

  Widget _passwordField({
    required String name,
    required Key fieldKey,
    required TextEditingController controller,
    required String? error,
    required bool busy,
    TextInputAction action = TextInputAction.next,
    Widget? suffix,
    VoidCallback? onSubmitted,
  }) =>
      Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        FieldLabel(
          label: Strings.t('auth.reset.fields.$name.label'),
          help: Strings.t('auth.reset.fields.$name.help'),
        ),
        const SizedBox(height: 4),
        TextField(
          key: fieldKey,
          controller: controller,
          enabled: !busy,
          obscureText: !_showPassword,
          enableSuggestions: false,
          autocorrect: false,
          textInputAction: action,
          autofillHints: const [AutofillHints.newPassword],
          onSubmitted: onSubmitted == null ? null : (_) => onSubmitted(),
          decoration: InputDecoration(
            hintText: Strings.t('auth.reset.fields.$name.placeholder'),
            errorText: error,
            suffixIcon: suffix,
          ),
        ),
      ]);

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: Text(Strings.t('auth.reset.title'))),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 420),
              child: ListenableBuilder(
                listenable: widget.controller,
                builder: (context, _) {
                  final c = widget.controller;
                  final failure = c.failure;
                  return AutofillGroup(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Text(
                          Strings.t('auth.reset.intro', params: {'phone': widget.phone}),
                          textAlign: TextAlign.center,
                          style: t.bodyMedium,
                        ),
                        const SizedBox(height: 24),
                        FieldLabel(
                          label: Strings.t('auth.reset.fields.code.label'),
                          help: Strings.t('auth.reset.fields.code.help'),
                        ),
                        const SizedBox(height: 4),
                        TextField(
                          key: const Key('reset-code'),
                          controller: _code,
                          enabled: !c.busy,
                          keyboardType: TextInputType.number,
                          textInputAction: TextInputAction.next,
                          autofillHints: const [AutofillHints.oneTimeCode],
                          decoration: InputDecoration(
                            hintText: Strings.t('auth.reset.fields.code.placeholder'),
                            errorText: _codeIssue,
                          ),
                        ),
                        const SizedBox(height: 16),
                        _passwordField(
                          name: 'newPassword',
                          fieldKey: const Key('reset-password'),
                          controller: _password,
                          error: _passwordIssue,
                          busy: c.busy,
                          suffix: IconButton(
                            tooltip: Strings.t(_showPassword
                                ? 'auth.reset.fields.newPassword.hide'
                                : 'auth.reset.fields.newPassword.show'),
                            icon: Icon(_showPassword ? Icons.visibility_off : Icons.visibility),
                            onPressed: () => setState(() => _showPassword = !_showPassword),
                          ),
                        ),
                        const SizedBox(height: 16),
                        _passwordField(
                          name: 'confirmPassword',
                          fieldKey: const Key('reset-confirm'),
                          controller: _confirm,
                          error: _confirmIssue,
                          busy: c.busy,
                          action: TextInputAction.done,
                          onSubmitted: _submit,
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
                        if (_resent && failure == null) ...[
                          const SizedBox(height: 16),
                          Semantics(
                            liveRegion: true,
                            child: Text(Strings.t('auth.reset.resent'), style: t.bodyMedium),
                          ),
                        ],
                        const SizedBox(height: 24),
                        FilledButton(
                          key: const Key('reset-submit'),
                          onPressed: c.busy ? null : _submit,
                          child: c.busy
                              ? const SizedBox(
                                  height: 20,
                                  width: 20,
                                  child: CircularProgressIndicator(strokeWidth: 2),
                                )
                              : Text(Strings.t('auth.reset.submit')),
                        ),
                        TextButton(
                          key: const Key('reset-resend'),
                          onPressed: c.busy ? null : _resend,
                          child: Text(Strings.t('auth.reset.resend')),
                        ),
                      ],
                    ),
                  );
                },
              ),
            ),
          ),
        ),
      ),
    );
  }
}
