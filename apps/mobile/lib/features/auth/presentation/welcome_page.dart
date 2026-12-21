import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/brand_logo.dart';
import '../../../shell/app_role.dart';

/// First screen before the login (D85): "Qui êtes-vous ?" with one card per
/// actor. The choice only opens the matching space after the login: the
/// account stays the same, and an account without that capacity is offered to
/// turn it on. The administrator uses the web console.
class WelcomePage extends StatelessWidget {
  const WelcomePage({super.key, required this.onChosen, this.selected});

  final ValueChanged<AppRole> onChosen;

  /// The previous choice, framed in blue.
  final AppRole? selected;

  static IconData iconOf(AppRole r) => switch (r) {
        AppRole.client => Icons.shopping_cart_outlined,
        AppRole.provider => Icons.handyman_outlined,
        AppRole.courier => Icons.local_shipping_outlined,
      };

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.fromLTRB(20, 32, 20, 24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 460),
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                const Align(alignment: Alignment.centerLeft, child: BrandWordmark(fontSize: 28)),
                const SizedBox(height: 36),
                Text(Strings.t('auth.welcome.title'), style: t.headlineMedium?.copyWith(fontSize: 26)),
                const SizedBox(height: 8),
                Text(Strings.t('auth.welcome.subtitle'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
                const SizedBox(height: 26),
                for (final r in AppRole.values) ...[
                  _ActorCard(role: r, selected: r == selected, onTap: () => onChosen(r)),
                  const SizedBox(height: 12),
                ],
                const SizedBox(height: 14),
                Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  const Icon(Icons.admin_panel_settings_outlined, size: 20, color: AppColors.muted),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(Strings.t('auth.welcome.admin'), style: t.bodySmall?.copyWith(color: AppColors.muted)),
                  ),
                ]),
              ]),
            ),
          ),
        ),
      ),
    );
  }
}

class _ActorCard extends StatelessWidget {
  const _ActorCard({required this.role, required this.selected, required this.onTap});
  final AppRole role;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Material(
      key: Key('welcome-${role.name}'),
      color: selected ? AppColors.tint : AppColors.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: BorderSide(color: selected ? AppColors.primary : AppColors.border, width: selected ? 1.6 : 1),
      ),
      child: InkWell(
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Row(children: [
            CircleAvatar(
              radius: 23,
              backgroundColor: AppColors.iconBubble,
              child: Icon(WelcomePage.iconOf(role), color: AppColors.primary),
            ),
            const SizedBox(width: 14),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(Strings.t('auth.welcome.${role.name}.title'), style: t.titleMedium),
                const SizedBox(height: 2),
                Text(Strings.t('auth.welcome.${role.name}.hint'), style: t.bodySmall?.copyWith(color: AppColors.muted)),
              ]),
            ),
            const Icon(Icons.chevron_right, color: AppColors.subtle),
          ]),
        ),
      ),
    );
  }
}
