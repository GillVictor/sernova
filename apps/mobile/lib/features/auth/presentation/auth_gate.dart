import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../shell/app_role.dart';
import 'login_page.dart';
import 'password_reset_controller.dart';
import 'session_controller.dart';
import 'signup_controller.dart';
import 'welcome_page.dart';

/// Shows the login page until there is a session, then [signedInBuilder].
/// With [chosenRole], the "Qui êtes-vous ?" page comes first (D85); the choice
/// is kept there for the shell and for the next login.
/// Signing out drops the signed-in area completely, so the next account never
/// sees the previous one's screens or data.
class AuthGate extends StatelessWidget {
  const AuthGate({
    super.key,
    required this.session,
    required this.signedInBuilder,
    this.signup,
    this.passwordReset,
    this.chosenRole,
  });

  final SessionController session;

  /// Enables account creation from the login page when given.
  final SignupController? signup;

  /// Enables "Mot de passe oublié ?" on the login page when given.
  final PasswordResetController? passwordReset;
  final WidgetBuilder signedInBuilder;

  /// The actor picked on the welcome page; null = no welcome page.
  final ValueNotifier<AppRole?>? chosenRole;

  @override
  Widget build(BuildContext context) => ListenableBuilder(
        listenable: Listenable.merge([session, if (chosenRole != null) chosenRole!]),
        builder: (context, _) {
          switch (session.status) {
            case SessionStatus.restoring:
              return Scaffold(
                body: Center(
                  child: Semantics(
                    label: Strings.t('common.loading'),
                    child: const CircularProgressIndicator(),
                  ),
                ),
              );
            case SessionStatus.signedOut:
              final choice = chosenRole;
              if (choice != null && choice.value == null) {
                return WelcomePage(onChosen: (r) => choice.value = r);
              }
              return LoginPage(
                session: session,
                signup: signup,
                passwordReset: passwordReset,
                role: choice?.value,
                onChangeRole: choice == null ? null : () => choice.value = null,
              );
            case SessionStatus.signedIn:
              return signedInBuilder(context);
          }
        },
      );
}
