import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

import 'app_dependencies.dart';
import 'core/api/api_client.dart';
import 'core/api/api_exception.dart';
import 'core/api/media_urls.dart';
import 'core/l10n/strings.dart';
import 'core/theme/app_theme.dart';
import 'shared/widgets/phone_frame.dart';
import 'features/auth/data/auth_repository.dart';
import 'features/auth/data/secure_token_store.dart';
import 'features/auth/presentation/auth_gate.dart';
import 'features/auth/presentation/password_reset_controller.dart';
import 'features/auth/presentation/session_controller.dart';
import 'features/auth/presentation/signup_controller.dart';
import 'shell/app_role.dart';
import 'shell/app_shell.dart';

const _apiBaseUrl = String.fromEnvironment('API_BASE_URL');
const _useFakeApi = bool.fromEnvironment('USE_FAKE_API');
const _countryCode = String.fromEnvironment('DEFAULT_COUNTRY_CODE', defaultValue: 'CG');

/// `--dart-define=START=provider` opens the provider dashboard once signed in
/// (development).
const _start = String.fromEnvironment('START', defaultValue: 'search');

/// Development token for authenticated routes; ignored in release builds. When
/// set (debug only) the login screen is skipped. The real session (FR-01) is
/// used otherwise.
const _devAccessToken = String.fromEnvironment('DEV_ACCESS_TOKEN');

/// With `USE_FAKE_API`: `--dart-define=FAKE_PROVIDER_ACTIVE=false` simulates a
/// simple client (no role switch shown).
const _fakeProviderActive = bool.fromEnvironment('FAKE_PROVIDER_ACTIVE', defaultValue: true);

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await Strings.load();

  AppDependencies? deps;
  SessionController? session;
  SignupController? signup;
  PasswordResetController? passwordReset;
  try {
    if (_useFakeApi) {
      deps = AppDependencies.fake(providerActive: _fakeProviderActive);
    } else {
      final built = _buildHttp();
      deps = built.deps;
      session = built.session;
      signup = built.signup;
      passwordReset = built.passwordReset;
    }
  } on ConfigException {
    deps = null;
  }
  // Resume a stored session (the login screen shows a spinner meanwhile).
  if (session != null) unawaited(session.restore());
  runApp(ServNovaApp(deps: deps, session: session, signup: signup, passwordReset: passwordReset));
}

/// Real API. Returns a session unless the debug-only development token is used.
({
  AppDependencies deps,
  SessionController? session,
  SignupController? signup,
  PasswordResetController? passwordReset,
}) _buildHttp() {
  if (_apiBaseUrl.isEmpty) throw const ConfigException();
  final uri = Uri.parse(_apiBaseUrl);
  MediaUrls.configure(uri);
  // Plain HTTP only for a local backend in debug builds.
  const localHosts = {'localhost', '127.0.0.1', '10.0.2.2'};
  final allowInsecure = !kReleaseMode && localHosts.contains(uri.host);

  if (!kReleaseMode && _devAccessToken.isNotEmpty) {
    final api = ApiClient(
      baseUrl: uri,
      allowInsecure: allowInsecure,
      accessToken: () => _devAccessToken,
    );
    return (deps: AppDependencies.http(api), session: null, signup: null, passwordReset: null);
  }

  // The client and the session need each other: the client reads the access
  // token and asks for a renewal on 401; the session calls the auth routes.
  late final SessionController session;
  final api = ApiClient(
    baseUrl: uri,
    allowInsecure: allowInsecure,
    accessToken: () => session.accessToken,
    onUnauthorized: () => session.refresh(),
  );
  // The refresh token lives in the platform's secure storage (D31), so the
  // session survives a restart.
  final auth = HttpAuthRepository(api);
  session = SessionController(auth: auth, store: SecureTokenStore());
  final signup = SignupController(auth: auth, session: session, countryCode: _countryCode);
  return (
    deps: AppDependencies.http(api),
    session: session,
    signup: signup,
    passwordReset: PasswordResetController(auth: auth),
  );
}

class ServNovaApp extends StatelessWidget {
  const ServNovaApp({
    super.key,
    required this.deps,
    this.session,
    this.signup,
    this.passwordReset,
  });
  final AppDependencies? deps;

  /// Null in fake or development-token mode: the login screen is skipped.
  final SessionController? session;

  /// Sign-up and phone verification; null when there is no session.
  final SignupController? signup;

  /// Password reset; null when there is no session.
  final PasswordResetController? passwordReset;

  @override
  Widget build(BuildContext context) => MaterialApp(
        title: Strings.t('app.name'),
        debugShowCheckedModeBanner: false,
        theme: AppTheme.light(),
        builder: (context, child) => PhoneFrame(child: child ?? const SizedBox.shrink()),
        home: deps == null
            ? Scaffold(
                body: Center(
                  child: Padding(
                    padding: const EdgeInsets.all(32),
                    child: Text(Strings.error('CONFIG'), textAlign: TextAlign.center),
                  ),
                ),
              )
            : session == null
                ? _shell(deps!, null)
                : AuthGate(
                    session: session!,
                    signup: signup,
                    passwordReset: passwordReset,
                    chosenRole: _chosenRole,
                    signedInBuilder: (_) => _shell(deps!, session, _chosenRole.value),
                  ),
      );

  /// The actor picked on the welcome page (D85); kept for the next login.
  static final _chosenRole = ValueNotifier<AppRole?>(null);

  Widget _shell(AppDependencies deps, SessionController? session, [AppRole? chosen]) => AppShell(
        deps: deps,
        countryCode: _countryCode,
        preferredRole: chosen ?? AppRole.values.firstWhere((r) => r.name == _start, orElse: () => AppRole.client),
        onLogout: session == null ? null : () => unawaited(session.logout()),
      );
}
