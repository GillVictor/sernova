import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../orders/domain/order_models.dart';
import '../../orders/presentation/order_widgets.dart';
import '../data/delivery_repository.dart';
import '../domain/delivery_models.dart';
import 'delivery_widgets.dart';
import 'live_tracking_page.dart';

/// The delivery by ServNova of a sale, on the prestation page (lot 7, D78).
/// The seller says the article is ready (EP-098); the client shows the
/// handover code to the courier (EP-097). Neither sees the other's phone.
class PrestationDeliveryCard extends StatefulWidget {
  const PrestationDeliveryCard({super.key, required this.prestation, required this.delivery, required this.deliveries, required this.onChanged});

  final Prestation prestation;
  final Delivery? delivery;
  final DeliveryRepository deliveries;

  /// Reloads the prestation after the seller declared the article ready.
  final Future<void> Function() onChanged;

  @override
  State<PrestationDeliveryCard> createState() => _PrestationDeliveryCardState();
}

class _PrestationDeliveryCardState extends State<PrestationDeliveryCard> {
  String? _code;
  bool _busy = false;

  Future<void> _ready() async {
    final note = await askPickupNote(context);
    if (note == null || _busy || !mounted) return;
    setState(() => _busy = true);
    try {
      await widget.deliveries.ready(widget.prestation.id, pickupNote: note);
      if (mounted) showDone(context, Strings.t('deliveries.card.readyDone'));
      await widget.onChanged();
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _showCode() async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      final code = await widget.deliveries.code(widget.prestation.id);
      if (mounted) setState(() => _code = code);
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _follow() async {
    await Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) => LiveTrackingPage(deliveries: widget.deliveries, prestationId: widget.prestation.id, asSeller: widget.prestation.isProvider),
    ));
    if (mounted) await widget.onChanged(); // the status may have moved meanwhile
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final p = widget.prestation;
    final d = widget.delivery;
    final canDeclareReady = p.isProvider && p.status == TransactionStatus.inProgress && (d == null || d.status == DeliveryStatus.expired);
    final canShowCode = p.isClient && d != null && d.status.underWay;
    // The seller follows the courier until the pickup only (D90).
    final canFollow = d != null && (p.isClient ? d.status.trackable : p.isProvider && d.status == DeliveryStatus.claimed);
    return OrderCard(
      key: const Key('prestation-delivery'),
      title: Strings.t('deliveries.card.title'),
      trailing: d == null ? null : DeliveryStatusPill(d.status),
      children: [
        Text(Strings.t(_infoKey(p, d)), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
        if (d != null) ...[
          const SizedBox(height: 6),
          if (d.courierName != null) KeyValueRow(Strings.t('deliveries.card.courier'), d.courierName!),
          KeyValueRow(Strings.t('deliveries.detail.pickup'), d.pickupLabel),
          if (d.dropoffLabel != null) KeyValueRow(Strings.t('deliveries.detail.dropoff'), d.dropoffLabel!),
          KeyValueRow(Strings.t('deliveries.detail.fee'), d.fee.format()),
          if (d.status == DeliveryStatus.awaitingCourier)
            KeyValueRow(Strings.t('deliveries.detail.expiresAt'), formatDateTime(d.expiresAt.toLocal())),
        ],
        if (canFollow) ...[
          const SizedBox(height: 10),
          OutlinedButton.icon(
            key: const Key('delivery-follow'),
            style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: _follow,
            icon: const Icon(Icons.delivery_dining_outlined),
            label: Text(Strings.t('deliveries.tracking.open')),
          ),
        ],
        if (_code != null) ...[
          const SizedBox(height: 10),
          Container(
            key: const Key('delivery-code'),
            width: double.infinity,
            // Mockup D19: the code in very large digits, the rule under it.
            padding: const EdgeInsets.symmetric(vertical: 20, horizontal: 12),
            decoration: BoxDecoration(
              color: AppColors.surface,
              borderRadius: BorderRadius.circular(16),
              border: Border.all(color: AppColors.border),
            ),
            child: Column(children: [
              Text(Strings.t('deliveries.card.codeLabel'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
              const SizedBox(height: 6),
              SelectableText(_code!, style: t.displaySmall?.copyWith(fontWeight: FontWeight.w800, letterSpacing: 10, color: AppColors.primary)),
              const SizedBox(height: 6),
              Text(Strings.t('deliveries.card.codeNote'), textAlign: TextAlign.center, style: t.bodySmall?.copyWith(color: AppColors.muted)),
            ]),
          ),
        ],
        if (canShowCode && _code == null) ...[
          const SizedBox(height: 10),
          FilledButton.icon(
            key: const Key('delivery-show-code'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: _busy ? null : _showCode,
            icon: const Icon(Icons.pin_outlined),
            label: Text(Strings.t('deliveries.card.showCode')),
          ),
        ],
        if (canDeclareReady) ...[
          const SizedBox(height: 10),
          FilledButton.icon(
            key: const Key('delivery-ready'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: _busy ? null : _ready,
            icon: const Icon(Icons.inventory_2_outlined),
            label: Text(Strings.t(d == null ? 'deliveries.card.ready' : 'deliveries.card.readyAgain')),
          ),
        ],
      ],
    );
  }

  static String _infoKey(Prestation p, Delivery? d) {
    final who = p.isProvider ? 'provider' : 'client';
    if (d == null) return 'deliveries.card.none.$who';
    return 'deliveries.card.$who.${d.status.name}';
  }
}

/// Asks the seller where the courier picks the article up (optional, 300 characters).
/// Pops the note ('' when left empty), or null when cancelled.
Future<String?> askPickupNote(BuildContext context) => showModalBottomSheet<String>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => const _PickupSheet(),
    );

class _PickupSheet extends StatefulWidget {
  const _PickupSheet();

  @override
  State<_PickupSheet> createState() => _PickupSheetState();
}

class _PickupSheetState extends State<_PickupSheet> {
  final _note = TextEditingController();

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Padding(
      padding: EdgeInsets.fromLTRB(20, 0, 20, 20 + MediaQuery.viewInsetsOf(context).bottom),
      child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(Strings.t('deliveries.ready.title'), style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800)),
        const SizedBox(height: 6),
        Text(Strings.t('deliveries.ready.help'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
        const SizedBox(height: 12),
        TextField(
          key: const Key('delivery-pickup-note'),
          controller: _note,
          maxLength: 300,
          maxLines: 3,
          minLines: 2,
          decoration: InputDecoration(labelText: Strings.t('deliveries.ready.note'), hintText: Strings.t('deliveries.ready.placeholder')),
        ),
        const SizedBox(height: 8),
        FilledButton(
          key: const Key('delivery-ready-submit'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
          onPressed: () => Navigator.of(context).pop(_note.text.trim()),
          child: Text(Strings.t('deliveries.ready.submit')),
        ),
      ]),
    );
  }
}
