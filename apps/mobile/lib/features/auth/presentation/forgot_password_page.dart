import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/field_label.dart';
import '../domain/phone_number.dart';
import 'password_reset_controller.dart';
import 'reset_password_page.dart';

/// "Mot de passe oublié" (UC01, EP-007): asks for the number, then opens the
/// page where the SMS code and the new password are entered.
class ForgotPasswordPage extends StatefulWidget {
  const ForgotPasswordPage({super.key, required this.controller, this.initialPhone = ''});

  final PasswordResetController controller;
  final String initialPhone;

  @override
  State<ForgotPasswordPage> createState() => _ForgotPasswordPageState();
}

class _ForgotPasswordPageState extends State<ForgotPasswordPage> {
  late final _phone = TextEditingController(text: widget.initialPhone);
  bool _submitted = false;

  @override
  void initState() {
    super.initState();
    widget.controller.clearFailure();
  }

  @override
  void dispose() {
    _phone.dispose();
    super.dispose();
  }

  String? get _phoneIssue {
    if (!_submitted) return null;
    final p = PhoneNumber.normalize(_phone.text);
    if (p.isEmpty) return Strings.t('auth.forgot.validation.phoneRequired');
    if (!PhoneNumber.isE164(p)) return Strings.t('auth.forgot.validation.phoneFormat');
    return null;
  }

  Future<void> _submit() async {
    setState(() => _submitted = true);
    final phone = PhoneNumber.normalize(_phone.text);
    if (!PhoneNumber.isE164(phone)) return;
    final ok = await widget.controller.requestCode(phone);
    if (ok && mounted) {
      await Navigator.of(context).push(MaterialPageRoute<void>(
        builder: (_) => ResetPasswordPage(controller: widget.controller, phone: phone),
      ));
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: Text(Strings.t('auth.forgot.title'))),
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
                  return Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text(
                        Strings.t('auth.forgot.intro'),
                        textAlign: TextAlign.center,
                        style: t.bodyMedium?.copyWith(color: AppColors.muted),
                      ),
                      const SizedBox(height: 24),
                      FieldLabel(
                        label: Strings.t('auth.forgot.fields.phone.label'),
                        help: Strings.t('auth.forgot.fields.phone.help'),
                      ),
                      const SizedBox(height: 4),
                      TextField(
                        key: const Key('forgot-phone'),
                        controller: _phone,
                        enabled: !c.busy,
                        keyboardType: TextInputType.phone,
                        textInputAction: TextInputAction.done,
                        autofillHints: const [AutofillHints.telephoneNumber],
                        onSubmitted: (_) => _submit(),
                        decoration: InputDecoration(
                          hintText: Strings.t('auth.forgot.fields.phone.placeholder'),
                          errorText: _phoneIssue,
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
                      const SizedBox(height: 24),
                      FilledButton(
                        key: const Key('forgot-submit'),
                        onPressed: c.busy ? null : _submit,
                        child: c.busy
                            ? const SizedBox(
                                height: 20,
                                width: 20,
                                child: CircularProgressIndicator(strokeWidth: 2),
                              )
                            : Text(Strings.t('auth.forgot.submit')),
                      ),
                    ],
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
