import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import 'login_page.dart';
import 'password_reset_controller.dart';
import 'session_controller.dart';
import 'signup_controller.dart';

/// Shows the login page until there is a session, then [signedInBuilder].
/// Signing out drops the signed-in area completely, so the next account never
/// sees the previous one's screens or data.
class AuthGate extends StatelessWidget {
  const AuthGate({super.key, required this.session, required this.signedInBuilder, this.signup, this.passwordReset});

  final SessionController session;

  /// Enables account creation from the login page when given.
  final SignupController? signup;

  /// Enables "Mot de passe oublié ?" on the login page when given.
  final PasswordResetController? passwordReset;
  final WidgetBuilder signedInBuilder;

  @override
  Widget build(BuildContext context) => ListenableBuilder(
        listenable: session,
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
              return LoginPage(session: session, signup: signup, passwordReset: passwordReset);
            case SessionStatus.signedIn:
              return signedInBuilder(context);
          }
        },
      );
}
