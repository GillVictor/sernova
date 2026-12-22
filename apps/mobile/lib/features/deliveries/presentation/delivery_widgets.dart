import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../domain/delivery_models.dart';

String deliveryStatusLabel(DeliveryStatus s) => Strings.t('deliveries.status.${s.name}');

/// Pill of a delivery status: amber waits for someone, blue is under way,
/// green is done, grey ended without delivery.
class DeliveryStatusPill extends StatelessWidget {
  const DeliveryStatusPill(this.status, {super.key});
  final DeliveryStatus status;

  @override
  Widget build(BuildContext context) {
    final (fg, bg) = switch (status) {
      DeliveryStatus.awaitingCourier || DeliveryStatus.delivered => (AppColors.warning, AppColors.warningBg),
      DeliveryStatus.claimed || DeliveryStatus.pickedUp => (AppColors.primary, AppColors.tint),
      DeliveryStatus.confirmed => (AppColors.success, AppColors.successBg),
      _ => (AppColors.neutral, AppColors.neutralBg),
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
      decoration: BoxDecoration(color: bg, borderRadius: BorderRadius.circular(20)),
      child: Text(deliveryStatusLabel(status), style: Theme.of(context).textTheme.labelMedium?.copyWith(color: fg, fontWeight: FontWeight.w700)),
    );
  }
}

/// A row of the courier's lists (EP-099, EP-128).
class DeliveryTile extends StatelessWidget {
  const DeliveryTile({super.key, required this.delivery, required this.onTap});
  final Delivery delivery;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final d = delivery;
    // Mockup D18: title and status, the route from the pick-up point (full
    // dot) to the client (hollow dot), a rule, the deadline and the fee.
    return Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: Material(
        key: Key('delivery-${d.id}'),
        color: AppColors.surface,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16), side: const BorderSide(color: AppColors.border)),
        child: InkWell(
          borderRadius: BorderRadius.circular(16),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Expanded(child: Text(d.title, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700))),
                const SizedBox(width: 8),
                DeliveryStatusPill(d.status),
              ]),
              const SizedBox(height: 8),
              _Stop(filled: true, label: Strings.t('deliveries.tile.pickup'), text: d.pickupLabel),
              _Stop(filled: false, label: Strings.t('deliveries.tile.dropoff'), text: d.dropoffLabel ?? Strings.t('deliveries.dropoffHidden')),
              const Padding(padding: EdgeInsets.symmetric(vertical: 10), child: Divider(height: 1)),
              Row(children: [
                if (d.status == DeliveryStatus.awaitingCourier)
                  Expanded(
                    child: Text(Strings.t('deliveries.until', params: {'date': formatDateTime(d.expiresAt.toLocal())}),
                        style: t.bodySmall?.copyWith(color: AppColors.muted)),
                  )
                else
                  const Spacer(),
                Text.rich(TextSpan(style: t.bodySmall?.copyWith(color: AppColors.muted), children: [
                  TextSpan(text: '${Strings.t('deliveries.tile.fee')} '),
                  TextSpan(text: d.fee.format(), style: t.titleSmall?.copyWith(fontWeight: FontWeight.w800, color: AppColors.ink)),
                ])),
              ]),
            ]),
          ),
        ),
      ),
    );
  }
}

/// A stop of the route: a dot, a grey label, the place.
class _Stop extends StatelessWidget {
  const _Stop({required this.filled, required this.label, required this.text});
  final bool filled;
  final String label;
  final String text;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.only(top: 6),
      child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Padding(
          padding: const EdgeInsets.only(top: 4),
          child: Icon(filled ? Icons.circle : Icons.radio_button_unchecked, size: 14, color: AppColors.primary),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(label, style: t.bodySmall?.copyWith(color: AppColors.muted)),
            Text(text, style: t.bodyMedium),
          ]),
        ),
      ]),
    );
  }
}

class _Line extends StatelessWidget {
  const _Line({required this.icon, required this.text});
  final IconData icon;
  final String text;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(top: 4),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Icon(icon, size: 18, color: AppColors.muted),
          const SizedBox(width: 6),
          Expanded(child: Text(text, style: Theme.of(context).textTheme.bodyMedium)),
        ]),
      );
}
