import 'dart:async';

import 'package:flutter/material.dart';

import '../app_dependencies.dart';
import '../core/l10n/strings.dart';
import '../core/theme/app_colors.dart';
import '../features/catalog/domain/offer_models.dart';
import 'app_role.dart';
import 'destinations.dart';
import 'shell_controller.dart';
import 'widgets/coming_soon_page.dart';
import 'widgets/shell_header.dart';

/// Navigation shell (D84): a brand header (ServNova, choice of space when the
/// account holds several roles, initials menu), the pages of the current role,
/// then the menu as a bottom bar, within reach of the thumb.
/// Pages are built when first visited and then kept alive.
class AppShell extends StatefulWidget {
  const AppShell({
    super.key,
    required this.deps,
    this.countryCode = 'CG',
    this.preferredRole = AppRole.client,
    this.onLogout,
  });

  final AppDependencies deps;

  /// Used until the account is known; its own country comes first.
  final String countryCode;
  final AppRole preferredRole;

  /// Signs the user out (EP-006). "Se déconnecter" is offered in the initials
  /// menu only when this is set (not in fake or development-token mode).
  final VoidCallback? onLogout;

  @override
  State<AppShell> createState() => _AppShellState();
}

class _AppShellState extends State<AppShell> {
  late final ShellController _c = ShellController(
    account: widget.deps.account,
    preferredRole: widget.preferredRole,
  );
  final Set<String> _visited = {};
  final _place = ValueNotifier<LocationSuggestion?>(null);

  @override
  void initState() {
    super.initState();
    _c.load().then((_) {
      final missing = _c.preferredMissing;
      if (missing == null || !mounted) return;
      _goToTab('account');
      ScaffoldMessenger.maybeOf(context)?.showSnackBar(
        SnackBar(content: Text(Strings.t('shell.preferredMissing.${missing.name}'))),
      );
    });
  }

  @override
  void dispose() {
    // The session ended: the phone stops sending its position (D90).
    // After this frame: the pages that listen to it are being removed too.
    final sharing = widget.deps.sharing;
    if (sharing != null) scheduleMicrotask(sharing.stopAll);
    _place.dispose();
    _c.dispose();
    super.dispose();
  }

  /// Stops the sharing while the session still allows it, so that the server
  /// erases the last position at once (D90), then signs out.
  Future<void> _logout() async {
    await widget.deps.sharing?.stopAll().timeout(const Duration(seconds: 4), onTimeout: () {});
    widget.onLogout?.call();
  }

  void _goToTab(String id) {
    final index = destinationsFor(_c.role).indexWhere((d) => d.id == id);
    if (index >= 0) _c.selectTab(index);
  }

  String _key(AppRole role, NavDestination d) => '${role.name}:${d.id}';

  Widget _stack(AppRole role) {
    final dests = destinationsFor(role);
    final index = _c.tabIndex(role).clamp(0, dests.length - 1);
    if (role == _c.role) _visited.add(_key(role, dests[index]));
    final shell = ShellContext(
      deps: widget.deps,
      countryCode: _c.account.data?.countryCode ?? widget.countryCode,
      place: _place,
      goToTab: _goToTab,
      reloadAccount: _c.load,
    );
    return IndexedStack(
      index: index,
      children: [
        for (final d in dests)
          _visited.contains(_key(role, d))
              ? Builder(
                  builder: (ctx) => d.builder?.call(ctx, shell) ?? ComingSoonPage(title: Strings.t(d.labelKey)),
                )
              : const SizedBox.shrink(),
      ],
    );
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _c,
      builder: (context, _) {
        final role = _c.role;
        final dests = destinationsFor(role);
        final index = _c.currentTab.clamp(0, dests.length - 1);
        // Without an active provider (or courier) profile, drop every page of
        // that role (and its data) rather than keeping it offstage.
        for (final r in AppRole.values) {
          if (!_c.allows(r)) _visited.removeWhere((k) => k.startsWith('${r.name}:'));
        }
        bool built(AppRole r) => _c.allows(r) && (r == role || _visited.any((k) => k.startsWith('${r.name}:')));

        final pages = IndexedStack(
          index: role.index,
          children: [
            for (final r in AppRole.values) built(r) ? _stack(r) : const SizedBox.shrink(),
          ],
        );

        final initials = _c.account.data?.initials ?? '';
        return Scaffold(
          body: Column(children: [
            ShellHeader(
              role: role,
              roles: _c.roles,
              canSwitchRole: _c.canSwitchRole,
              onRoleChanged: _c.selectRole,
              initials: initials,
              displayName: _c.account.data?.displayName,
              onOpenAccount: () => _goToTab('account'),
              onLogout: widget.onLogout == null ? null : _logout,
            ),
            Expanded(child: pages),
          ]),
          bottomNavigationBar: Semantics(
            label: Strings.t('shell.menu'),
            container: true,
            child: DecoratedBox(
              decoration: const BoxDecoration(
                border: Border(top: BorderSide(color: AppColors.border)),
              ),
              child: NavigationBar(
                selectedIndex: index,
                onDestinationSelected: _c.selectTab,
                destinations: [
                  for (final d in dests)
                    NavigationDestination(
                      icon: Icon(d.icon),
                      selectedIcon: Icon(d.selectedIcon),
                      label: Strings.t(d.labelKey),
                    ),
                ],
              ),
            ),
          ),
        );
      },
    );
  }
}
