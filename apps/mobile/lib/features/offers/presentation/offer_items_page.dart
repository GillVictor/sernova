import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/field_label.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../../catalog/domain/offer_models.dart';
import '../data/my_offers_repository.dart';
import '../domain/item_draft.dart';
import '../domain/my_offer.dart';
import 'offer_items_controller.dart';

/// "Articles" of a goods offer (UC03, EP-031, EP-032): designation, unit price
/// and availability (stock is not managed).
class OfferItemsPage extends StatefulWidget {
  const OfferItemsPage({super.key, required this.repository, required this.offer});

  final MyOffersRepository repository;
  final MyOffer offer;

  @override
  State<OfferItemsPage> createState() => _OfferItemsPageState();
}

class _OfferItemsPageState extends State<OfferItemsPage> {
  late final OfferItemsController _c = OfferItemsController(widget.repository, widget.offer.id, currency: widget.offer.currency);

  @override
  void initState() {
    super.initState();
    _c.load();
  }

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  Future<void> _openSheet([OfferItem? item]) {
    _c.resetSheet();
    return showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => _ItemSheet(c: _c, item: item),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(Strings.t('offers.items.title', params: {'title': widget.offer.title}))),
        floatingActionButton: FloatingActionButton.extended(
          key: const Key('item-add'),
          onPressed: () => _openSheet(),
          icon: const Icon(Icons.add),
          label: Text(Strings.t('offers.items.add')),
        ),
        body: ListenableBuilder(listenable: _c, builder: (context, _) => _body()),
      );

  Widget _body() {
    switch (_c.status) {
      case ItemsStatus.loading:
        return const Center(child: CircularProgressIndicator());
      case ItemsStatus.error:
        return Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              Text(Strings.error(_c.failure!.code, retryAfterSeconds: _c.failure!.retryAfterSeconds),
                  textAlign: TextAlign.center),
              const SizedBox(height: 12),
              OutlinedButton(
                key: const Key('items-retry'),
                onPressed: _c.load,
                child: Text(Strings.t('offers.mine.retry')),
              ),
            ]),
          ),
        );
      case ItemsStatus.ready:
        return ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 96), children: [
          if (_c.actionFailure != null)
            Padding(
              padding: const EdgeInsets.only(bottom: 8),
              child: Text(
                Strings.error(_c.actionFailure!.code, retryAfterSeconds: _c.actionFailure!.retryAfterSeconds),
                style: const TextStyle(color: AppColors.danger),
              ),
            ),
          if (_c.items.isEmpty)
            Padding(
              padding: const EdgeInsets.all(24),
              child: Text(Strings.t('offers.items.empty'),
                  textAlign: TextAlign.center, style: const TextStyle(color: AppColors.muted)),
            ),
          for (final i in _c.items) _ItemRow(item: i, c: _c, onEdit: () => _openSheet(i)),
        ]);
    }
  }
}

class _ItemRow extends StatelessWidget {
  const _ItemRow({required this.item, required this.c, required this.onEdit});
  final OfferItem item;
  final OfferItemsController c;
  final VoidCallback onEdit;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Card(
      margin: const EdgeInsets.only(top: 12),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 8, 8, 8),
        child: Row(children: [
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(item.designation, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
              Text(item.price?.format() ?? '—', style: t.bodyMedium?.copyWith(color: AppColors.muted)),
              Text(
                Strings.t(item.available ? 'offers.items.available' : 'offers.items.unavailable'),
                style: t.bodySmall?.copyWith(
                    color: item.available ? AppColors.success : AppColors.danger,
                    fontWeight: FontWeight.w600),
              ),
            ]),
          ),
          IconButton(
            key: Key('item-edit-${item.id}'),
            tooltip: Strings.t('offers.items.edit'),
            onPressed: onEdit,
            icon: const Icon(Icons.edit_outlined),
          ),
          Switch(
            key: Key('item-available-${item.id}'),
            value: item.available,
            onChanged: c.busyId == null ? (v) => c.setAvailable(item.id, v) : null,
          ),
        ]),
      ),
    );
  }
}

class _ItemSheet extends StatefulWidget {
  const _ItemSheet({required this.c, this.item});
  final OfferItemsController c;
  final OfferItem? item;

  @override
  State<_ItemSheet> createState() => _ItemSheetState();
}

class _ItemSheetState extends State<_ItemSheet> {
  late final _designation = TextEditingController(text: widget.item?.designation ?? '');
  late final _price = TextEditingController(text: widget.item?.price?.amount.toString() ?? '');
  bool _available = true;

  @override
  void dispose() {
    _designation.dispose();
    _price.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    final navigator = Navigator.of(context);
    final c = widget.c;
    final item = widget.item;
    final ok = item == null
        ? await c.add(designation: _designation.text, priceText: _price.text, available: _available)
        : await c.edit(item, designation: _designation.text, priceText: _price.text);
    if (ok && mounted) navigator.pop(true);
  }

  String? _error(String field) {
    final code = widget.c.issues[field];
    return code == null ? null : Strings.t('offers.items.errors.$field.$code');
  }

  @override
  Widget build(BuildContext context) {
    final c = widget.c;
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SheetFrame(
        title: Strings.t(widget.item == null ? 'offers.items.sheet.addTitle' : 'offers.items.sheet.editTitle'),
        help: Strings.t('offers.items.sheet.help'),
        child: ListenableBuilder(
          listenable: c,
          builder: (context, _) => SingleChildScrollView(
            padding: const EdgeInsets.fromLTRB(20, 4, 20, 20),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              FieldLabel(
                label: Strings.t('offers.items.fields.designation.label'),
                help: Strings.t('offers.items.fields.designation.help'),
              ),
              const SizedBox(height: 4),
              TextField(
                key: const Key('item-designation'),
                controller: _designation,
                enabled: !c.itemBusy,
                textCapitalization: TextCapitalization.sentences,
                inputFormatters: [LengthLimitingTextInputFormatter(maxDesignationLength)],
                decoration: InputDecoration(
                  hintText: Strings.t('offers.items.fields.designation.placeholder'),
                  errorText: _error('designation'),
                ),
              ),
              const SizedBox(height: 16),
              FieldLabel(
                label: Strings.t('offers.items.fields.price.label'),
                help: Strings.t('offers.items.fields.price.help'),
              ),
              const SizedBox(height: 4),
              TextField(
                key: const Key('item-price'),
                controller: _price,
                enabled: !c.itemBusy,
                keyboardType: TextInputType.number,
                inputFormatters: [FilteringTextInputFormatter.allow(RegExp(r'[0-9 ]'))],
                decoration: InputDecoration(
                  hintText: Strings.t('offers.items.fields.price.placeholder'),
                  errorText: _error('price'),
                ),
              ),
              if (widget.item == null) ...[
                const SizedBox(height: 8),
                SwitchListTile(
                  key: const Key('item-sheet-available'),
                  contentPadding: EdgeInsets.zero,
                  title: Text(Strings.t('offers.items.fields.available.label')),
                  subtitle: Text(Strings.t('offers.items.fields.available.help')),
                  value: _available,
                  onChanged: c.itemBusy ? null : (v) => setState(() => _available = v),
                ),
              ],
              if (c.itemFailure != null) ...[
                const SizedBox(height: 8),
                Text(
                  Strings.error(c.itemFailure!.code, retryAfterSeconds: c.itemFailure!.retryAfterSeconds),
                  style: const TextStyle(color: AppColors.danger),
                ),
              ],
              const SizedBox(height: 20),
              FilledButton(
                key: const Key('item-save'),
                onPressed: c.itemBusy ? null : _save,
                child: c.itemBusy
                    ? const SizedBox(height: 20, width: 20, child: CircularProgressIndicator(strokeWidth: 2))
                    : Text(Strings.t('offers.items.sheet.save')),
              ),
            ]),
          ),
        ),
      ),
    );
  }
}
