import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/brand_logo.dart';
import '../../../shared/widgets/field_label.dart';
import '../../../shell/app_role.dart';
import '../domain/phone_number.dart';
import 'forgot_password_page.dart';
import 'password_reset_controller.dart';
import 'session_controller.dart';
import 'signup_controller.dart';
import 'signup_page.dart';
import 'verify_phone_page.dart';
import 'welcome_page.dart';

/// "Connexion" (UC01, EP-004). The tokens never reach this widget: it only
/// hands the phone and password to the [SessionController].
class LoginPage extends StatefulWidget {
  const LoginPage({super.key, required this.session, this.signup, this.passwordReset, this.role, this.onChangeRole});

  final SessionController session;

  /// When given, the page offers account creation and phone verification.
  final SignupController? signup;

  /// When given, the page offers "Mot de passe oublié ?".
  final PasswordResetController? passwordReset;

  /// The actor chosen on the welcome page (D85), shown above the title.
  final AppRole? role;

  /// Back to the welcome page; no back arrow when null.
  final VoidCallback? onChangeRole;

  @override
  State<LoginPage> createState() => _LoginPageState();
}

class _LoginPageState extends State<LoginPage> {
  final _phone = TextEditingController();
  final _password = TextEditingController();
  bool _showPassword = false;
  bool _submitted = false;

  @override
  void dispose() {
    _phone.dispose();
    _password.dispose();
    super.dispose();
  }

  String? get _phoneIssue => _submitted && _phone.text.trim().isEmpty ? Strings.t('auth.login.validation.phoneRequired') : null;

  String? get _passwordIssue => _submitted && _password.text.isEmpty ? Strings.t('auth.login.validation.passwordRequired') : null;

  Future<void> _submit() async {
    setState(() => _submitted = true);
    if (_phone.text.trim().isEmpty || _password.text.isEmpty) return;
    // On success the gate replaces this page, which drops the typed password.
    await widget.session.login(phone: _phone.text, password: _password.text);
  }

  void _openForgot() => Navigator.of(context).push(MaterialPageRoute<void>(
        builder: (_) => ForgotPasswordPage(
          controller: widget.passwordReset!,
          initialPhone: PhoneNumber.normalize(_phone.text),
        ),
      ));

  void _openSignup() => Navigator.of(context).push(MaterialPageRoute<void>(
        builder: (_) => SignupPage(controller: widget.signup!),
      ));

  // Login refused with PHONE_NOT_VERIFIED: enter the code already sent (no
  // automatic resend; the page has a "Renvoyer le code" button).
  void _openVerify() => Navigator.of(context).push(MaterialPageRoute<void>(
        builder: (_) => VerifyPhonePage(
          controller: widget.signup!,
          phone: PhoneNumber.normalize(_phone.text),
        ),
      ));

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final role = widget.role;
    return Scaffold(
      appBar: widget.onChangeRole == null
          ? null
          : AppBar(
              leading: IconButton(
                key: const Key('login-change-role'),
                tooltip: Strings.t('auth.login.changeRole'),
                icon: const Icon(Icons.arrow_back),
                onPressed: widget.onChangeRole,
              ),
            ),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 420),
              child: ListenableBuilder(
                listenable: widget.session,
                builder: (context, _) {
                  final s = widget.session;
                  final failure = s.failure;
                  return AutofillGroup(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        const Center(child: BrandWordmark(fontSize: 30)),
                        const SizedBox(height: 6),
                        Text(
                          Strings.t('app.tagline'),
                          textAlign: TextAlign.center,
                          style: t.bodyMedium?.copyWith(color: AppColors.muted),
                        ),
                        const SizedBox(height: 32),
                        if (role != null) ...[
                          Center(
                            child: Container(
                              key: const Key('login-role'),
                              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
                              decoration: BoxDecoration(color: AppColors.tint, borderRadius: BorderRadius.circular(20)),
                              child: Row(mainAxisSize: MainAxisSize.min, children: [
                                Icon(WelcomePage.iconOf(role), size: 18, color: AppColors.primary),
                                const SizedBox(width: 6),
                                Text(Strings.t('auth.login.as.${role.name}'),
                                    style: t.labelLarge?.copyWith(color: AppColors.primary)),
                              ]),
                            ),
                          ),
                          const SizedBox(height: 12),
                        ],
                        Text(
                          Strings.t('auth.login.title'),
                          textAlign: TextAlign.center,
                          style: t.headlineSmall,
                        ),
                        const SizedBox(height: 4),
                        Text(
                          Strings.t('auth.login.subtitle'),
                          textAlign: TextAlign.center,
                          style: t.bodyMedium?.copyWith(color: AppColors.muted),
                        ),
                        const SizedBox(height: 24),
                        FieldLabel(
                          label: Strings.t('auth.login.fields.phone.label'),
                          help: Strings.t('auth.login.fields.phone.help'),
                        ),
                        const SizedBox(height: 4),
                        TextField(
                          key: const Key('login-phone'),
                          controller: _phone,
                          enabled: !s.busy,
                          keyboardType: TextInputType.phone,
                          textInputAction: TextInputAction.next,
                          autofillHints: const [AutofillHints.telephoneNumber],
                          decoration: InputDecoration(
                            hintText: Strings.t('auth.login.fields.phone.placeholder'),
                            errorText: _phoneIssue,
                          ),
                        ),
                        const SizedBox(height: 16),
                        FieldLabel(
                          label: Strings.t('auth.login.fields.password.label'),
                          help: Strings.t('auth.login.fields.password.help'),
                        ),
                        const SizedBox(height: 4),
                        TextField(
                          key: const Key('login-password'),
                          controller: _password,
                          enabled: !s.busy,
                          obscureText: !_showPassword,
                          enableSuggestions: false,
                          autocorrect: false,
                          textInputAction: TextInputAction.done,
                          autofillHints: const [AutofillHints.password],
                          onSubmitted: (_) => _submit(),
                          decoration: InputDecoration(
                            errorText: _passwordIssue,
                            suffixIcon: IconButton(
                              tooltip: Strings.t(_showPassword ? 'auth.login.fields.password.hide' : 'auth.login.fields.password.show'),
                              icon: Icon(_showPassword ? Icons.visibility_off : Icons.visibility),
                              onPressed: () => setState(() => _showPassword = !_showPassword),
                            ),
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
                          key: const Key('login-submit'),
                          onPressed: s.busy ? null : _submit,
                          child: s.busy
                              ? const SizedBox(
                                  height: 20,
                                  width: 20,
                                  child: CircularProgressIndicator(strokeWidth: 2),
                                )
                              : Text(Strings.t('auth.login.submit')),
                        ),
                        if (widget.passwordReset != null)
                          TextButton(
                            key: const Key('login-forgot-password'),
                            onPressed: s.busy ? null : _openForgot,
                            child: Text(Strings.t('auth.login.forgotPassword')),
                          ),
                        if (widget.signup != null) ...[
                          TextButton(
                            key: const Key('login-create-account'),
                            onPressed: s.busy ? null : _openSignup,
                            child: Text(Strings.t('auth.login.createAccount')),
                          ),
                          if (failure?.code == 'PHONE_NOT_VERIFIED')
                            TextButton(
                              key: const Key('login-verify-phone'),
                              onPressed: s.busy ? null : _openVerify,
                              child: Text(Strings.t('auth.login.verifyPhone')),
                            ),
                        ],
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
