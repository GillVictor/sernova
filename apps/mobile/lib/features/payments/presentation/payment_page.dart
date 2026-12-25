import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../../orders/presentation/order_widgets.dart';
import '../data/payment_repository.dart';
import '../domain/payment_models.dart';
import 'payment_widgets.dart';

/// One payment of a prestation (D53). The client declares how they paid
/// (mockup D20); the beneficiary confirms or says nothing arrived (D21), then
/// sees the commission of the operation (D23).
class PaymentPage extends StatefulWidget {
  const PaymentPage({super.key, required this.payments, required this.payment, required this.title, this.countryCode = 'CG', this.onOpenCommissions});

  final PaymentRepository payments;
  final Payment payment;

  /// Title of the prestation, frozen at the agreement.
  final String title;

  /// Gives the Mobile Money operators proposed (D92).
  final String countryCode;

  /// Opens "Mes commissions" (provider); null hides the button.
  final VoidCallback? onOpenCommissions;

  @override
  State<PaymentPage> createState() => _PaymentPageState();
}

/// What the reader chooses on D20: cash, or Mobile Money with an operator.
typedef _Choice = ({PayMode mode, MobileOperator? operator});

class _PaymentPageState extends State<PaymentPage> {
  late Payment _p = widget.payment;
  CommissionsOverview? _overview;
  late _Choice _choice = _defaultChoice(widget.payment);
  bool _busy = false;

  /// One key per declaration: a retry after a lost answer replays it.
  String _declareKey = newIdempotencyKey();

  static _Choice _defaultChoice(Payment p) {
    final op = p.operator ?? p.payeeAccount?.operator;
    if (p.mode == PayMode.cash || op == null) return (mode: PayMode.cash, operator: null);
    return (mode: PayMode.mobileMoney, operator: op);
  }

  @override
  void initState() {
    super.initState();
    _loadOverview();
  }

  Future<void> _loadOverview() async {
    if (!_p.isBeneficiary || _p.commission == null) return;
    try {
      final o = await widget.payments.commissions();
      if (mounted) setState(() => _overview = o);
    } catch (_) {
      // The commission card still shows; only the exemption counter is missing.
    }
  }

  Future<void> _run(Future<Payment> Function() action, String doneKey) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      final updated = await action();
      if (!mounted) return;
      setState(() => _p = updated);
      showDone(context, Strings.t(doneKey, params: {'amount': _p.amount.format()}));
      await _loadOverview();
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _declare() async {
    // A new choice is a new declaration: the key changes with it.
    final key = _declareKey;
    await _run(() => widget.payments.declare(_p.id, _choice.mode, operator: _choice.operator, idempotencyKey: key), 'payments.done.declared');
    if (_p.status == PaymentStatus.declared) _declareKey = newIdempotencyKey();
  }

  Future<void> _confirm() => _run(() => widget.payments.confirm(_p.id), 'payments.done.confirmed');

  Future<void> _notReceived() async {
    final sure = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text(Strings.t('payments.notReceivedTitle')),
        content: Text(Strings.t('payments.notReceivedBody', params: {'amount': _p.amount.format()})),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, false), child: Text(Strings.t('common.cancel'))),
          FilledButton(
              key: const Key('payment-not-received-sure'), onPressed: () => Navigator.pop(c, true), child: Text(Strings.t('payments.notReceived'))),
        ],
      ),
    );
    if (sure == true) await _run(() => widget.payments.notReceived(_p.id), 'payments.done.notReceived');
  }

  String get _heading {
    if (_p.isPayer) {
      if (!_p.status.isOwed) return Strings.t('payments.titlePayment');
      return Strings.t(_p.nature == PaymentNature.deliveryFee ? 'payments.titlePayCourier' : 'payments.titlePay');
    }
    if (_p.status == PaymentStatus.confirmed && _p.commission != null) return Strings.t('payments.titleCommission');
    return Strings.t(_p.status == PaymentStatus.declared ? 'payments.titleConfirm' : 'payments.titlePayment');
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        backgroundColor: AppColors.background,
        appBar: AppBar(title: Text(_heading)),
        body: ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 24), children: _body(context)),
        bottomNavigationBar: _actions(),
      );

  List<Widget> _body(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final p = _p;
    final name = p.counterpartName;
    final commission = p.commission;
    if (p.isBeneficiary && p.status == PaymentStatus.confirmed && commission != null) {
      return _commissionView(context, p, commission);
    }

    return [
      OrderCard(children: [
        Text(Strings.t('payments.nature.${p.nature.name}'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
        Text([widget.title, if (name != null) name].join(' · '), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800)),
        const Divider(height: 24),
        KeyValueRow(
          p.isPayer && name != null ? Strings.t('payments.amountDueTo', params: {'name': name}) : Strings.t('payments.amountExpected'),
          p.amount.format(),
          strong: true,
        ),
      ]),
      if (p.isPayer && p.status.isOwed) ...[
        _modeChooser(context, p),
        TipBox(
          title: Strings.t('payments.directTitle'),
          text: Strings.t('payments.directInfo', params: {'name': name ?? Strings.t('payments.theProvider')}),
        ),
      ],
      if (p.isBeneficiary && p.status == PaymentStatus.declared) ...[
        OrderCard(
          title: Strings.t('payments.declaredBy', params: {'name': name ?? Strings.t('payments.theClient')}),
          trailing: PaymentStatusPill(p.status),
          children: [
            Row(children: [
              ModeBadge(mode: p.mode, operator: p.operator),
              const SizedBox(width: 12),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(modeLabel(p.mode, p.operator), style: t.bodyLarge),
                  if (p.declaredAt != null)
                    Text(Strings.t('payments.declaredAt', params: {'date': formatDateTime(p.declaredAt!)}),
                        style: t.bodySmall?.copyWith(color: AppColors.muted)),
                ]),
              ),
            ]),
            const SizedBox(height: 16),
            PaymentSteps(status: p.status),
          ],
        ),
        TipBox(title: Strings.t('payments.confirmTitle'), text: Strings.t('payments.confirmInfo', params: {'amount': p.amount.format()})),
      ],
      if (p.isPayer && !p.status.isOwed)
        OrderCard(children: [
          PaymentSteps(status: p.status),
          if (p.mode != null) ...[const SizedBox(height: 12), KeyValueRow(Strings.t('payments.mode'), modeLabel(p.mode, p.operator))],
        ]),
      _statusRow(context, p),
    ];
  }

  Widget _modeChooser(BuildContext context, Payment p) {
    final account = p.payeeAccount;
    Widget option(_Choice c, String label, {String? subtitle, Key? key}) {
      final selected = c.mode == _choice.mode && c.operator == _choice.operator;
      return Padding(
        padding: const EdgeInsets.only(bottom: 10),
        child: Material(
          color: selected ? AppColors.tint : AppColors.surface,
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(14),
            side: BorderSide(color: selected ? AppColors.primary : AppColors.border, width: selected ? 2 : 1),
          ),
          child: InkWell(
            key: key,
            borderRadius: BorderRadius.circular(14),
            onTap: _busy
                ? null
                : () => setState(() {
                      if (_choice != c) _declareKey = newIdempotencyKey();
                      _choice = c;
                    }),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 12),
              child: Row(children: [
                Icon(selected ? Icons.radio_button_checked : Icons.radio_button_off, color: selected ? AppColors.primary : AppColors.muted),
                const SizedBox(width: 10),
                if (c.mode == PayMode.mobileMoney) ...[ModeBadge(mode: c.mode, operator: c.operator), const SizedBox(width: 10)],
                Expanded(
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text(label, style: Theme.of(context).textTheme.bodyLarge),
                    if (subtitle != null) Text(subtitle, style: Theme.of(context).textTheme.bodySmall?.copyWith(color: AppColors.muted)),
                  ]),
                ),
              ]),
            ),
          ),
        ),
      );
    }

    String? numberFor(MobileOperator op) => account != null && account.operator == op
        ? Strings.t('payments.payeeNumber', params: {'name': p.counterpartName ?? Strings.t('payments.theProvider'), 'number': account.number})
        : null;

    return OrderCard(title: Strings.t('payments.howTitle'), children: [
      option((mode: PayMode.cash, operator: null), Strings.t('payments.cash'), key: const Key('pay-cash')),
      // A courier's number is never shown (D78): without a number known to the
      // app, the delivery fee is paid in cash at the handover.
      for (final op in {...MobileOperator.of(widget.countryCode), if (account != null) account.operator})
        if (p.nature != PaymentNature.deliveryFee || account?.operator == op)
          option((mode: PayMode.mobileMoney, operator: op), modeLabel(PayMode.mobileMoney, op), subtitle: numberFor(op), key: Key('pay-${op.name}')),
    ]);
  }

  Widget _statusRow(BuildContext context, Payment p) {
    final key = switch (p.status) {
      PaymentStatus.expected => p.isPayer ? 'payments.statusRow.toDeclare' : 'payments.statusRow.awaitingClient',
      PaymentStatus.declared => p.isPayer ? 'payments.statusRow.awaitingConfirmation' : 'payments.statusRow.toConfirm',
      PaymentStatus.contested => p.isPayer ? 'payments.statusRow.notReceivedPayer' : 'payments.statusRow.notReceivedBeneficiary',
      PaymentStatus.confirmed => 'payments.statusRow.confirmed',
      PaymentStatus.unknown => 'payments.statusRow.unknown',
    };
    return OrderCard(children: [
      Row(children: [
        Expanded(child: Text(Strings.t('payments.statusLabel'), style: Theme.of(context).textTheme.bodyLarge)),
        StatusChip(
            text: Strings.t(key),
            tone: p.status == PaymentStatus.confirmed
                ? ChipTone.success
                : p.status == PaymentStatus.contested
                    ? ChipTone.danger
                    : ChipTone.warning),
      ]),
    ]);
  }

  /// Mockup D23: the commission of the confirmed operation.
  List<Widget> _commissionView(BuildContext context, Payment p, Commission c) {
    final t = Theme.of(context).textTheme;
    final o = _overview;
    final exempted = c.status == CommissionStatus.exempted;
    return [
      OrderCard(
        title: Strings.t('payments.confirmedTitle'),
        trailing: PaymentStatusPill(p.status),
        children: [
          Text(
            [
              widget.title,
              if (p.counterpartName != null) p.counterpartName!,
              Strings.t('payments.received', params: {'amount': p.amount.format()})
            ].join(' · '),
            style: t.bodyMedium?.copyWith(color: AppColors.muted),
          ),
        ],
      ),
      OrderCard(title: Strings.t('payments.commission.title'), children: [
        KeyValueRow(Strings.t('payments.commission.part'), c.base.format()),
        KeyValueRow(Strings.t('payments.commission.rate'), Strings.t('payments.commission.rateValue', params: {'rate': formatRate(c.rate)})),
        KeyValueRow(Strings.t('payments.commission.computed'), c.amount.format()),
        if (exempted) KeyValueRow(Strings.t('payments.commission.exemption', params: {'rank': ordinal(c.rank)}), '− ${c.amount.format()}'),
        const SizedBox(height: 8),
        Container(
          padding: const EdgeInsets.all(14),
          decoration: BoxDecoration(color: AppColors.background, borderRadius: BorderRadius.circular(12)),
          child: Row(children: [
            Expanded(child: Text(Strings.t('payments.commission.toPay'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800))),
            Text(c.payable.format(), style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800, color: AppColors.primary)),
          ]),
        ),
      ]),
      if (o != null) ExemptionCard(used: o.exemptionsUsed, total: o.exemptionsTotal),
      if (c.status == CommissionStatus.due && (o == null || o.mandate.status != MandateStatus.approved))
        InfoBox(Strings.t('payments.commission.mandateNeeded'), warning: true)
      else if (c.status == CommissionStatus.due)
        InfoBox(Strings.t('payments.commission.willBeDebited'))
      else
        TipBox(
          title: Strings.t('payments.commission.fromNextTitle', params: {'n': ordinal((o?.exemptionsTotal ?? 2) + 1)}),
          text: Strings.t('payments.commission.fromNext'),
        ),
    ];
  }

  Widget? _actions() {
    final p = _p;
    final buttons = <Widget>[
      if (p.isPayer && p.status.isOwed)
        FilledButton(
          key: const Key('payment-declare'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
          onPressed: _busy ? null : _declare,
          child: Text(Strings.t('payments.declare')),
        ),
      if (p.isBeneficiary && p.status == PaymentStatus.declared) ...[
        FilledButton(
          key: const Key('payment-confirm'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
          onPressed: _busy ? null : _confirm,
          child: Text(Strings.t('payments.confirm', params: {'amount': p.amount.format()})),
        ),
        const SizedBox(height: 10),
        OutlinedButton(
          key: const Key('payment-not-received'),
          style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(56)),
          onPressed: _busy ? null : _notReceived,
          child: Text(Strings.t('payments.notReceived')),
        ),
      ],
      if (p.isBeneficiary && p.status == PaymentStatus.confirmed && widget.onOpenCommissions != null)
        FilledButton(
          key: const Key('payment-open-commissions'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
          onPressed: widget.onOpenCommissions,
          child: Text(Strings.t('payments.myCommissions')),
        ),
    ];
    if (buttons.isEmpty) return null;
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: buttons),
      ),
    );
  }
}

/// "5 %" or "2,5 %".
String formatRate(num rate) {
  final text = rate == rate.roundToDouble() ? rate.toInt().toString() : rate.toString().replaceAll('.', ',');
  return text;
}

/// "1re", "2e", "3e" (French ordinals of the mockup).
String ordinal(int n) => n == 1 ? Strings.t('payments.ordinalFirst') : Strings.t('payments.ordinal', params: {'n': n});
