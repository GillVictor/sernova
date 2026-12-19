import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../../orders/presentation/order_widgets.dart';
import '../domain/request_models.dart';

/// The provider's terms (EP-044, EP-045): price, optional deposit, delay, start
/// date and conditions. Pops a [ProposalInput], or null when dismissed.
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
  late DateTime? _start = widget.current?.startDate?.toLocal();
  String? _error;

  @override
  void dispose() {
    _price.dispose();
    _deposit.dispose();
    _delay.dispose();
    _conditions.dispose();
    super.dispose();
  }

  Future<void> _pickStart() async {
    final picked = await pickDateTime(context, first: widget.now(), initial: _start);
    if (picked != null) setState(() => _start = picked);
  }

  void _submit() {
    int? read(TextEditingController c) => int.tryParse(c.text.replaceAll(RegExp(r'\s'), ''));
    final price = read(_price);
    final hasDeposit = _deposit.text.trim().isNotEmpty;
    final deposit = hasDeposit ? read(_deposit) : null;
    String? error;
    if (price == null || price <= 0) {
      error = 'requests.sheet.invalidPrice';
    } else if (hasDeposit && (deposit == null || deposit < 0 || deposit >= price)) {
      error = 'requests.sheet.invalidDeposit';
    } else if (_start != null && !_start!.isAfter(widget.now())) {
      error = 'requests.sheet.invalidStart';
    }
    if (error != null) {
      setState(() => _error = Strings.t(error!));
      return;
    }
    Navigator.of(context).pop(ProposalInput(
      price: price!,
      // On an update, an emptied deposit is sent as 0, which removes it.
      deposit: hasDeposit ? (deposit == 0 ? null : deposit) : (widget.current?.deposit != null ? 0 : null),
      delay: _delay.text,
      startDate: _start,
      conditions: _conditions.text,
    ));
  }

  @override
  Widget build(BuildContext context) {
    final unit = widget.currency == 'XAF' || widget.currency == 'XOF' ? 'FCFA' : widget.currency;
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SheetFrame(
        title: Strings.t('requests.sheet.title'),
        help: Strings.t('requests.sheet.help'),
        child: ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(20, 0, 20, 20), children: [
          TextField(
            key: const Key('proposal-price'),
            controller: _price,
            keyboardType: TextInputType.number,
            decoration: InputDecoration(labelText: Strings.t('requests.sheet.price'), suffixText: unit),
          ),
          const SizedBox(height: 10),
          TextField(
            key: const Key('proposal-deposit'),
            controller: _deposit,
            keyboardType: TextInputType.number,
            decoration: InputDecoration(labelText: Strings.t('requests.sheet.deposit'), suffixText: unit),
          ),
          const SizedBox(height: 10),
          TextField(
            key: const Key('proposal-delay'),
            controller: _delay,
            maxLength: 100,
            decoration: InputDecoration(labelText: Strings.t('requests.sheet.delay'), hintText: Strings.t('requests.sheet.delayHint')),
          ),
          Text(Strings.t('requests.sheet.start'), style: Theme.of(context).textTheme.titleSmall),
          const SizedBox(height: 6),
          OutlinedButton.icon(
            key: const Key('proposal-start'),
            style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48), alignment: Alignment.centerLeft),
            onPressed: _pickStart,
            icon: const Icon(Icons.event_outlined),
            label: Text(_start == null ? Strings.t('requests.sheet.startPick') : formatDateTime(_start!)),
          ),
          const SizedBox(height: 10),
          TextField(
            key: const Key('proposal-conditions'),
            controller: _conditions,
            maxLength: 1000,
            minLines: 2,
            maxLines: 5,
            decoration: InputDecoration(
              labelText: Strings.t('requests.sheet.conditions'),
              hintText: Strings.t('requests.sheet.conditionsHint'),
            ),
          ),
          if (_error != null) InfoBox(_error!, warning: true),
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
