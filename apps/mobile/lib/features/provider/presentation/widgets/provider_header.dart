import 'package:flutter/material.dart';

import '../../../../core/l10n/strings.dart';
import '../../../../core/theme/app_colors.dart';

/// Band at the top of the provider pages: "Espace prestataire" and the bell
/// with its unread dot. The brand and the initials menu live in the shell
/// header (D84). The bell is hidden when its action is null (no dead button).
class ProviderHeader extends StatelessWidget {
  const ProviderHeader({
    super.key,
    this.unread = 0,
    this.onBell,
  });

  final int unread;
  final VoidCallback? onBell;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Container(
      color: AppColors.background,
      constraints: const BoxConstraints(minHeight: 52),
      padding: const EdgeInsets.fromLTRB(16, 4, 8, 4),
      child: Row(children: [
        const Icon(Icons.storefront_outlined, size: 20, color: AppColors.primary),
        const SizedBox(width: 8),
        Expanded(
          child: Text(Strings.t('provider.space'), style: t.titleSmall?.copyWith(color: AppColors.primary)),
        ),
        if (onBell != null)
          IconButton(
            tooltip: Strings.t('provider.bell', params: {'n': unread}),
            onPressed: onBell,
            icon: Badge(
              isLabelVisible: unread > 0,
              smallSize: 9,
              child: const Icon(Icons.notifications_none, size: 26, color: AppColors.ink),
            ),
          ),
      ]),
    );
  }
}

/// "Jean M. · Prestataire" pill; opens the professional profile when [onTap]
/// is set.
class RoleChip extends StatelessWidget {
  const RoleChip({super.key, this.displayName, this.onTap});
  final String? displayName;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final label = (displayName == null || displayName!.isEmpty)
        ? Strings.t('provider.roleChipNoName')
        : Strings.t('provider.roleChip', params: {'name': displayName!});
    final pill = Container(
      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
      decoration: BoxDecoration(
        color: AppColors.surface,
        border: Border.all(color: AppColors.border),
        borderRadius: BorderRadius.circular(22),
      ),
      child: Row(mainAxisSize: MainAxisSize.min, children: [
        const Icon(Icons.circle, size: 10, color: AppColors.success),
        const SizedBox(width: 8),
        Flexible(
          child: Text(label,
              overflow: TextOverflow.ellipsis,
              style: Theme.of(context).textTheme.titleSmall?.copyWith(fontWeight: FontWeight.w600, color: AppColors.navy)),
        ),
      ]),
    );
    return onTap == null
        ? pill
        : InkWell(borderRadius: BorderRadius.circular(22), onTap: onTap, child: pill);
  }
}
