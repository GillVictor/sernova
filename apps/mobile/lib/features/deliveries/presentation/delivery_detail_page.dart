import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../orders/presentation/order_widgets.dart';
import '../../payments/data/payment_repository.dart';
import '../../payments/domain/payment_models.dart';
import '../../payments/presentation/payment_page.dart';
import '../../payments/presentation/payment_widgets.dart';
import '../data/delivery_repository.dart';
import '../domain/delivery_models.dart';
import 'delivery_widgets.dart';
import 'position_sharing.dart';
import 'sharing_card.dart';

/// A delivery seen by the courier (UC22): take it (EP-100), confirm the pickup
/// (EP-101), say it arrived (EP-102), then type the client's code (EP-103).
/// Once confirmed, the fee owed by the client shows as a payment (EP-055).
class DeliveryDetailPage extends StatefulWidget {
  const DeliveryDetailPage({
    super.key,
    required this.deliveries,
    required this.delivery,
    this.payments,
    this.sharing,
    this.countryCode = 'CG',
    this.onOpenCommissions,
  });

  final DeliveryRepository deliveries;
  final Delivery delivery;
  final PaymentRepository? payments;

  /// Live position (D90); null hides the sharing.
  final PositionSharing? sharing;

  /// Country of the account: Mobile Money operators of the payments.
  final String countryCode;
  final VoidCallback? onOpenCommissions;

  @override
  State<DeliveryDetailPage> createState() => _DeliveryDetailPageState();
}

class _DeliveryDetailPageState extends State<DeliveryDetailPage> {
  late Delivery _d = widget.delivery;
  List<Payment> _payments = const [];
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _loadPayments();
  }

  Future<void> _loadPayments() async {
    final repo = widget.payments;
    if (repo == null || _d.status != DeliveryStatus.confirmed) return;
    try {
      final list = await repo.listForPrestation(_d.prestationId);
      if (mounted) setState(() => _payments = list);
    } catch (_) {
      // The payment section stays empty; the delivery itself is shown.
    }
  }

  Future<void> _run(Future<Delivery> Function() action, String doneKey) async {
    if (_busy) return;
    ScaffoldMessenger.of(context).hideCurrentSnackBar(); // the new outcome replaces the last one
    setState(() => _busy = true);
    try {
      final d = await action();
      if (!mounted) return;
      setState(() => _d = d);
      // Arrived: the server already erased the position.
      if (!d.status.trackable) unawaited(widget.sharing?.stop(d.id, tellServer: false));
      showDone(context, Strings.t('deliveries.done.$doneKey'));
      await _loadPayments();
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _confirm() async {
    final code = await showModalBottomSheet<String>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => _CodeSheet(attemptsLeft: _d.codeAttemptsLeft),
    );
    if (code == null) return;
    await _run(() => widget.deliveries.confirm(_d.id, code), 'confirmed');
    if (_d.status != DeliveryStatus.confirmed) {
      // A wrong code lowers the attempts left: read them again.
      try {
        final mine = await widget.deliveries.mine();
        final fresh = mine.where((x) => x.id == _d.id);
        if (fresh.isNotEmpty && mounted) setState(() => _d = fresh.first);
      } catch (_) {}
    }
  }

  Future<void> _openPayment(Payment p) async {
    final repo = widget.payments;
    if (repo == null) return;
    await Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) =>
          PaymentPage(payments: repo, payment: p, title: _d.title, countryCode: widget.countryCode, onOpenCommissions: widget.onOpenCommissions),
    ));
    await _loadPayments();
  }

  (String, IconData, Future<void> Function())? get _action => switch (_d.status) {
        DeliveryStatus.awaitingCourier => (
            Strings.t('deliveries.actions.claim'),
            Icons.handshake_outlined,
            () => _run(() => widget.deliveries.claim(_d.id), 'claimed')
          ),
        DeliveryStatus.claimed => (
            Strings.t('deliveries.actions.pickup'),
            Icons.inventory_2_outlined,
            () => _run(() => widget.deliveries.pickUp(_d.id), 'pickedUp')
          ),
        DeliveryStatus.pickedUp => (
            Strings.t('deliveries.actions.deliver'),
            Icons.where_to_vote_outlined,
            () => _run(() => widget.deliveries.deliver(_d.id), 'delivered')
          ),
        DeliveryStatus.delivered => (Strings.t('deliveries.actions.confirm'), Icons.pin_outlined, _confirm),
        _ => null,
      };

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final d = _d;
    final action = _action;
    return Scaffold(
      appBar: AppBar(title: Text(Strings.t('deliveries.detail.title'))),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 24), children: [
        OrderCard(children: [
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(d.title, style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800)),
                Text([d.reference, if (d.sellerName != null) d.sellerName!].join(' · '), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
              ]),
            ),
            DeliveryStatusPill(d.status),
          ]),
        ]),
        InfoBox(Strings.t('deliveries.detail.info.${d.status.name}')),
        if (widget.sharing != null && d.status.trackable) SharingCard(sharing: widget.sharing!, deliveryId: d.id),
        OrderCard(title: Strings.t('deliveries.detail.route'), children: [
          KeyValueRow(Strings.t('deliveries.detail.pickup'), d.pickupLabel),
          KeyValueRow(Strings.t('deliveries.detail.dropoff'), d.dropoffLabel ?? Strings.t('deliveries.dropoffHidden')),
          KeyValueRow(Strings.t('deliveries.detail.fee'), d.fee.format(), strong: true),
          if (d.status == DeliveryStatus.awaitingCourier)
            KeyValueRow(Strings.t('deliveries.detail.expiresAt'), formatDateTime(d.expiresAt.toLocal())),
          if (d.claimedAt != null) KeyValueRow(Strings.t('deliveries.detail.claimedAt'), formatDateTime(d.claimedAt!.toLocal())),
          if (d.pickedUpAt != null) KeyValueRow(Strings.t('deliveries.detail.pickedUpAt'), formatDateTime(d.pickedUpAt!.toLocal())),
          if (d.deliveredAt != null) KeyValueRow(Strings.t('deliveries.detail.deliveredAt'), formatDateTime(d.deliveredAt!.toLocal())),
          if (d.confirmedAt != null) KeyValueRow(Strings.t('deliveries.detail.confirmedAt'), formatDateTime(d.confirmedAt!.toLocal())),
          if (d.status == DeliveryStatus.delivered && d.codeAttemptsLeft != null)
            KeyValueRow(Strings.t('deliveries.detail.attemptsLeft'), '${d.codeAttemptsLeft}'),
        ]),
        if (d.status == DeliveryStatus.confirmed && widget.payments != null)
          OrderCard(title: Strings.t('deliveries.detail.payment'), children: [
            if (_payments.isEmpty) Text(Strings.t('deliveries.detail.paymentNone'), style: const TextStyle(color: AppColors.muted)),
            for (final p in _payments) PaymentTile(payment: p, onTap: () => _openPayment(p)),
          ]),
        if (action != null)
          FilledButton.icon(
            key: Key('delivery-action-${d.status.name}'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _busy ? null : action.$3,
            icon: Icon(action.$2),
            label: Text(action.$1),
          ),
      ]),
    );
  }
}

/// The client reads out a 6-digit code; the courier types it (EP-103).
class _CodeSheet extends StatefulWidget {
  const _CodeSheet({this.attemptsLeft});
  final int? attemptsLeft;

  @override
  State<_CodeSheet> createState() => _CodeSheetState();
}

class _CodeSheetState extends State<_CodeSheet> {
  final _code = TextEditingController();

  @override
  void dispose() {
    _code.dispose();
    super.dispose();
  }

  bool get _complete => _code.text.length == 6;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Padding(
      padding: EdgeInsets.fromLTRB(20, 0, 20, 20 + MediaQuery.viewInsetsOf(context).bottom),
      child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(Strings.t('deliveries.code.title'), style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800)),
        const SizedBox(height: 6),
        Text(Strings.t('deliveries.code.help'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
        if (widget.attemptsLeft != null) ...[
          const SizedBox(height: 4),
          Text(Strings.t('deliveries.code.attempts', params: {'count': widget.attemptsLeft!}),
              style: t.bodySmall?.copyWith(color: AppColors.warning)),
        ],
        const SizedBox(height: 12),
        TextField(
          key: const Key('delivery-code-field'),
          controller: _code,
          autofocus: true,
          keyboardType: TextInputType.number,
          textAlign: TextAlign.center,
          style: t.headlineSmall?.copyWith(letterSpacing: 8, fontWeight: FontWeight.w800),
          inputFormatters: [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(6)],
          decoration: InputDecoration(labelText: Strings.t('deliveries.code.label'), counterText: ''),
          onChanged: (_) => setState(() {}),
        ),
        const SizedBox(height: 16),
        FilledButton(
          key: const Key('delivery-code-submit'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
          onPressed: _complete ? () => Navigator.of(context).pop(_code.text) : null,
          child: Text(Strings.t('deliveries.code.submit')),
        ),
      ]),
    );
  }
}
