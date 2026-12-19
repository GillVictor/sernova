import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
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
    this.now = DateTime.now,
  });

  final RequestRepository requests;
  final CatalogRepository catalog;
  final String countryCode;
  final String currency;
  final DateTime Function() now;

  @override
  State<RequestFormPage> createState() => _RequestFormPageState();
}

class _RequestFormPageState extends State<RequestFormPage> {
  final _title = TextEditingController();
  final _description = TextEditingController();
  final _budget = TextEditingController();
  CategoryNode? _category;
  LocationSuggestion? _location;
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
        title: Strings.t('requests.form.location'),
        help: Strings.t('requests.form.locationHelp'),
        searchHelp: Strings.t('requests.form.locationSearch'),
        placeholder: Strings.t('requests.form.locationPlaceholder'),
        emptyLabel: Strings.t('requests.form.locationEmpty'),
        allLabel: Strings.t('requests.form.locationPick'),
        selectedId: _location?.id,
        search: (q) => widget.catalog.searchLocations(countryCode: widget.countryCode, q: q),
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

  Widget _picker(
          {required Key key, required String label, required String value, required bool empty, required VoidCallback onTap, IconData? icon}) =>
      Padding(
        padding: const EdgeInsets.only(bottom: 14),
        child: InkWell(
          key: key,
          onTap: _busy ? null : onTap,
          child: InputDecorator(
            decoration: InputDecoration(labelText: label, suffixIcon: Icon(icon ?? Icons.expand_more)),
            child: Text(value, style: TextStyle(color: empty ? AppColors.muted : null)),
          ),
        ),
      );

  @override
  Widget build(BuildContext context) => Scaffold(
        backgroundColor: AppColors.background,
        appBar: AppBar(title: Text(Strings.t('requests.form.title'))),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          InfoBox(Strings.t('requests.form.help')),
          _picker(
            key: const Key('request-form-category'),
            label: Strings.t('requests.form.category'),
            value: _category?.name ?? Strings.t('requests.form.categoryPick'),
            empty: _category == null,
            onTap: _pickCategory,
          ),
          _picker(
            key: const Key('request-form-location'),
            label: Strings.t('requests.form.location'),
            value: _location?.label ?? Strings.t('requests.form.locationPick'),
            empty: _location == null,
            onTap: _pickLocation,
            icon: Icons.place_outlined,
          ),
          TextField(
            key: const Key('request-form-title'),
            controller: _title,
            maxLength: 120,
            decoration: InputDecoration(labelText: Strings.t('requests.form.titleField'), hintText: Strings.t('requests.form.titleHint')),
          ),
          TextField(
            key: const Key('request-form-description'),
            controller: _description,
            maxLength: 2000,
            minLines: 3,
            maxLines: 6,
            decoration: InputDecoration(
              labelText: Strings.t('requests.form.description'),
              hintText: Strings.t('requests.form.descriptionHint'),
            ),
          ),
          _picker(
            key: const Key('request-form-deadline'),
            label: Strings.t('requests.form.deadline'),
            value: _deadline == null ? Strings.t('requests.form.deadlinePick') : formatDate(_deadline!),
            empty: _deadline == null,
            onTap: _pickDeadline,
            icon: Icons.event_outlined,
          ),
          TextField(
            key: const Key('request-form-budget'),
            controller: _budget,
            keyboardType: TextInputType.number,
            decoration: InputDecoration(
                labelText: Strings.t('requests.form.budget'),
                suffixText: widget.currency == 'XAF' || widget.currency == 'XOF' ? 'FCFA' : widget.currency),
          ),
          const SizedBox(height: 16),
          if (_error != null) InfoBox(_error!, warning: true),
          FilledButton(
            key: const Key('request-form-submit'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _busy ? null : _submit,
            child: _busy
                ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2))
                : Text(Strings.t('requests.form.submit')),
          ),
        ]),
      );
}
