import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/format/date_time.dart';
import '../../../core/format/money.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../data/order_repository.dart';
import '../domain/order_models.dart';
import '../domain/quote_models.dart';
import '../../requests/presentation/request_widgets.dart' show Pill;
import 'order_widgets.dart';
import 'status_ui.dart';

int? _read(TextEditingController c) => int.tryParse(c.text.replaceAll(RegExp(r'\s'), ''));

class _Row {
  _Row([QuoteLine? line])
      : designation = TextEditingController(text: line?.designation ?? ''),
        quantity = TextEditingController(text: '${line?.quantity ?? 1}'),
        unitPrice = TextEditingController(text: line?.unitPrice.amount.toString() ?? '');

  final TextEditingController designation;
  final TextEditingController quantity;
  final TextEditingController unitPrice;

  /// Added then left empty: ignored.
  bool get isBlank => designation.text.trim().isEmpty && unitPrice.text.trim().isEmpty;

  int? get total {
    final q = _read(quantity), p = _read(unitPrice);
    return q == null || p == null || q < 1 || p < 1 ? null : q * p;
  }

  QuoteLineInput? get input {
    final q = _read(quantity), p = _read(unitPrice);
    if (designation.text.trim().isEmpty || q == null || p == null) return null;
    if (q < 1 || q > QuoteLineInput.maxQuantity || p < 1 || p > QuoteLineInput.maxUnitPrice) return null;
    return QuoteLineInput(designation: designation.text.trim(), quantity: q, unitPrice: p);
  }

  void dispose() {
    designation.dispose();
    quantity.dispose();
    unitPrice.dispose();
  }
}

/// The lines being typed in a [QuoteEditor]; owned by the sheet that sends them.
class QuoteEditorController extends ChangeNotifier {
  QuoteEditorController([Quote? initial]) {
    for (final l in initial?.lines ?? const <QuoteLine>[]) {
      _rows.add(_Row(l));
    }
  }

  final List<_Row> _rows = [];

  bool get canAdd => _rows.length < QuoteLineInput.maxLines;

  void add() {
    _rows.add(_Row());
    notifyListeners();
  }

  void _remove(_Row row) {
    _rows.remove(row);
    notifyListeners();
    // The fields of the row are still mounted until the next frame.
    WidgetsBinding.instance.addPostFrameCallback((_) => row.dispose());
  }

  void _changed() => notifyListeners();

  /// The total of the lines already complete, for the display.
  int get total => _rows.fold(0, (sum, r) => sum + (r.total ?? 0));

  /// The lines to send, or null when one is incomplete or out of bounds.
  List<QuoteLineInput>? read() {
    final lines = [
      for (final r in _rows)
        if (!r.isBlank) r.input,
    ];
    return lines.contains(null) ? null : lines.cast<QuoteLineInput>();
  }

  /// The rules of D91 (the server checks them again): the key of the message
  /// to show, or null when [lines] agree with the price and the deposit.
  static String? check(List<QuoteLineInput>? lines, {required int price, int? deposit}) {
    if (lines == null) return 'quote.invalidLine';
    if (lines.isEmpty) return null;
    final total = lines.fold(0, (sum, l) => sum + l.total);
    if (total > price) return 'errors.QUOTE_EXCEEDS_PRICE';
    if (deposit != null && deposit > total) return 'errors.DEPOSIT_EXCEEDS_QUOTE';
    return null;
  }

  @override
  void dispose() {
    for (final r in _rows) {
      r.dispose();
    }
    super.dispose();
  }
}

/// Editable list "article, quantity, unit price", with its total.
class QuoteEditor extends StatelessWidget {
  const QuoteEditor({super.key, required this.controller, required this.currency, this.caption, this.help, this.note});
  final QuoteEditorController controller;
  final String currency;
  final String? caption;
  final String? help;

  /// Said under the total, once there is a line.
  final String? note;

  @override
  Widget build(BuildContext context) => ListenableBuilder(
        listenable: controller,
        builder: (context, _) {
          final t = Theme.of(context).textTheme;
          final rows = controller._rows;
          String money(int amount) => Money(amount: amount, currency: currency).format();
          return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            FieldCaption(caption ?? Strings.t('quote.caption'), help: help ?? Strings.t('quote.help')),
            for (final (i, r) in rows.indexed)
              Container(
                key: ObjectKey(r),
                margin: const EdgeInsets.only(bottom: 10),
                padding: const EdgeInsets.fromLTRB(12, 10, 12, 12),
                decoration: BoxDecoration(borderRadius: BorderRadius.circular(12), border: Border.all(color: AppColors.border)),
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  Row(children: [
                    Expanded(
                      child: TextField(
                        key: Key('quote-designation-$i'),
                        controller: r.designation,
                        maxLength: 120,
                        onChanged: (_) => controller._changed(),
                        decoration: InputDecoration(
                          labelText: Strings.t('quote.designation'),
                          hintText: Strings.t('quote.designationHint'),
                          counterText: '',
                        ),
                      ),
                    ),
                    IconButton(
                      key: Key('quote-remove-$i'),
                      tooltip: Strings.t('quote.remove'),
                      onPressed: () => controller._remove(r),
                      icon: const Icon(Icons.delete_outline, color: AppColors.danger),
                    ),
                  ]),
                  const SizedBox(height: 10),
                  Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Expanded(
                      flex: 2,
                      child: TextField(
                        key: Key('quote-quantity-$i'),
                        controller: r.quantity,
                        keyboardType: TextInputType.number,
                        onChanged: (_) => controller._changed(),
                        decoration: InputDecoration(labelText: Strings.t('quote.quantity')),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      flex: 3,
                      child: TextField(
                        key: Key('quote-price-$i'),
                        controller: r.unitPrice,
                        keyboardType: TextInputType.number,
                        onChanged: (_) => controller._changed(),
                        decoration: InputDecoration(labelText: Strings.t('quote.unitPrice')),
                      ),
                    ),
                  ]),
                  if (r.total != null) ...[
                    const SizedBox(height: 6),
                    Text(money(r.total!), textAlign: TextAlign.end, style: t.titleSmall),
                  ],
                ]),
              ),
            if (rows.isNotEmpty) ...[
              KeyValueRow(Strings.t('quote.total'), money(controller.total), strong: true),
              if (note != null) Text(note!, style: t.bodySmall?.copyWith(color: AppColors.muted)),
              const SizedBox(height: 10),
            ],
            DashedButton(key: const Key('quote-add'), label: Strings.t('quote.add'), onPressed: controller.canAdd ? controller.add : null),
          ]);
        },
      );
}

/// The lines of a quote, read only.
class QuoteDetails extends StatelessWidget {
  const QuoteDetails(this.quote, {super.key, this.title});
  final Quote quote;
  final String? title;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Container(
      key: const Key('quote-details'),
      width: double.infinity,
      margin: const EdgeInsets.symmetric(vertical: 6),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(color: AppColors.background, borderRadius: BorderRadius.circular(12)),
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        if (title != null) Text(title!, style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700)),
        for (final l in quote.lines)
          Padding(
            padding: const EdgeInsets.symmetric(vertical: 5),
            child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(l.designation, style: t.bodyMedium),
                  Text('${l.quantity} × ${l.unitPrice.format()}', style: t.bodySmall?.copyWith(color: AppColors.muted)),
                ]),
              ),
              const SizedBox(width: 12),
              Text(l.total.format(), style: t.bodyMedium),
            ]),
          ),
        const Divider(height: 12),
        Row(children: [
          Expanded(child: Text(Strings.t('quote.total'), style: t.titleSmall)),
          Text(quote.total.format(), style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700)),
        ]),
      ]),
    );
  }
}

/// Under a deposit in the terms or a proposal: the articles it pays for, or,
/// for the client, that nothing details it (the quote is optional, D91).
class DepositQuote extends StatelessWidget {
  const DepositQuote({super.key, required this.quote, required this.hasDeposit, required this.isClient});
  final Quote? quote;
  final bool hasDeposit;
  final bool isClient;

  @override
  Widget build(BuildContext context) {
    final q = quote;
    if (q != null) return QuoteDetails(q, title: Strings.t('quote.included'));
    if (!hasDeposit || !isClient) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: Text(Strings.t('quote.noneForDeposit'), style: Theme.of(context).textTheme.bodySmall?.copyWith(color: AppColors.warning)),
    );
  }
}

/// The supplementary quotes of a prestation, with the actions of the reader.
class SupplementaryQuotesCard extends StatelessWidget {
  const SupplementaryQuotesCard({super.key, required this.prestation, required this.busy, required this.onSend, required this.onAct});
  final Prestation prestation;
  final bool busy;
  final VoidCallback onSend;
  final void Function(SupplementaryQuote quote, QuoteAction action) onAct;

  static bool shows(Prestation p) => p.supplementaryQuotes.isNotEmpty || p.canSendQuote;

  static const _amber = OrderStatusStyle(AppColors.warning, AppColors.warningBg, AppColors.warningBorder);
  static const _green = OrderStatusStyle(AppColors.success, AppColors.successBg, AppColors.successBg);
  static const _grey = OrderStatusStyle(AppColors.muted, AppColors.background, AppColors.border);

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final p = prestation;
    return OrderCard(title: Strings.t('quote.extra.section'), children: [
      Text(Strings.t(p.isClient ? 'quote.extra.introClient' : 'quote.extra.introProvider'), style: t.bodySmall?.copyWith(color: AppColors.muted)),
      for (final q in p.supplementaryQuotes) ...[
        const SizedBox(height: 12),
        Row(children: [
          Expanded(child: Text(formatDateTime(q.createdAt.toLocal()), style: t.bodyMedium?.copyWith(color: AppColors.muted))),
          Pill(
            Strings.t('quote.status.${q.status.name}'),
            switch (q.status) { QuoteStatus.pending => _amber, QuoteStatus.accepted => _green, _ => _grey },
          ),
        ]),
        const SizedBox(height: 4),
        Text(q.reason, style: t.bodyLarge),
        QuoteDetails(q.quote),
        if (q.refusalReason != null) Text(Strings.t('quote.extra.refusal', params: {'reason': q.refusalReason!}), style: t.bodyMedium),
        if (q.status == QuoteStatus.pending && p.isClient)
          Row(children: [
            Expanded(
              child: OutlinedButton(
                key: const Key('quote-refuse'),
                onPressed: busy ? null : () => onAct(q, QuoteAction.refuse),
                child: Text(Strings.t('quote.extra.refuse')),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: FilledButton(
                key: const Key('quote-accept'),
                onPressed: busy ? null : () => onAct(q, QuoteAction.accept),
                child: Text(Strings.t('quote.extra.accept')),
              ),
            ),
          ]),
        if (q.status == QuoteStatus.pending && p.isProvider)
          OutlinedButton(
            key: const Key('quote-withdraw'),
            onPressed: busy ? null : () => onAct(q, QuoteAction.withdraw),
            child: Text(Strings.t('quote.extra.withdraw')),
          ),
      ],
      if (p.canSendQuote) ...[
        const SizedBox(height: 12),
        DashedButton(key: const Key('quote-new'), label: Strings.t('quote.extra.send'), onPressed: busy ? null : onSend),
      ],
    ]);
  }
}

/// EP-140: the provider lists the articles and says why. Pops true once sent.
class SupplementaryQuoteSheet extends StatefulWidget {
  const SupplementaryQuoteSheet({super.key, required this.orders, required this.prestation});
  final OrderRepository orders;
  final Prestation prestation;

  @override
  State<SupplementaryQuoteSheet> createState() => _SupplementaryQuoteSheetState();
}

class _SupplementaryQuoteSheetState extends State<SupplementaryQuoteSheet> {
  final _reason = TextEditingController();
  final _quote = QuoteEditorController()..add();

  /// One per sheet: sending again after a network failure never doubles it.
  final _key = newIdempotencyKey();
  String? _error;
  bool _sending = false;

  @override
  void initState() {
    super.initState();
    _reason.addListener(_edited);
    _quote.addListener(_edited);
  }

  /// What was typed since the message may have answered it.
  void _edited() {
    if (_error != null) setState(() => _error = null);
  }

  @override
  void dispose() {
    _reason.dispose();
    _quote.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final lines = _quote.read();
    final error = _reason.text.trim().isEmpty
        ? 'quote.extra.reasonRequired'
        : lines == null
            ? 'quote.invalidLine'
            : lines.isEmpty
                ? 'quote.extra.linesRequired'
                : null;
    if (error != null) {
      setState(() => _error = Strings.t(error));
      return;
    }
    setState(() {
      _sending = true;
      _error = null;
    });
    try {
      await widget.orders.sendQuote(widget.prestation.id, reason: _reason.text, lines: lines!, idempotencyKey: _key);
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      final f = ApiFailure.from(e);
      if (mounted) setState(() => _error = Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds));
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
        child: SheetFrame(
          title: Strings.t('quote.extra.section'),
          help: Strings.t('quote.extra.help'),
          child: ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(20, 0, 20, 20), children: [
            TextField(
              key: const Key('quote-reason'),
              controller: _reason,
              maxLength: 300,
              minLines: 2,
              maxLines: 4,
              decoration: InputDecoration(labelText: Strings.t('quote.extra.reason'), hintText: Strings.t('quote.extra.reasonHint')),
            ),
            const SizedBox(height: 8),
            QuoteEditor(
              controller: _quote,
              currency: widget.prestation.terms.price.currency,
              caption: Strings.t('quote.extra.caption'),
              help: Strings.t('quote.extra.help'),
              note: Strings.t('quote.extra.note'),
            ),
            const SizedBox(height: 14),
            if (_error != null) InfoBox(_error!, warning: true),
            FilledButton(
              key: const Key('quote-send'),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
              onPressed: _sending ? null : _send,
              child: Text(Strings.t('quote.extra.submit')),
            ),
          ]),
        ),
      );
}
