import 'package:flutter/material.dart';

import '../../core/l10n/strings.dart';
import '../../core/theme/app_colors.dart';
import '../../shared/widgets/brand_logo.dart';
import '../app_role.dart';

/// Top of every tab (mockups D09 to D18): the ServNova wordmark, the current
/// space as a pill that opens the choice of space (only when the account holds
/// several roles), and the initials avatar with the account menu.
class ShellHeader extends StatelessWidget {
  const ShellHeader({
    super.key,
    required this.role,
    required this.roles,
    required this.canSwitchRole,
    required this.onRoleChanged,
    required this.initials,
    this.displayName,
    this.onOpenAccount,
    this.onLogout,
  });

  final AppRole role;
  final List<AppRole> roles;
  final bool canSwitchRole;
  final ValueChanged<AppRole> onRoleChanged;
  final String initials;
  final String? displayName;
  final VoidCallback? onOpenAccount;
  final VoidCallback? onLogout;

  static IconData iconOf(AppRole r) => switch (r) {
        AppRole.client => Icons.person_outline,
        AppRole.provider => Icons.storefront_outlined,
        AppRole.courier => Icons.delivery_dining_outlined,
      };

  Future<void> _chooseRole(BuildContext context) async {
    final chosen = await showModalBottomSheet<AppRole>(
      context: context,
      builder: (_) => RoleSheet(current: role, roles: roles),
    );
    if (chosen != null) onRoleChanged(chosen);
  }

  @override
  Widget build(BuildContext context) {
    return Material(
      color: AppColors.surface,
      child: SafeArea(
        bottom: false,
        child: Container(
          height: 60,
          padding: const EdgeInsets.fromLTRB(16, 0, 12, 0),
          decoration: const BoxDecoration(
            border: Border(bottom: BorderSide(color: AppColors.border)),
          ),
          child: Row(children: [
            const BrandWordmark(),
            const Spacer(),
            if (canSwitchRole) ...[
              _RolePill(role: role, onTap: () => _chooseRole(context)),
              const SizedBox(width: 8),
            ],
            _AccountAvatar(
              initials: initials,
              displayName: displayName,
              onOpenAccount: onOpenAccount,
              onLogout: onLogout,
            ),
          ]),
        ),
      ),
    );
  }
}

class _RolePill extends StatelessWidget {
  const _RolePill({required this.role, required this.onTap});
  final AppRole role;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final label = Strings.t('shell.role.${role.name}');
    return Tooltip(
      message: Strings.t('shell.role.choose'),
      child: Material(
        color: AppColors.tint,
        shape: const StadiumBorder(),
        child: InkWell(
          customBorder: const StadiumBorder(),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.fromLTRB(10, 6, 6, 6),
            child: Row(mainAxisSize: MainAxisSize.min, children: [
              Icon(ShellHeader.iconOf(role), size: 18, color: AppColors.primary),
              const SizedBox(width: 6),
              Text(label,
                  style: Theme.of(context).textTheme.labelLarge?.copyWith(color: AppColors.primary)),
              const Icon(Icons.expand_more, size: 20, color: AppColors.primary),
            ]),
          ),
        ),
      ),
    );
  }
}

/// The choice of space, as option cards (the selected one framed in blue, like
/// the delivery mode of mockup D09).
class RoleSheet extends StatelessWidget {
  const RoleSheet({super.key, required this.current, required this.roles});
  final AppRole current;
  final List<AppRole> roles;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(20, 0, 20, 16),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text(Strings.t('shell.role.choose'), style: t.titleLarge),
          const SizedBox(height: 4),
          Text(Strings.t('shell.role.chooseHint'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
          const SizedBox(height: 16),
          for (final r in roles) ...[
            _RoleOption(
              role: r,
              selected: r == current,
              onTap: () => Navigator.of(context).pop(r),
            ),
            const SizedBox(height: 10),
          ],
        ]),
      ),
    );
  }
}

class _RoleOption extends StatelessWidget {
  const _RoleOption({required this.role, required this.selected, required this.onTap});
  final AppRole role;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final label = Strings.t('shell.role.${role.name}');
    return Semantics(
      button: true,
      selected: selected,
      label: Strings.t('shell.role.switchTo', params: {'role': label}),
      excludeSemantics: true,
      child: Material(
        color: selected ? AppColors.tint : AppColors.surface,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(14),
          side: BorderSide(color: selected ? AppColors.primary : AppColors.border, width: selected ? 1.6 : 1),
        ),
        child: InkWell(
          borderRadius: BorderRadius.circular(14),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.all(14),
            child: Row(children: [
              CircleAvatar(
                radius: 20,
                backgroundColor: selected ? AppColors.primary : AppColors.iconBubble,
                child: Icon(ShellHeader.iconOf(role), color: selected ? Colors.white : AppColors.primary),
              ),
              const SizedBox(width: 14),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(label, style: t.titleMedium),
                  Text(Strings.t('shell.role.hint.${role.name}'),
                      style: t.bodySmall?.copyWith(color: AppColors.muted)),
                ]),
              ),
              if (selected) const Icon(Icons.check_circle, color: AppColors.primary),
            ]),
          ),
        ),
      ),
    );
  }
}

enum _AccountAction { account, logout }

class _AccountAvatar extends StatelessWidget {
  const _AccountAvatar({required this.initials, this.displayName, this.onOpenAccount, this.onLogout});
  final String initials;
  final String? displayName;
  final VoidCallback? onOpenAccount;
  final VoidCallback? onLogout;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final avatar = CircleAvatar(
      radius: 20,
      backgroundColor: AppColors.iconBubble,
      child: initials.isEmpty
          ? const Icon(Icons.person, color: AppColors.primary, size: 22)
          : Text(initials, style: t.labelLarge?.copyWith(color: AppColors.primary, fontWeight: FontWeight.w700)),
    );
    return PopupMenuButton<_AccountAction>(
      tooltip: Strings.t('shell.accountMenu'),
      position: PopupMenuPosition.under,
      offset: const Offset(0, 8),
      onSelected: (a) => switch (a) {
        _AccountAction.account => onOpenAccount?.call(),
        _AccountAction.logout => onLogout?.call(),
      },
      itemBuilder: (_) => [
        if (displayName != null && displayName!.isNotEmpty)
          PopupMenuItem<_AccountAction>(
            enabled: false,
            child: Text(displayName!, style: t.titleSmall),
          ),
        PopupMenuItem(
          value: _AccountAction.account,
          child: Row(children: [
            const Icon(Icons.person_outline, size: 20, color: AppColors.primary),
            const SizedBox(width: 12),
            Text(Strings.t('shell.myAccount')),
          ]),
        ),
        if (onLogout != null)
          PopupMenuItem(
            value: _AccountAction.logout,
            child: Row(children: [
              const Icon(Icons.logout, size: 20, color: AppColors.danger),
              const SizedBox(width: 12),
              Text(Strings.t('shell.logout'), style: const TextStyle(color: AppColors.danger)),
            ]),
          ),
      ],
      child: avatar,
    );
  }
}
