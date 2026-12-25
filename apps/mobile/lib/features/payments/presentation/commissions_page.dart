import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/domain/country.dart';
import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../../orders/presentation/order_widgets.dart';
import '../data/payment_repository.dart';
import '../domain/payment_models.dart';
import 'payment_page.dart' show formatRate, ordinal;
import 'payment_widgets.dart';

/// "Mes commissions" (EP-059, EP-060, EP-122; mockup D23): the launch
/// exemptions, the debit mandate, the blocking, and each commission.
class CommissionsPage extends StatefulWidget {
  const CommissionsPage({super.key, required this.payments, this.countryCode = 'CG'});
  final PaymentRepository payments;
  final String countryCode;

  @override
  State<CommissionsPage> createState() => _CommissionsPageState();
}

class _CommissionsPageState extends State<CommissionsPage> {
  CommissionsOverview? _o;
  ApiFailure? _failure;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _failure = null);
    try {
      final o = await widget.payments.commissions();
      if (mounted) setState(() => _o = o);
    } catch (e) {
      if (mounted) setState(() => _failure = ApiFailure.from(e));
    }
  }

  Future<void> _requestMandate() async {
    final done = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => MandateSheet(payments: widget.payments, countryCode: widget.countryCode),
    );
    if (done == true && mounted) {
      showDone(context, Strings.t('payments.mandate.requested'));
      await _load();
    }
  }

  @override
  Widget build(BuildContext context) {
    final o = _o;
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(title: Text(Strings.t('payments.commissions.title'))),
      body: o != null
          ? RefreshIndicator(onRefresh: _load, child: _body(context, o))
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
    );
  }

  Widget _body(BuildContext context, CommissionsOverview o) {
    final t = Theme.of(context).textTheme;
    final m = o.mandate;
    return ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 24), children: [
      if (o.blocked) InfoBox(Strings.t('payments.commissions.blocked', params: {'amount': o.totalDue.format()}), warning: true),
      ExemptionCard(used: o.exemptionsUsed, total: o.exemptionsTotal),
      OrderCard(
        title: Strings.t('payments.mandate.title'),
        trailing: StatusChip(
          text: Strings.t('payments.mandate.status.${m.status.name}'),
          tone: switch (m.status) {
            MandateStatus.approved => ChipTone.success,
            MandateStatus.pending => ChipTone.info,
            MandateStatus.none => ChipTone.warning,
            _ => ChipTone.danger,
          },
        ),
        children: [
          if (m.maskedNumber != null)
            Row(children: [
              ModeBadge(mode: PayMode.mobileMoney, operator: m.operator),
              const SizedBox(width: 10),
              Text(m.maskedNumber!, style: t.bodyLarge),
            ]),
          const SizedBox(height: 8),
          Text(Strings.t('payments.mandate.explain.${m.status.name}'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
          if (m.status.canRequest) ...[
            const SizedBox(height: 12),
            FilledButton(
              key: const Key('mandate-request'),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
              onPressed: _requestMandate,
              child: Text(Strings.t('payments.mandate.request')),
            ),
          ],
        ],
      ),
      OrderCard(
        title: Strings.t('payments.commissions.list'),
        trailing: Text('${o.items.length}', style: const TextStyle(color: AppColors.muted)),
        children: [
          if (o.items.isEmpty) Text(Strings.t('payments.commissions.empty'), style: const TextStyle(color: AppColors.muted)),
          for (final c in o.items) _CommissionRow(c),
        ],
      ),
      Text(Strings.t('payments.commissions.note'), style: t.bodySmall?.copyWith(color: AppColors.muted)),
    ]);
  }
}

class _CommissionRow extends StatelessWidget {
  const _CommissionRow(this.c);
  final Commission c;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final last = c.lastCollection;
    final lines = <String>[
      Strings.t('payments.commissions.line', params: {
        'rank': ordinal(c.rank),
        'base': c.base.format(),
        'rate': formatRate(c.rate),
      }),
      if (c.status == CommissionStatus.due && last != null)
        Strings.t(last.status == 'Echoue' ? 'payments.commissions.debitFailed' : 'payments.commissions.debitPending',
            params: {'attempt': last.attempt, 'cause': last.cause ?? ''}),
      if (c.settledAt != null) Strings.t('payments.commissions.settledAt', params: {'date': formatDateTime(c.settledAt!)}),
    ];
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 8),
      child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(c.prestationReference, style: t.bodyLarge?.copyWith(fontWeight: FontWeight.w700)),
            for (final l in lines) Text(l, style: t.bodySmall?.copyWith(color: AppColors.muted)),
          ]),
        ),
        const SizedBox(width: 8),
        Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
          Text(c.payable.format(), style: t.titleSmall?.copyWith(fontWeight: FontWeight.w800)),
          const SizedBox(height: 4),
          StatusChip(
            text: Strings.t('payments.commissionStatus.${c.status.name}'),
            tone: switch (c.status) {
              CommissionStatus.due => ChipTone.warning,
              CommissionStatus.settled => ChipTone.success,
              _ => ChipTone.info,
            },
          ),
        ]),
      ]),
    );
  }
}

/// EP-060: the operator and the number to debit. The number goes to the
/// operator only; ServNova keeps it masked.
class MandateSheet extends StatefulWidget {
  const MandateSheet({super.key, required this.payments, this.countryCode = 'CG'});
  final PaymentRepository payments;
  final String countryCode;

  @override
  State<MandateSheet> createState() => _MandateSheetState();
}

class _MandateSheetState extends State<MandateSheet> {
  late final _operators = MobileOperator.of(widget.countryCode);
  late MobileOperator _operator = _operators.first;
  late final _phone = TextEditingController(text: '${Country.of(widget.countryCode).dialCode} ');
  bool _busy = false;
  String? _error;

  /// One key per sheet: sending again after a lost answer replays the request.
  final String _key = newIdempotencyKey();

  @override
  void dispose() {
    _phone.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.payments.requestMandate(_operator, _phone.text, idempotencyKey: _key);
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      final f = ApiFailure.from(e);
      if (mounted) {
        setState(() => _error = f.code == 'VALIDATION_FAILED' ? Strings.t('payments.mandate.phoneInvalid') : Strings.error(f.code));
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SheetFrame(
        title: Strings.t('payments.mandate.sheetTitle'),
        help: Strings.t('payments.mandate.help'),
        child: ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(20, 0, 20, 20), children: [
          Text(Strings.t('payments.mandate.sheetIntro'), style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: AppColors.muted)),
          const SizedBox(height: 12),
          SegmentedButton<MobileOperator>(
            segments: [
              for (final op in _operators) ButtonSegment(value: op, label: Text(op.wire)),
            ],
            selected: {_operator},
            onSelectionChanged: (s) => setState(() => _operator = s.first),
          ),
          const SizedBox(height: 12),
          TextField(
            key: const Key('mandate-phone'),
            controller: _phone,
            keyboardType: TextInputType.phone,
            decoration: InputDecoration(labelText: Strings.t('payments.mandate.phone'), errorText: _error),
          ),
          const SizedBox(height: 16),
          FilledButton(
            key: const Key('mandate-send'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _busy ? null : _send,
            child: Text(Strings.t('payments.mandate.send')),
          ),
        ]),
      ));
}
