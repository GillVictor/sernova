import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/format/money.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../../orders/presentation/order_widgets.dart';
import '../../orders/presentation/quote_widgets.dart';
import '../../orders/presentation/status_ui.dart';
import '../domain/request_models.dart';
import 'request_widgets.dart';

/// The provider's terms (EP-044, EP-045), laid out as mockup D13: price and
/// delay side by side, the payment as "Acompte + solde" or "Paiement unique"
/// with the split shown, the start date and a message. Pops a
/// [ProposalInput], or null when dismissed.
class ProposalSheet extends StatefulWidget {
  const ProposalSheet({super.key, required this.currency, this.current, this.now = DateTime.now});
  final String currency;
  final Proposal? current;
  final DateTime Function() now;

  @override
  State<ProposalSheet> createState() => _ProposalSheetState();
}

class _ProposalSheetState extends State<ProposalSheet> {
  late final _price = TextEditingController(text: widget.current?.price.amount.toString() ?? '');
  late final _deposit = TextEditingController(text: widget.current?.deposit?.amount.toString() ?? '');
  late final _delay = TextEditingController(text: widget.current?.delay ?? '');
  late final _conditions = TextEditingController(text: widget.current?.conditions ?? '');
  late final _quote = QuoteEditorController(widget.current?.quote);
  late DateTime? _start = widget.current?.startDate?.toLocal();

  /// "Acompte + solde" chosen; the deposit field shows only then.
  late bool _split = widget.current?.deposit != null;
  String? _error;

  @override
  void dispose() {
    _price.dispose();
    _deposit.dispose();
    _delay.dispose();
    _conditions.dispose();
    _quote.dispose();
    super.dispose();
  }

  Future<void> _pickStart() async {
    final picked = await pickDateTime(context, first: widget.now(), initial: _start);
    if (picked != null) setState(() => _start = picked);
  }

  static int? _read(TextEditingController c) => int.tryParse(c.text.replaceAll(RegExp(r'\s'), ''));

  void _submit() {
    final price = _read(_price);
    final hasDeposit = _split && _deposit.text.trim().isNotEmpty;
    final deposit = hasDeposit ? _read(_deposit) : null;
    String? error;
    if (price == null || price <= 0) {
      error = 'requests.sheet.invalidPrice';
    } else if (hasDeposit && (deposit == null || deposit < 0 || deposit >= price)) {
      error = 'requests.sheet.invalidDeposit';
    } else if (QuoteEditorController.check(_quote.read(), price: price, deposit: deposit) case final invalid?) {
      error = invalid;
    } else if (_start != null && !_start!.isAfter(widget.now())) {
      error = 'requests.sheet.invalidStart';
    }
    if (error != null) {
      setState(() => _error = Strings.t(error!));
      return;
    }
    final quote = _quote.read()!;
    Navigator.of(context).pop(ProposalInput(
      price: price!,
      // On an update, a removed deposit is sent as 0, which removes it.
      deposit: hasDeposit ? (deposit == 0 ? null : deposit) : (widget.current?.deposit != null ? 0 : null),
      delay: _delay.text,
      startDate: _start,
      conditions: _conditions.text,
      // On an update, an emptied quote is sent as an empty list, which removes it.
      quote: quote.isEmpty && widget.current?.quote == null ? null : quote,
    ));
  }

  Widget _field(String caption, String help, Widget field) => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [FieldCaption(caption, help: help), field],
      );

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final unit = widget.currency == 'XAF' || widget.currency == 'XOF' ? 'FCFA' : widget.currency;
    final price = _read(_price);
    final deposit = _read(_deposit);
    final showSplit = _split && price != null && deposit != null && deposit > 0 && deposit < price;
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SheetFrame(
        title: Strings.t('requests.sheet.title'),
        help: Strings.t('requests.sheet.help'),
        child: ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(20, 0, 20, 20), children: [
          Row(children: [
            Expanded(child: Text(Strings.t('requests.sheet.privateHint'), style: t.bodyMedium?.copyWith(color: AppColors.muted))),
            const SizedBox(width: 8),
            Pill(Strings.t('requests.sheet.private'), const OrderStatusStyle(AppColors.primary, AppColors.iconBubble, AppColors.iconBubble)),
          ]),
          const SizedBox(height: 14),
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Expanded(
              child: _field(
                Strings.t('requests.sheet.price'),
                Strings.t('requests.sheet.priceHelp'),
                TextField(
                  key: const Key('proposal-price'),
                  controller: _price,
                  keyboardType: TextInputType.number,
                  onChanged: (_) => setState(() {}),
                  decoration: InputDecoration(suffixText: unit),
                ),
              ),
            ),
            const SizedBox(width: 12),
            Expanded(
              child: _field(
                Strings.t('requests.sheet.delay'),
                Strings.t('requests.sheet.delayHelp'),
                TextField(
                  key: const Key('proposal-delay'),
                  controller: _delay,
                  maxLength: 100,
                  decoration: InputDecoration(hintText: Strings.t('requests.sheet.delayHint'), counterText: ''),
                ),
              ),
            ),
          ]),
          const SizedBox(height: 14),
          FieldCaption(Strings.t('requests.sheet.mode'), help: Strings.t('requests.sheet.modeHelp')),
          ChoiceTiles<bool>(
            options: [
              (true, Strings.t('requests.sheet.split'), const Key('proposal-split')),
              (false, Strings.t('requests.sheet.single'), const Key('proposal-single')),
            ],
            selected: _split,
            onChanged: (v) => setState(() => _split = v),
          ),
          if (_split) ...[
            const SizedBox(height: 14),
            _field(
              Strings.t('requests.sheet.deposit'),
              Strings.t('requests.sheet.depositHelp'),
              TextField(
                key: const Key('proposal-deposit'),
                controller: _deposit,
                keyboardType: TextInputType.number,
                onChanged: (_) => setState(() {}),
                decoration: InputDecoration(suffixText: unit),
              ),
            ),
            if (showSplit) ...[
              const SizedBox(height: 10),
              FigureBox(figures: [
                (
                  Strings.t('requests.sheet.depositShare', params: {'percent': (deposit * 100 / price).round()}),
                  Money(amount: deposit, currency: widget.currency).format(),
                ),
                (Strings.t('requests.sheet.balance'), Money(amount: price - deposit, currency: widget.currency).format()),
              ]),
            ],
          ],
          const SizedBox(height: 14),
          QuoteEditor(controller: _quote, currency: widget.currency, note: Strings.t('quote.note')),
          const SizedBox(height: 14),
          _field(
            Strings.t('requests.sheet.start'),
            Strings.t('requests.sheet.startHelp'),
            PickerBox(
              key: const Key('proposal-start'),
              value: _start == null ? null : formatDateTime(_start!),
              placeholder: Strings.t('requests.sheet.startPick'),
              icon: Icons.event_outlined,
              onTap: _pickStart,
            ),
          ),
          const SizedBox(height: 14),
          _field(
            Strings.t('requests.sheet.conditions'),
            Strings.t('requests.sheet.conditionsHelp'),
            TextField(
              key: const Key('proposal-conditions'),
              controller: _conditions,
              maxLength: 1000,
              minLines: 2,
              maxLines: 5,
              decoration: InputDecoration(hintText: Strings.t('requests.sheet.conditionsHint')),
            ),
          ),
          if (_error != null) InfoBox(_error!, warning: true),
          const SizedBox(height: 4),
          FilledButton(
            key: const Key('proposal-submit'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _submit,
            child: Text(Strings.t(widget.current == null ? 'requests.sheet.submit' : 'requests.sheet.save')),
          ),
        ]),
      ),
    );
  }
}
