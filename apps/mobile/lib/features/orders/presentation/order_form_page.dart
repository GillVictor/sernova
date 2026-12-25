import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../../../shared/widgets/field_label.dart';
import '../../../shared/widgets/location_picker_sheet.dart';
import '../../../shared/widgets/sheet_result.dart';
import '../../catalog/presentation/catalog_format.dart';
import '../../catalog/data/catalog_repository.dart';
import '../../catalog/domain/offer_models.dart';
import '../data/order_repository.dart';
import '../domain/order_models.dart';
import 'order_form_controller.dart';
import 'order_widgets.dart';

/// Ordering an offer (use case "Commander", EP-051, mockup D09). Pops the
/// created [Order]. The address is sent only when needed and is shown to the
/// provider only once the order is accepted.
class OrderFormPage extends StatefulWidget {
  const OrderFormPage({
    super.key,
    required this.offer,
    required this.orders,
    required this.catalog,
    required this.countryCode,
    this.now = DateTime.now,
    this.idempotencyKey,
    this.resume,
    this.initialLocation,
  });

  /// The place chosen in the search, proposed as the place of the order.
  final LocationSuggestion? initialLocation;

  /// Ordering again after a revocation (D75): the form starts from the old order.
  final ResumeOrder? resume;

  final OfferDetail offer;
  final OrderRepository orders;
  final CatalogRepository catalog;
  final String countryCode;
  final DateTime Function() now;

  /// Fixed in tests; a fresh random key otherwise.
  final String? idempotencyKey;

  @override
  State<OrderFormPage> createState() => _OrderFormPageState();
}

class _OrderFormPageState extends State<OrderFormPage> {
  late final OrderFormController _c = OrderFormController(
      offer: widget.offer,
      orders: widget.orders,
      idempotencyKey: widget.idempotencyKey,
      resume: widget.resume,
      initialLocation: widget.initialLocation);

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  Future<void> _pickLocation() async {
    final r = await showModalBottomSheet<SheetResult<LocationSuggestion>>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => LocationPickerSheet(
        catalog: widget.catalog,
        countryCode: widget.countryCode,
        title: Strings.t('orders.form.locationSheet'),
        help: Strings.t('orders.form.locationHelp'),
        searchHelp: Strings.t('orders.form.locationSearchHelp'),
        placeholder: Strings.t('orders.form.locationPlaceholder'),
        emptyLabel: Strings.t('orders.form.locationEmpty'),
        selectedId: _c.location?.id,
      ),
    );
    final picked = r?.value;
    if (picked != null) _c.choose(location: picked);
  }

  Future<void> _pickStart() async {
    final picked = await pickDateTime(context, first: widget.now(), initial: _c.desiredStart);
    if (picked != null) _c.setDesiredStart(picked);
  }

  Future<void> _submit() async {
    final order = await _c.submit();
    if (order != null && mounted) Navigator.of(context).pop(order);
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final offer = widget.offer;
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(title: Text(Strings.t('orders.form.title'))),
      body: ListenableBuilder(
        listenable: _c,
        builder: (context, _) => ListView(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
          children: [
            if (widget.resume != null)
              Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: InfoBox(Strings.t('orders.form.resume', params: {'reference': widget.resume!.prestationReference})),
              ),
            OrderCard(children: [
              Text(offer.offer.title, style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800)),
              const SizedBox(height: 4),
              Text(
                [
                  offer.provider.businessName,
                  if (offer.provider.locationLabel != null) offer.provider.locationLabel!,
                  // Mockup D09: the rating next to the seller.
                  if (offer.provider.rating != null) '★ ${formatRating(offer.provider.rating!)} (${offer.provider.reviewCount})',
                ].join(' · '),
                style: t.bodyMedium?.copyWith(color: AppColors.muted),
              ),
            ]),
            if (offer.isGood) ...[
              OrderCard(title: Strings.t('orders.form.articles'), children: [
                for (final item in offer.items) _ItemRow(item: item, c: _c),
              ]),
              OrderCard(title: Strings.t('orders.form.handover'), children: [
                for (final h in _c.offeredHandovers) _HandoverTile(handover: h, c: _c, offer: offer),
              ]),
            ],
            if (_c.needsAddress)
              OrderCard(children: [
                FieldLabel(label: Strings.t('orders.form.address'), help: Strings.t('orders.form.addressHelp')),
                const SizedBox(height: 6),
                TextFormField(
                  key: const Key('order-address'),
                  initialValue: _c.address,
                  maxLength: 300,
                  onChanged: (v) => _c.address = v,
                  decoration: InputDecoration(hintText: Strings.t('orders.form.addressHint')),
                ),
                FieldLabel(label: Strings.t('orders.form.location'), help: Strings.t('orders.form.locationHelp')),
                const SizedBox(height: 6),
                PickerBox(
                  key: const Key('order-location'),
                  value: _c.location?.label,
                  placeholder: Strings.t('orders.form.locationPick'),
                  icon: Icons.place_outlined,
                  onTap: _pickLocation,
                ),
              ]),
            if (!offer.isGood)
              OrderCard(children: [
                FieldLabel(label: Strings.t('orders.form.desiredStart'), help: Strings.t('orders.form.desiredStartHelp')),
                const SizedBox(height: 6),
                Row(children: [
                  Expanded(
                    child: PickerBox(
                      key: const Key('order-start'),
                      value: _c.desiredStart == null ? null : formatDateTime(_c.desiredStart!),
                      placeholder: Strings.t('orders.form.desiredStartPick'),
                      icon: Icons.event_outlined,
                      onTap: _pickStart,
                    ),
                  ),
                  if (_c.desiredStart != null)
                    TextButton(onPressed: () => _c.setDesiredStart(null), child: Text(Strings.t('orders.form.desiredStartClear'))),
                ]),
              ]),
            OrderCard(title: Strings.t('orders.form.payment'), children: [
              ChoiceTiles<PaymentMode?>(
                options: [
                  for (final m in PaymentMode.values)
                    (m, Strings.t(m == PaymentMode.cash ? 'orders.form.cash' : 'orders.form.mobileMoney'), Key('order-payment-${m.wire}')),
                ],
                selected: _c.paymentMode,
                onChanged: (m) => _c.choose(payment: m),
              ),
              const SizedBox(height: 12),
              TextFormField(
                key: const Key('order-details'),
                initialValue: _c.details,
                maxLength: 1000,
                minLines: 2,
                maxLines: 4,
                onChanged: (v) => _c.details = v,
                decoration: InputDecoration(
                  labelText: Strings.t('orders.form.details'),
                  hintText: Strings.t('orders.form.detailsHint'),
                ),
              ),
            ]),
            _Summary(c: _c),
            Text(Strings.t('orders.form.settlement'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
          ],
        ),
      ),
      bottomNavigationBar: SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
          child: ListenableBuilder(
            listenable: _c,
            builder: (context, _) => Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              if (_c.localErrorKey != null || _c.failure != null)
                InfoBox(
                  _c.localErrorKey != null
                      ? Strings.t(_c.localErrorKey!)
                      : Strings.error(_c.failure!.code, retryAfterSeconds: _c.failure!.retryAfterSeconds),
                  warning: true,
                ),
              FilledButton(
                key: const Key('order-submit'),
                style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
                onPressed: _c.submitting ? null : _submit,
                child: _c.submitting
                    ? const SizedBox.square(dimension: 22, child: CircularProgressIndicator(strokeWidth: 2.5))
                    : Text(Strings.t('orders.form.submit')),
              ),
            ]),
          ),
        ),
      ),
    );
  }
}

class _ItemRow extends StatelessWidget {
  const _ItemRow({required this.item, required this.c});
  final OfferItem item;
  final OrderFormController c;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final q = c.quantities[item.id] ?? 0;
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: Row(children: [
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(item.designation, style: t.bodyLarge?.copyWith(color: item.available ? AppColors.ink : AppColors.muted)),
            if (item.price != null) Text(item.price!.format(), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
          ]),
        ),
        if (!item.available)
          Text(Strings.t('orders.form.unavailable'), style: t.bodyMedium?.copyWith(color: AppColors.muted))
        else ...[
          IconButton(
            key: Key('order-item-minus-${item.id}'),
            onPressed: q > 0 ? () => c.setQuantity(item.id, q - 1) : null,
            icon: const Icon(Icons.remove_circle_outline),
          ),
          Text('$q', style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
          IconButton(
            key: Key('order-item-plus-${item.id}'),
            onPressed: q < 99 ? () => c.setQuantity(item.id, q + 1) : null,
            icon: const Icon(Icons.add_circle_outline),
          ),
        ],
      ]),
    );
  }
}

class _HandoverTile extends StatelessWidget {
  const _HandoverTile({required this.handover, required this.c, required this.offer});
  final Handover handover;
  final OrderFormController c;
  final OfferDetail offer;

  @override
  Widget build(BuildContext context) {
    final (label, price) = switch (handover) {
      Handover.pickup => ('orders.form.handoverPickup', Strings.t('orders.form.handoverFree')),
      Handover.sellerDelivery => ('orders.form.handoverSeller', offer.deliveryFee?.format() ?? Strings.t('orders.form.handoverToAgree')),
      Handover.platformDelivery => ('orders.form.handoverPlatform', offer.platformDeliveryFee?.format() ?? Strings.t('orders.form.handoverToAgree')),
    };
    // Mockup D09: each mode as a bordered row, the chosen one framed in blue.
    return Padding(
      padding: const EdgeInsets.only(top: 8),
      child: RadioCard(
        key: Key('order-handover-${handover.wire}'),
        label: Strings.t(label),
        subtitle: handover == Handover.platformDelivery ? Strings.t('orders.form.handoverPlatformHint') : null,
        selected: c.handover == handover,
        onTap: () => c.choose(handover: handover),
        trailing: Text(price, style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: AppColors.muted)),
      ),
    );
  }
}

class _Summary extends StatelessWidget {
  const _Summary({required this.c});
  final OrderFormController c;

  @override
  Widget build(BuildContext context) {
    final items = c.itemsTotal;
    final total = c.total;
    return OrderCard(children: [
      if (items != null) ...[
        KeyValueRow(Strings.t('orders.form.itemsTotal'), items.format()),
        if (c.deliveryFee != null) KeyValueRow(Strings.t('orders.form.deliveryFee'), c.deliveryFee!.format()),
        const Divider(),
        KeyValueRow(Strings.t('orders.form.total'), total?.format() ?? '–', strong: true),
        if (c.handover == Handover.platformDelivery) ...[
          const SizedBox(height: 4),
          Text(Strings.t('orders.form.platformFeeNote'), style: const TextStyle(color: AppColors.muted)),
        ],
      ] else ...[
        if (total != null) KeyValueRow(Strings.t('orders.form.price'), total.format(), strong: true),
        const SizedBox(height: 4),
        Text(Strings.t('orders.form.priceOnAccept'), style: const TextStyle(color: AppColors.muted)),
      ],
    ]);
  }
}
