import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/field_label.dart';
import '../../catalog/data/catalog_repository.dart';
import '../../catalog/domain/attribute_definition.dart';
import '../../catalog/domain/enums.dart';
import '../../catalog/domain/offer_models.dart';
import '../../catalog/presentation/categories_picker_sheet.dart';
import '../data/my_offers_repository.dart';
import '../domain/offer_draft.dart';
import 'offer_form_controller.dart';

/// "Nouvelle offre" (UC03, EP-026 + EP-022). Pops `true` once the draft is
/// created; the provider publishes it from "Mes offres" (EP-028).
class OfferFormPage extends StatefulWidget {
  const OfferFormPage({
    super.key,
    required this.offers,
    required this.catalog,
    this.currency = 'XAF',
  });

  final MyOffersRepository offers;
  final CatalogRepository catalog;
  final String currency;

  @override
  State<OfferFormPage> createState() => _OfferFormPageState();
}

class _OfferFormPageState extends State<OfferFormPage> {
  late final OfferFormController _c = OfferFormController(
    offers: widget.offers,
    catalog: widget.catalog,
    currency: widget.currency,
  );
  final _title = TextEditingController();
  final _description = TextEditingController();
  final _price = TextEditingController();
  final _fee = TextEditingController();

  OfferType _type = OfferType.service;
  Modality _modality = Modality.atHome;
  PricingMode _pricing = PricingMode.fixed;
  bool _international = false;
  final Set<HandoverMode> _handover = {};
  final Map<String, String> _attrs = {};

  @override
  void dispose() {
    _c.dispose();
    _title.dispose();
    _description.dispose();
    _price.dispose();
    _fee.dispose();
    super.dispose();
  }

  OfferDraft _draft() => OfferDraft(
        categoryId: _c.category?.id,
        title: _title.text,
        description: _description.text,
        type: _type,
        modality: _modality,
        pricingMode: _pricing,
        priceText: _price.text,
        international: _international,
        deliveryFeeText: _fee.text,
        handoverModes: _handover,
        attributes: _attrs,
      );

  Future<void> _pickCategory() async {
    final picked = await showModalBottomSheet<List<CategoryNode>>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => CategoriesPickerSheet(
        catalog: widget.catalog,
        initial: [if (_c.category != null) _c.category!],
        max: 1,
        title: Strings.t('offers.form.fields.category.sheetTitle'),
        help: Strings.t('offers.form.fields.category.sheetHelp'),
        doneLabel: Strings.t('offers.form.fields.category.done'),
      ),
    );
    if (picked == null || picked.isEmpty) return;
    final before = _c.category?.id;
    await _c.selectCategory(picked.first);
    if (_c.category?.id != before) _attrs.clear(); // characteristics belong to a category
  }

  Future<void> _submit() async {
    final navigator = Navigator.of(context);
    if (await _c.submit(_draft()) && mounted) navigator.pop(true);
  }

  static const _localCodes = {'required', 'tooLong', 'invalid', 'notInList'};

  String? _error(String field) {
    final code = _c.issues[field];
    if (code == null) return null;
    final group = field.startsWith('attr-') ? 'attr' : field;
    return _localCodes.contains(code)
        ? Strings.t('offers.form.errors.$group.$code')
        : Strings.t('offers.form.errors.server');
  }

  Widget _label(String field, {bool optional = false}) => FieldLabel(
        label: Strings.t('offers.form.fields.$field.label'),
        help: Strings.t('offers.form.fields.$field.help'),
        optional: optional,
      );

  Widget _chips<T>({
    required List<T> values,
    required T selected,
    required String Function(T) wire,
    required String keyPrefix,
    required String labelGroup,
    required void Function(T) onSelected,
  }) =>
      Wrap(spacing: 8, children: [
        for (final v in values)
          ChoiceChip(
            key: Key('$keyPrefix-${wire(v)}'),
            label: Text(Strings.t('offers.form.$labelGroup.${wire(v)}')),
            selected: v == selected,
            onSelected: _c.busy ? null : (_) => setState(() => onSelected(v)),
          ),
      ]);

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: Text(Strings.t('offers.form.title'))),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 520),
              child: ListenableBuilder(
                listenable: _c,
                builder: (context, _) {
                  final good = _type == OfferType.good;
                  final failure = _c.failure;
                  return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    _label('category'),
                    const SizedBox(height: 4),
                    InkWell(
                      key: const Key('offer-form-category'),
                      onTap: _c.busy ? null : _pickCategory,
                      child: InputDecorator(
                        decoration: InputDecoration(
                          suffixIcon: const Icon(Icons.keyboard_arrow_down),
                          errorText: _c.categoryIssue != null
                              ? Strings.t('offers.form.errors.category.${_c.categoryIssue}')
                              : _error('category'),
                        ),
                        child: Text(
                          _c.category?.name ?? Strings.t('offers.form.fields.category.placeholder'),
                          style: TextStyle(color: _c.category == null ? AppColors.muted : null),
                        ),
                      ),
                    ),
                    ..._attributesSection(),
                    const SizedBox(height: 16),
                    _label('title'),
                    const SizedBox(height: 4),
                    TextField(
                      key: const Key('offer-form-title'),
                      controller: _title,
                      enabled: !_c.busy,
                      textCapitalization: TextCapitalization.sentences,
                      inputFormatters: [LengthLimitingTextInputFormatter(maxTitleLength)],
                      decoration: InputDecoration(
                        hintText: Strings.t('offers.form.fields.title.placeholder'),
                        errorText: _error('title'),
                      ),
                    ),
                    const SizedBox(height: 16),
                    _label('description'),
                    const SizedBox(height: 4),
                    TextField(
                      key: const Key('offer-form-description'),
                      controller: _description,
                      enabled: !_c.busy,
                      minLines: 3,
                      maxLines: 6,
                      textCapitalization: TextCapitalization.sentences,
                      inputFormatters: [LengthLimitingTextInputFormatter(maxDescriptionLength)],
                      decoration: InputDecoration(
                        hintText: Strings.t('offers.form.fields.description.placeholder'),
                        errorText: _error('description'),
                      ),
                    ),
                    const SizedBox(height: 16),
                    _label('type'),
                    const SizedBox(height: 4),
                    _chips<OfferType>(
                      values: OfferType.values,
                      selected: _type,
                      wire: (v) => v.wire,
                      keyPrefix: 'offer-form-type',
                      labelGroup: 'type',
                      onSelected: (v) => _type = v,
                    ),
                    const SizedBox(height: 16),
                    _label('modality'),
                    const SizedBox(height: 4),
                    _chips<Modality>(
                      values: const [Modality.atHome, Modality.onSite, Modality.remote],
                      selected: _modality,
                      wire: (v) => v.wire!,
                      keyPrefix: 'offer-form-modality',
                      labelGroup: 'modality',
                      onSelected: (v) => _modality = v,
                    ),
                    const SizedBox(height: 16),
                    _label('pricing'),
                    const SizedBox(height: 4),
                    _chips<PricingMode>(
                      values: const [PricingMode.fixed, PricingMode.hourly, PricingMode.onQuote],
                      selected: _pricing,
                      wire: (v) => v.wire!,
                      keyPrefix: 'offer-form-pricing',
                      labelGroup: 'pricing',
                      onSelected: (v) => _pricing = v,
                    ),
                    if (_pricing.needsPrice) ...[
                      const SizedBox(height: 16),
                      _label('price'),
                      const SizedBox(height: 4),
                      TextField(
                        key: const Key('offer-form-price'),
                        controller: _price,
                        enabled: !_c.busy,
                        keyboardType: TextInputType.number,
                        inputFormatters: [FilteringTextInputFormatter.allow(RegExp(r'[0-9 ]'))],
                        decoration: InputDecoration(
                          hintText: Strings.t('offers.form.fields.price.placeholder'),
                          suffixText: widget.currency == 'XAF' || widget.currency == 'XOF'
                              ? 'FCFA'
                              : widget.currency,
                          errorText: _error('price'),
                        ),
                      ),
                    ],
                    if (good) ...[
                      const SizedBox(height: 16),
                      _label('deliveryFee', optional: true),
                      const SizedBox(height: 4),
                      TextField(
                        key: const Key('offer-form-delivery-fee'),
                        controller: _fee,
                        enabled: !_c.busy,
                        keyboardType: TextInputType.number,
                        inputFormatters: [FilteringTextInputFormatter.allow(RegExp(r'[0-9 ]'))],
                        decoration: InputDecoration(
                          hintText: Strings.t('offers.form.fields.deliveryFee.placeholder'),
                          errorText: _error('deliveryFee'),
                        ),
                      ),
                      const SizedBox(height: 16),
                      _label('handover', optional: true),
                      const SizedBox(height: 4),
                      Wrap(spacing: 8, children: [
                        for (final m in HandoverMode.values)
                          FilterChip(
                            key: Key('offer-form-handover-${m.wire}'),
                            label: Text(Strings.t('offers.form.handover.${m.wire}')),
                            selected: _handover.contains(m),
                            onSelected: _c.busy
                                ? null
                                : (on) => setState(() => on ? _handover.add(m) : _handover.remove(m)),
                          ),
                      ]),
                    ],
                    const SizedBox(height: 16),
                    _label('international'),
                    SwitchListTile(
                      key: const Key('offer-form-international'),
                      contentPadding: EdgeInsets.zero,
                      title: Text(Strings.t('offers.form.fields.international.switch')),
                      value: _international,
                      onChanged: _c.busy ? null : (v) => setState(() => _international = v),
                    ),
                    if (failure != null) ...[
                      const SizedBox(height: 8),
                      Semantics(
                        liveRegion: true,
                        child: Text(
                          Strings.error(failure.code, retryAfterSeconds: failure.retryAfterSeconds),
                          style: t.bodyMedium?.copyWith(color: AppColors.danger),
                        ),
                      ),
                    ],
                    const SizedBox(height: 24),
                    FilledButton(
                      key: const Key('offer-form-submit'),
                      onPressed: (_c.busy || _c.definitionsStatus == DefinitionsStatus.loading)
                          ? null
                          : _submit,
                      child: _c.busy
                          ? const SizedBox(
                              height: 20, width: 20, child: CircularProgressIndicator(strokeWidth: 2))
                          : Text(Strings.t('offers.form.submit')),
                    ),
                  ]);
                },
              ),
            ),
          ),
        ),
      ),
    );
  }

  List<Widget> _attributesSection() {
    switch (_c.definitionsStatus) {
      case DefinitionsStatus.idle:
        return const [];
      case DefinitionsStatus.loading:
        return const [
          Padding(padding: EdgeInsets.only(top: 16), child: Center(child: CircularProgressIndicator())),
        ];
      case DefinitionsStatus.error:
        return [
          const SizedBox(height: 16),
          Text(Strings.error(_c.definitionsFailure!.code,
              retryAfterSeconds: _c.definitionsFailure!.retryAfterSeconds)),
          Align(
            alignment: Alignment.centerLeft,
            child: TextButton(
              key: const Key('offer-form-attrs-retry'),
              onPressed: _c.reloadDefinitions,
              child: Text(Strings.t('offers.form.retry')),
            ),
          ),
        ];
      case DefinitionsStatus.ready:
        return [for (final d in _c.definitions) ..._attribute(d)];
    }
  }

  List<Widget> _attribute(AttributeDefinition d) {
    final key = 'attr-${d.id}';
    final label = FieldLabel(
      label: d.name,
      help: Strings.t('offers.form.fields.attribute.help'),
      optional: !d.required,
    );
    final Widget input;
    switch (d.valueType) {
      case AttributeValueType.text:
      case AttributeValueType.number:
        input = TextField(
          key: Key('offer-form-$key'),
          enabled: !_c.busy,
          keyboardType: d.valueType == AttributeValueType.number
              ? const TextInputType.numberWithOptions(decimal: true)
              : TextInputType.text,
          onChanged: (v) => _attrs[d.id] = v,
          inputFormatters: [LengthLimitingTextInputFormatter(255)],
          decoration: InputDecoration(errorText: _error(key)),
        );
      case AttributeValueType.boolean:
        input = Wrap(spacing: 8, children: [
          for (final yes in const [true, false])
            ChoiceChip(
              key: Key('offer-form-$key-${yes ? 'yes' : 'no'}'),
              label: Text(Strings.t(yes ? 'offers.form.yes' : 'offers.form.no')),
              selected: _attrs[d.id] == '$yes',
              onSelected: _c.busy ? null : (_) => setState(() => _attrs[d.id] = '$yes'),
            ),
        ]);
      case AttributeValueType.list:
        input = DropdownButtonFormField<String>(
          key: Key('offer-form-$key'),
          initialValue: d.options.contains(_attrs[d.id]) ? _attrs[d.id] : null,
          items: [for (final o in d.options) DropdownMenuItem(value: o, child: Text(o))],
          onChanged: _c.busy ? null : (v) => setState(() => _attrs[d.id] = v ?? ''),
          decoration: InputDecoration(errorText: _error(key)),
        );
      case AttributeValueType.unknown:
        return const []; // a type the app does not know cannot be entered
    }
    return [const SizedBox(height: 16), label, const SizedBox(height: 4), input];
  }
}
