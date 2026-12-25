import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../domain/payment_models.dart';

/// "Espèces" or "Mobile Money MTN".
String modeLabel(PayMode? mode, MobileOperator? operator) => switch (mode) {
      PayMode.cash => Strings.t('payments.cash'),
      PayMode.mobileMoney => Strings.t('payments.${operator?.name ?? 'mobileMoney'}'),
      null => '—',
    };

enum ChipTone { warning, success, danger, info }

/// Small rounded label ("À déclarer", "À confirmer", "Confirmé").
class StatusChip extends StatelessWidget {
  const StatusChip({super.key, required this.text, this.tone = ChipTone.info});
  final String text;
  final ChipTone tone;

  @override
  Widget build(BuildContext context) {
    final (bg, fg) = switch (tone) {
      ChipTone.warning => (AppColors.warningBg, AppColors.warning),
      ChipTone.success => (AppColors.successBg, AppColors.success),
      ChipTone.danger => (AppColors.dangerBg, AppColors.danger),
      ChipTone.info => (AppColors.tint, AppColors.primary),
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
      decoration: BoxDecoration(color: bg, borderRadius: BorderRadius.circular(20)),
      child: Text(text, style: Theme.of(context).textTheme.labelLarge?.copyWith(color: fg, fontWeight: FontWeight.w700)),
    );
  }
}

class PaymentStatusPill extends StatelessWidget {
  const PaymentStatusPill(this.status, {super.key});
  final PaymentStatus status;

  @override
  Widget build(BuildContext context) => StatusChip(
        text: Strings.t('payments.status.${status.name}'),
        tone: switch (status) {
          PaymentStatus.confirmed => ChipTone.success,
          PaymentStatus.contested => ChipTone.danger,
          PaymentStatus.expected => ChipTone.warning,
          _ => ChipTone.info,
        },
      );
}

/// Badge in the colour of the operator (MTN yellow, Airtel red, Orange orange);
/// a banknote for cash.
class ModeBadge extends StatelessWidget {
  const ModeBadge({super.key, required this.mode, this.operator});
  final PayMode? mode;
  final MobileOperator? operator;

  @override
  Widget build(BuildContext context) {
    final op = operator;
    if (mode != PayMode.mobileMoney || op == null) {
      return const CircleAvatar(backgroundColor: AppColors.iconBubble, child: Icon(Icons.payments_outlined, color: AppColors.primary));
    }
    const dark = Color(0xFF1A1A1A);
    final (background, text) = switch (op) {
      MobileOperator.mtn => (const Color(0xFFFFCC00), dark),
      MobileOperator.airtel => (const Color(0xFFE40000), Colors.white),
      MobileOperator.orange => (const Color(0xFFFF7900), dark),
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
      decoration: BoxDecoration(color: background, borderRadius: BorderRadius.circular(6)),
      child: Text(op.wire, style: TextStyle(fontWeight: FontWeight.w900, fontSize: 12, color: text)),
    );
  }
}

/// Attendu, Déclaré, Confirmé (mockup D21).
class PaymentSteps extends StatelessWidget {
  const PaymentSteps({super.key, required this.status});
  final PaymentStatus status;

  @override
  Widget build(BuildContext context) {
    final reached = switch (status) {
      PaymentStatus.expected || PaymentStatus.contested || PaymentStatus.unknown => 0,
      PaymentStatus.declared => 1,
      PaymentStatus.confirmed => 2,
    };
    final labels = [Strings.t('payments.status.expected'), Strings.t('payments.status.declared'), Strings.t('payments.status.confirmed')];
    return Row(children: [
      for (var i = 0; i < 3; i++) ...[
        if (i > 0) Expanded(child: Container(height: 2, color: i <= reached ? AppColors.primary : AppColors.border)),
        Column(mainAxisSize: MainAxisSize.min, children: [
          Icon(
            i < reached || (i == 2 && reached == 2)
                ? Icons.check_circle
                : i == reached
                    ? Icons.radio_button_checked
                    : Icons.radio_button_off,
            color: i <= reached ? AppColors.primary : AppColors.muted,
          ),
          const SizedBox(height: 4),
          Text(labels[i], style: Theme.of(context).textTheme.labelMedium?.copyWith(fontWeight: FontWeight.w700)),
        ]),
      ],
    ]);
  }
}

/// "Exonération de lancement · 1 sur 2 utilisée" with its bar (mockup D23).
class ExemptionCard extends StatelessWidget {
  const ExemptionCard({super.key, required this.used, required this.total});
  final int used;
  final int total;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final shown = used.clamp(0, total);
    return Container(
      margin: const EdgeInsets.only(bottom: 12),
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: AppColors.border),
      ),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Row(children: [
          Expanded(child: Text(Strings.t('payments.exemption.title'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800))),
          Text(Strings.t(shown > 1 ? 'payments.exemption.usedMany' : 'payments.exemption.usedOne', params: {'used': shown, 'total': total}),
              style: t.bodySmall?.copyWith(color: AppColors.muted)),
        ]),
        const SizedBox(height: 10),
        Row(children: [
          for (var i = 0; i < total; i++) ...[
            if (i > 0) const SizedBox(width: 8),
            Expanded(
              child: Container(
                height: 8,
                decoration: BoxDecoration(color: i < shown ? AppColors.primary : AppColors.border, borderRadius: BorderRadius.circular(4)),
              ),
            ),
          ],
        ]),
        const SizedBox(height: 10),
        Text(Strings.t('payments.exemption.note', params: {'total': total}), style: t.bodySmall?.copyWith(color: AppColors.muted)),
      ]),
    );
  }
}

/// A payment in the prestation screen: nature, amount, status, and what to do.
class PaymentTile extends StatelessWidget {
  const PaymentTile({super.key, required this.payment, required this.onTap});
  final Payment payment;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final p = payment;
    final hint = p.needsMe
        ? Strings.t(p.isPayer ? 'payments.tile.pay' : 'payments.tile.confirm')
        : p.mode != null
            ? modeLabel(p.mode, p.operator)
            : null;
    return ListTile(
      key: Key('payment-${p.id}'),
      contentPadding: EdgeInsets.zero,
      onTap: onTap,
      leading: ModeBadge(mode: p.mode, operator: p.operator),
      title: Text('${Strings.t('payments.nature.${p.nature.name}')} · ${p.amount.format()}'),
      subtitle: hint == null
          ? null
          : Text(hint, style: TextStyle(color: p.needsMe ? AppColors.primary : AppColors.muted, fontWeight: p.needsMe ? FontWeight.w700 : null)),
      trailing: PaymentStatusPill(p.status),
    );
  }
}
