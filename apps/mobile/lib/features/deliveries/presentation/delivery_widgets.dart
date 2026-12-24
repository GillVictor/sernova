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
      DeliveryStatus.awaitingCourier || DeliveryStatus.delivered => (const Color(0xFFB45309), const Color(0xFFFFF7E0)),
      DeliveryStatus.claimed || DeliveryStatus.pickedUp => (AppColors.primary, AppColors.tint),
      DeliveryStatus.confirmed => (AppColors.success, AppColors.successBg),
      _ => (const Color(0xFF475569), const Color(0xFFF1F5F9)),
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
    return Card(
      key: Key('delivery-${d.id}'),
      margin: const EdgeInsets.only(bottom: 10),
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Expanded(child: Text(d.title, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800))),
              const SizedBox(width: 8),
              DeliveryStatusPill(d.status),
            ]),
            const SizedBox(height: 6),
            _Line(icon: Icons.storefront_outlined, text: d.pickupLabel),
            _Line(icon: Icons.flag_outlined, text: d.dropoffLabel ?? Strings.t('deliveries.dropoffHidden')),
            const SizedBox(height: 6),
            Row(children: [
              Text(d.fee.format(), style: t.titleSmall?.copyWith(fontWeight: FontWeight.w800, color: AppColors.primary)),
              const Spacer(),
              if (d.status == DeliveryStatus.awaitingCourier)
                Text(Strings.t('deliveries.until', params: {'date': formatDateTime(d.expiresAt.toLocal())}),
                    style: t.bodySmall?.copyWith(color: AppColors.muted)),
            ]),
          ]),
        ),
      ),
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
