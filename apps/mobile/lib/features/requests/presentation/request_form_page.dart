import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../../../shared/widgets/location_picker_sheet.dart';
import '../../../shared/widgets/sheet_result.dart';
import '../../catalog/data/catalog_repository.dart';
import '../../catalog/domain/offer_models.dart';
import '../../catalog/presentation/categories_picker_sheet.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../../orders/presentation/order_widgets.dart';
import '../data/request_repository.dart';
import '../domain/request_models.dart';

/// Publishing a request (EP-038): one service, an optional place (none = remote),
/// a title, a description, an optional deadline and budget. Pops the created id
/// and the number of providers told.
class RequestFormPage extends StatefulWidget {
  const RequestFormPage({
    super.key,
    required this.requests,
    required this.catalog,
    required this.countryCode,
    required this.currency,
    this.initialLocation,
    this.now = DateTime.now,
  });

  final RequestRepository requests;
  final CatalogRepository catalog;
  final String countryCode;
  final String currency;

  /// The place chosen in the search, if any.
  final LocationSuggestion? initialLocation;
  final DateTime Function() now;

  @override
  State<RequestFormPage> createState() => _RequestFormPageState();
}

class _RequestFormPageState extends State<RequestFormPage> {
  final _title = TextEditingController();
  final _description = TextEditingController();
  final _budget = TextEditingController();
  CategoryNode? _category;
  late LocationSuggestion? _location = widget.initialLocation;
  RequestPlace? _place;
  DateTime? _deadline;
  String? _error;
  bool _busy = false;

  /// The same key while the form is open: a retry after a lost answer does not publish twice.
  final String _key = newIdempotencyKey();

  @override
  void dispose() {
    _title.dispose();
    _description.dispose();
    _budget.dispose();
    super.dispose();
  }

  Future<void> _pickCategory() async {
    final picked = await showModalBottomSheet<List<CategoryNode>>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => CategoriesPickerSheet(
        catalog: widget.catalog,
        initial: [if (_category != null) _category!],
        max: 1,
        leavesOnly: true,
        title: Strings.t('requests.form.category'),
        help: Strings.t('requests.form.categoryHelp'),
        doneLabel: Strings.t('requests.form.categoryDone'),
      ),
    );
    if (picked != null && picked.isNotEmpty) setState(() => _category = picked.first);
  }

  Future<void> _pickLocation() async {
    final r = await showModalBottomSheet<SheetResult<LocationSuggestion>>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => LocationPickerSheet(
        catalog: widget.catalog,
        countryCode: widget.countryCode,
        title: Strings.t('requests.form.location'),
        help: Strings.t('requests.form.locationHelp'),
        searchHelp: Strings.t('requests.form.locationSearch'),
        placeholder: Strings.t('requests.form.locationPlaceholder'),
        emptyLabel: Strings.t('requests.form.locationEmpty'),
        allLabel: Strings.t('requests.form.locationPick'),
        selectedId: _location?.id,
      ),
    );
    if (r != null) setState(() => _location = r.value);
  }

  Future<void> _pickDeadline() async {
    final now = widget.now();
    final day = await showDatePicker(
      context: context,
      firstDate: DateTime(now.year, now.month, now.day),
      lastDate: now.add(const Duration(days: 365)),
      initialDate: _deadline ?? now,
    );
    if (day != null) setState(() => _deadline = day);
  }

  Future<void> _submit() async {
    if (_busy) return;
    final budgetText = _budget.text.replaceAll(RegExp(r'\s'), '');
    final budget = budgetText.isEmpty ? null : int.tryParse(budgetText);
    String? error;
    if (_category == null || _title.text.trim().isEmpty || _description.text.trim().isEmpty) {
      error = 'requests.form.required';
    } else if (budgetText.isNotEmpty && (budget == null || budget <= 0)) {
      error = 'requests.form.invalidBudget';
    }
    if (error != null) {
      setState(() => _error = Strings.t(error!));
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    final navigator = Navigator.of(context);
    try {
      final created = await widget.requests.publish(
        RequestDraft(
          categoryId: _category!.id,
          locationId: _location?.id,
          place: _place,
          title: _title.text,
          description: _description.text,
          deadline: _deadline,
          budget: budget,
          currency: widget.currency,
        ),
        idempotencyKey: _key,
      );
      navigator.pop(created);
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  String get _currencyLabel => widget.currency == 'XAF' || widget.currency == 'XOF' ? 'FCFA' : widget.currency;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(title: Text(Strings.t('requests.form.title'))),
      bottomNavigationBar: BottomAction(
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (_error != null) InfoBox(_error!, warning: true),
          FilledButton(
            key: const Key('request-form-submit'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(54)),
            onPressed: _busy ? null : _submit,
            child: _busy
                ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2))
                : Text(Strings.t('requests.form.submit')),
          ),
        ]),
      ),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 16), children: [
        // Service (mockup D12, first card).
        FormSection(children: [
          FieldCaption(Strings.t('requests.form.category'), help: Strings.t('requests.form.categoryHelp')),
          PickerBox(
            key: const Key('request-form-category'),
            value: _category?.name,
            placeholder: Strings.t('requests.form.categoryPick'),
            onTap: _busy ? null : _pickCategory,
          ),
          const SizedBox(height: 10),
          Text(Strings.t('requests.form.categoryHint'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
        ]),
        // Title and description.
        FormSection(children: [
          FieldCaption(Strings.t('requests.form.titleField'), help: Strings.t('requests.form.titleHelp')),
          TextField(
            key: const Key('request-form-title'),
            controller: _title,
            maxLength: 120,
            enabled: !_busy,
            decoration: InputDecoration(hintText: Strings.t('requests.form.titleHint'), counterText: ''),
          ),
          const SizedBox(height: 14),
          FieldCaption(Strings.t('requests.form.description'), help: Strings.t('requests.form.descriptionHelp')),
          TextField(
            key: const Key('request-form-description'),
            controller: _description,
            maxLength: 2000,
            minLines: 3,
            maxLines: 6,
            enabled: !_busy,
            decoration: InputDecoration(hintText: Strings.t('requests.form.descriptionHint'), counterText: ''),
          ),
        ]),
        // Budget and deadline, side by side.
        FormSection(children: [
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                FieldCaption(Strings.t('requests.form.budget'), help: Strings.t('requests.form.budgetHelp')),
                TextField(
                  key: const Key('request-form-budget'),
                  controller: _budget,
                  enabled: !_busy,
                  keyboardType: TextInputType.number,
                  decoration: InputDecoration(hintText: Strings.t('requests.form.budgetHint'), suffixText: _currencyLabel),
                ),
              ]),
            ),
            const SizedBox(width: 12),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                FieldCaption(Strings.t('requests.form.deadline'), help: Strings.t('requests.form.deadlineHelp')),
                PickerBox(
                  key: const Key('request-form-deadline'),
                  value: _deadline == null ? null : formatDate(_deadline!),
                  placeholder: Strings.t('requests.form.deadlinePick'),
                  icon: Icons.event_outlined,
                  onTap: _busy ? null : _pickDeadline,
                ),
              ]),
            ),
          ]),
        ]),
        // Town or district: who receives the request (optional). The mockup
        // left it out; the application keeps it (D87).
        FormSection(children: [
          FieldCaption(Strings.t('requests.form.location'), help: Strings.t('requests.form.locationHelp')),
          PickerBox(
            key: const Key('request-form-location'),
            value: _location?.label,
            placeholder: Strings.t('requests.form.locationPick'),
            icon: Icons.place_outlined,
            onTap: _busy ? null : _pickLocation,
          ),
          const SizedBox(height: 8),
          Text(Strings.t(_location == null ? 'requests.form.locationNone' : 'requests.form.locationSome'),
              style: t.bodySmall?.copyWith(color: AppColors.muted)),
        ]),
        // How the work is done, for information only.
        FormSection(children: [
          FieldCaption(Strings.t('requests.form.place'), help: Strings.t('requests.form.placeHelp')),
          ChoiceTiles<RequestPlace?>(
            selected: _place,
            onChanged: _busy ? null : (p) => setState(() => _place = p == _place ? null : p),
            options: [
              (RequestPlace.remote, Strings.t('requests.place.ADistance'), const Key('request-form-remote')),
              (RequestPlace.inPerson, Strings.t('requests.place.EnPresentiel'), const Key('request-form-inperson')),
            ],
          ),
        ]),
        TipBox(title: Strings.t('requests.form.tipTitle'), text: Strings.t('requests.form.tipText')),
      ]),
    );
  }
}
