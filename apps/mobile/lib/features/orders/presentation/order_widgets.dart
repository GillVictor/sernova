import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/sheet_frame.dart';

/// White rounded card of the order and prestation screens (mockups D09 to D16).
class OrderCard extends StatelessWidget {
  const OrderCard({super.key, this.title, this.trailing, required this.children});
  final String? title;
  final Widget? trailing;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    // A Material (not a decorated box) so that list tiles inside keep their ink.
    return Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: Material(
        color: AppColors.surface,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(16),
          side: const BorderSide(color: AppColors.border),
        ),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: SizedBox(
            width: double.infinity,
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              if (title != null) ...[
                Row(children: [
                  Expanded(child: Text(title!, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800))),
                  if (trailing != null) trailing!,
                ]),
                const SizedBox(height: 10),
              ],
              ...children,
            ]),
          ),
        ),
      ),
    );
  }
}

/// "Prix ........ 15 000 FCFA".
class KeyValueRow extends StatelessWidget {
  const KeyValueRow(this.label, this.value, {super.key, this.strong = false});
  final String label;
  final String value;
  final bool strong;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final style = strong ? t.titleMedium?.copyWith(fontWeight: FontWeight.w800) : t.bodyLarge;
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Expanded(child: Text(label, style: strong ? style : t.bodyLarge?.copyWith(color: AppColors.muted))),
        const SizedBox(width: 12),
        Flexible(child: Align(alignment: Alignment.centerRight, child: Text(value, textAlign: TextAlign.end, style: style))),
      ]),
    );
  }
}

/// Tinted box that tells what happens next (mockup D16, "Preuve de réalisation requise").
class InfoBox extends StatelessWidget {
  const InfoBox(this.text, {super.key, this.warning = false});
  final String text;
  final bool warning;

  @override
  Widget build(BuildContext context) => Container(
        width: double.infinity,
        margin: const EdgeInsets.only(bottom: 12),
        padding: const EdgeInsets.all(14),
        decoration: BoxDecoration(
          color: warning ? const Color(0xFFFFF7E0) : AppColors.tint,
          borderRadius: BorderRadius.circular(14),
          border: Border.all(color: warning ? const Color(0xFFF6D77A) : const Color(0xFFB9CCF4)),
        ),
        child: Text(text,
            style: Theme.of(context).textTheme.bodyMedium?.copyWith(
                  color: warning ? const Color(0xFF8A4B08) : AppColors.ink,
                  fontWeight: warning ? FontWeight.w700 : FontWeight.w500,
                )),
      );
}

/// Shows the message of a failed action (stable error code of the contract).
void showFailure(BuildContext context, Object error) {
  final f = ApiFailure.from(error);
  ScaffoldMessenger.of(context).showSnackBar(
    SnackBar(content: Text(Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds))),
  );
}

void showDone(BuildContext context, String message) =>
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));

/// Asks for a reason (decline an order, refuse terms, revoke). Pops the text, or null.
Future<String?> askReason(BuildContext context, String title) => showModalBottomSheet<String>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => _ReasonSheet(title: title),
    );

class _ReasonSheet extends StatefulWidget {
  const _ReasonSheet({required this.title});
  final String title;

  @override
  State<_ReasonSheet> createState() => _ReasonSheetState();
}

class _ReasonSheetState extends State<_ReasonSheet> {
  final _text = TextEditingController();
  String? _error;

  @override
  void dispose() {
    _text.dispose();
    super.dispose();
  }

  void _send() {
    if (_text.text.trim().isEmpty) {
      setState(() => _error = Strings.t('orders.reason.required'));
      return;
    }
    Navigator.of(context).pop(_text.text.trim());
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
        child: SheetFrame(
          title: widget.title,
          help: Strings.t('orders.reason.help'),
          child: Padding(
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 20),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              TextField(
                key: const Key('reason-field'),
                controller: _text,
                autofocus: true,
                maxLength: 300,
                minLines: 2,
                maxLines: 4,
                decoration: InputDecoration(
                  labelText: Strings.t('orders.reason.label'),
                  hintText: Strings.t('orders.reason.hint'),
                  errorText: _error,
                ),
              ),
              const SizedBox(height: 8),
              FilledButton(
                key: const Key('reason-send'),
                style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
                onPressed: _send,
                child: Text(Strings.t('orders.reason.send')),
              ),
            ]),
          ),
        ),
      );
}

/// Picks a date then a time, from [first]. Null when cancelled.
Future<DateTime?> pickDateTime(BuildContext context, {required DateTime first, DateTime? initial}) async {
  final start = initial ?? first;
  final day = await showDatePicker(
    context: context,
    firstDate: DateTime(first.year, first.month, first.day),
    lastDate: first.add(const Duration(days: 365)),
    initialDate: start.isBefore(first) ? first : start,
  );
  if (day == null || !context.mounted) return null;
  final time = await showTimePicker(context: context, initialTime: TimeOfDay.fromDateTime(start));
  if (time == null) return null;
  return DateTime(day.year, day.month, day.day, time.hour, time.minute);
}
