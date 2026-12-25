import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/format/date_time.dart';
import '../../../core/format/money.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../data/order_repository.dart';
import '../domain/order_models.dart';
import 'order_widgets.dart';
import 'quote_widgets.dart';
import 'status_ui.dart';

/// An order (EP-117, mockup D10 "Commande reçue"): the provider accepts it
/// with terms (EP-052) or declines it (EP-053); the client can withdraw it
/// while it waits (EP-054).
class OrderDetailPage extends StatefulWidget {
  const OrderDetailPage({
    super.key,
    required this.orders,
    required this.orderId,
    required this.onOpenPrestation,
    this.now = DateTime.now,
  });

  final OrderRepository orders;
  final String orderId;

  /// Opens the prestation born from the order (replaces this page after an acceptance).
  final void Function(String prestationId, {bool replace}) onOpenPrestation;
  final DateTime Function() now;

  @override
  State<OrderDetailPage> createState() => _OrderDetailPageState();
}

class _OrderDetailPageState extends State<OrderDetailPage> {
  Order? _order;
  ApiFailure? _failure;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _failure = null);
    try {
      final o = await widget.orders.getOrder(widget.orderId);
      if (mounted) setState(() => _order = o);
    } catch (e) {
      if (mounted) setState(() => _failure = ApiFailure.from(e));
    }
  }

  Future<void> _do(Future<void> Function() action) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      await action();
    } catch (e) {
      if (mounted) showFailure(context, e);
      await _load();
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _accept(Order o) async {
    final terms = await showModalBottomSheet<TermsInput>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => TermsSheet(order: o, now: widget.now),
    );
    if (terms == null) return;
    await _do(() async {
      final p = await widget.orders.acceptOrder(o.id, terms);
      if (mounted) widget.onOpenPrestation(p.id, replace: true);
    });
  }

  Future<void> _decline(Order o) async {
    final reason = await askReason(context, Strings.t('orders.reason.declineTitle'));
    if (reason == null) return;
    await _do(() async {
      final next = await widget.orders.declineOrder(o.id, reason);
      if (!mounted) return;
      setState(() => _order = next);
      showDone(context, Strings.t('orders.detail.declined'));
    });
  }

  Future<void> _cancel(Order o) async {
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        content: Text(Strings.t('orders.detail.cancelConfirm')),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: Text(Strings.t('orders.detail.keep'))),
          FilledButton(
            key: const Key('order-cancel-confirm'),
            onPressed: () => Navigator.pop(context, true),
            child: Text(Strings.t('orders.detail.cancelYes')),
          ),
        ],
      ),
    );
    if (yes != true) return;
    await _do(() async {
      final next = await widget.orders.cancelOrder(o.id);
      if (!mounted) return;
      setState(() => _order = next);
      showDone(context, Strings.t('orders.detail.cancelled'));
    });
  }

  @override
  Widget build(BuildContext context) {
    final o = _order;
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(
        title: Text(o == null
            ? Strings.t('orders.detail.title')
            // Mockup D10: a pending order the provider must answer.
            : o.isProvider && o.status == TransactionStatus.pending
                ? Strings.t('orders.detail.newTitle')
                : o.reference),
      ),
      body: o != null
          ? RefreshIndicator(onRefresh: _load, child: _Body(order: o, now: widget.now()))
          : _failure != null
              ? Center(
                  child: Padding(
                    padding: const EdgeInsets.all(32),
                    child: Column(mainAxisSize: MainAxisSize.min, children: [
                      Text(Strings.error(_failure!.code), textAlign: TextAlign.center),
                      const SizedBox(height: 16),
                      FilledButton(onPressed: _load, child: Text(Strings.t('common.retry'))),
                    ]),
                  ),
                )
              : const Center(child: CircularProgressIndicator()),
      bottomNavigationBar: o == null ? null : _Actions(order: o, busy: _busy, page: this),
    );
  }
}

class _Body extends StatelessWidget {
  const _Body({required this.order, required this.now});
  final Order order;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final o = order;
    final left = formatTimeLeft(now, o.expiresAt);
    final place = o.locationName;
    return ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 24), children: [
      if (o.status == TransactionStatus.pending)
        InfoBox(
          left == null
              ? Strings.t('orders.detail.expiredBanner')
              : Strings.t(o.isProvider ? 'orders.detail.answerBefore' : 'orders.detail.waitingAnswer', params: {'left': left}),
          warning: true,
        ),
      if (o.resumesPrestationId != null)
        Padding(
          padding: const EdgeInsets.only(top: 8),
          child: InfoBox(Strings.t(o.isProvider ? 'orders.detail.resumeProvider' : 'orders.detail.resumeClient')),
        ),
      OrderCard(children: [
        Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(o.title, style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800)),
              if (o.counterpartName != null)
                Text(Strings.t(o.isProvider ? 'orders.list.client' : 'orders.list.provider', params: {'name': o.counterpartName!}),
                    style: t.bodyMedium?.copyWith(color: AppColors.muted)),
            ]),
          ),
          StatusPill(o.status),
        ]),
      ]),
      if (o.lines.isNotEmpty)
        OrderCard(title: Strings.t('orders.detail.articles'), children: [
          for (final l in o.lines)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 4),
              child: Row(children: [
                Expanded(
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text(l.designation, style: t.bodyLarge),
                    Text(Strings.t('orders.detail.quantity', params: {'n': l.quantity}), style: t.bodySmall?.copyWith(color: AppColors.muted)),
                  ]),
                ),
                if (l.unitPrice != null)
                  Text(Money(amount: l.unitPrice!.amount * l.quantity, currency: l.unitPrice!.currency).format(),
                      style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700)),
              ]),
            ),
          if (o.linesTotal != null && o.lines.length > 1) ...[
            const Divider(),
            KeyValueRow(Strings.t('orders.form.total'), o.linesTotal!.format(), strong: true),
          ],
        ]),
      if (o.handover != null)
        OrderCard(children: [
          Text(Strings.t('orders.detail.handoverChosen'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
          const SizedBox(height: 4),
          Text(_handoverLabel(o.handover!), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
          Text(Strings.t('orders.detail.handoverHint.${o.handover!.name}.${o.isProvider ? 'provider' : 'client'}'),
              style: t.bodyMedium?.copyWith(color: AppColors.muted)),
        ]),
      OrderCard(children: [
        if (o.address != null)
          KeyValueRow(Strings.t('orders.detail.where'), [o.address!, if (place != null) place].join(', '))
        else if (place != null)
          KeyValueRow(Strings.t('orders.detail.where'),
              o.isProvider && o.status == TransactionStatus.pending ? Strings.t('orders.detail.addressHidden', params: {'place': place}) : place),
        if (o.desiredStart != null) KeyValueRow(Strings.t('orders.detail.desiredStart'), formatDateTime(o.desiredStart!)),
        if (o.plannedPaymentMode != null)
          KeyValueRow(Strings.t('orders.detail.payment'),
              Strings.t(o.plannedPaymentMode == PaymentMode.cash ? 'orders.form.cash' : 'orders.form.mobileMoney')),
        if (o.details != null && o.details!.isNotEmpty) KeyValueRow(Strings.t('orders.detail.details'), o.details!),
        if (o.reason != null && o.reason!.isNotEmpty) KeyValueRow(Strings.t('orders.detail.reason'), o.reason!),
      ]),
      if (o.isProvider && o.status == TransactionStatus.pending)
        Text(Strings.t('orders.detail.acceptNote'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
    ]);
  }
}

String _handoverLabel(Handover h) => Strings.t(switch (h) {
      Handover.pickup => 'orders.form.handoverPickup',
      Handover.sellerDelivery => 'orders.form.handoverSeller',
      Handover.platformDelivery => 'orders.form.handoverPlatform',
    });

class _Actions extends StatelessWidget {
  const _Actions({required this.order, required this.busy, required this.page});
  final Order order;
  final bool busy;
  final _OrderDetailPageState page;

  @override
  Widget build(BuildContext context) {
    final o = order;
    final Widget? content;
    if (o.prestationId != null) {
      content = FilledButton(
        key: const Key('order-open-prestation'),
        style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
        onPressed: () => page.widget.onOpenPrestation(o.prestationId!, replace: false),
        child: Text(Strings.t('orders.detail.openPrestation')),
      );
    } else if (o.status == TransactionStatus.pending && o.isProvider) {
      content = Row(children: [
        Expanded(
          child: OutlinedButton(
            key: const Key('order-decline'),
            style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(56), shape: const StadiumBorder()),
            onPressed: busy ? null : () => page._decline(o),
            child: Text(Strings.t('orders.detail.decline')),
          ),
        ),
        const SizedBox(width: 12),
        Expanded(
          child: FilledButton(
            key: const Key('order-accept'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
            onPressed: busy ? null : () => page._accept(o),
            child: Text(Strings.t('orders.detail.accept')),
          ),
        ),
      ]);
    } else if (o.status == TransactionStatus.pending) {
      content = OutlinedButton(
        key: const Key('order-cancel'),
        style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(56), shape: const StadiumBorder()),
        onPressed: busy ? null : () => page._cancel(o),
        child: Text(Strings.t('orders.detail.cancel')),
      );
    } else {
      content = null;
    }
    if (content == null) return const SizedBox.shrink();
    return SafeArea(child: Padding(padding: const EdgeInsets.fromLTRB(16, 8, 16, 12), child: content));
  }
}

/// The terms the provider proposes when accepting (EP-052). Pops a [TermsInput].
class TermsSheet extends StatefulWidget {
  const TermsSheet({super.key, required this.order, required this.now});
  final Order order;
  final DateTime Function() now;

  @override
  State<TermsSheet> createState() => _TermsSheetState();
}

class _TermsSheetState extends State<TermsSheet> {
  late final _price = TextEditingController(text: widget.order.linesTotal?.amount.toString() ?? '');
  final _deposit = TextEditingController();
  final _delay = TextEditingController();
  final _quote = QuoteEditorController();
  late final _description = TextEditingController(text: widget.order.details ?? '');
  late DateTime? _start = widget.order.desiredStart?.toLocal();
  String? _error;

  String get _currency => widget.order.linesTotal?.currency ?? 'XAF';

  @override
  void dispose() {
    _price.dispose();
    _deposit.dispose();
    _delay.dispose();
    _quote.dispose();
    _description.dispose();
    super.dispose();
  }

  Future<void> _pickStart() async {
    final picked = await pickDateTime(context, first: widget.now(), initial: _start);
    if (picked != null) setState(() => _start = picked);
  }

  void _submit() {
    final price = int.tryParse(_price.text.replaceAll(RegExp(r'\s'), ''));
    final deposit = _deposit.text.trim().isEmpty ? null : int.tryParse(_deposit.text.replaceAll(RegExp(r'\s'), ''));
    String? error;
    if (price == null || price <= 0) {
      error = 'orders.terms.invalidPrice';
    } else if (_deposit.text.trim().isNotEmpty && (deposit == null || deposit < 0 || deposit >= price)) {
      error = 'orders.terms.invalidDeposit';
    } else if (QuoteEditorController.check(_quote.read(), price: price, deposit: deposit) case final invalid?) {
      error = invalid;
    } else if (_description.text.trim().isEmpty) {
      error = 'orders.terms.descriptionRequired';
    } else if (_start != null && !_start!.isAfter(widget.now())) {
      error = 'orders.terms.startRequired';
    }
    if (error != null) {
      setState(() => _error = Strings.t(error!));
      return;
    }
    Navigator.of(context).pop(TermsInput(
      price: Money(amount: price!, currency: _currency),
      deposit: deposit == null || deposit == 0 ? null : Money(amount: deposit, currency: _currency),
      delay: _delay.text,
      startDate: _start,
      description: _description.text,
      quote: _quote.read()!,
    ));
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
        child: SheetFrame(
          title: Strings.t('orders.terms.title'),
          help: Strings.t('orders.terms.help'),
          child: ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(20, 0, 20, 20), children: [
            TextField(
              key: const Key('terms-price'),
              controller: _price,
              keyboardType: TextInputType.number,
              decoration: InputDecoration(labelText: Strings.t('orders.terms.price')),
            ),
            const SizedBox(height: 10),
            TextField(
              key: const Key('terms-deposit'),
              controller: _deposit,
              keyboardType: TextInputType.number,
              decoration: InputDecoration(labelText: Strings.t('orders.terms.deposit')),
            ),
            // A sale already lists its articles in the order.
            if (widget.order.lines.isEmpty) ...[
              const SizedBox(height: 14),
              QuoteEditor(controller: _quote, currency: _currency, note: Strings.t('quote.note')),
            ],
            const SizedBox(height: 14),
            TextField(
              key: const Key('terms-delay'),
              controller: _delay,
              maxLength: 100,
              decoration: InputDecoration(labelText: Strings.t('orders.terms.delay'), hintText: Strings.t('orders.terms.delayHint')),
            ),
            Text(Strings.t('orders.terms.startDate'), style: Theme.of(context).textTheme.titleSmall),
            const SizedBox(height: 6),
            OutlinedButton.icon(
              key: const Key('terms-start'),
              style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48), alignment: Alignment.centerLeft),
              onPressed: _pickStart,
              icon: const Icon(Icons.event_outlined),
              label: Text(_start == null ? Strings.t('orders.terms.startPick') : formatDateTime(_start!)),
            ),
            const SizedBox(height: 10),
            TextField(
              key: const Key('terms-description'),
              controller: _description,
              maxLength: 2000,
              minLines: 2,
              maxLines: 5,
              decoration: InputDecoration(
                labelText: Strings.t('orders.terms.description'),
                hintText: Strings.t('orders.terms.descriptionHint'),
              ),
            ),
            if (_error != null) InfoBox(_error!, warning: true),
            FilledButton(
              key: const Key('terms-submit'),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
              onPressed: _submit,
              child: Text(Strings.t('orders.terms.submit')),
            ),
          ]),
        ),
      );
}
