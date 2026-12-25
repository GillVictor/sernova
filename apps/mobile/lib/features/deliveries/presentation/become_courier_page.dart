import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/field_label.dart';
import '../../../shared/widgets/location_picker_sheet.dart';
import '../../../shared/widgets/sheet_result.dart';
import '../../catalog/data/catalog_repository.dart';
import '../../catalog/domain/offer_models.dart';
import '../../provider/domain/provider_activation.dart';
import '../data/delivery_repository.dart';
import '../domain/delivery_models.dart';

/// "Devenir livreur" (UC01, EP-124; D60, D61): the area where the courier
/// takes deliveries. Pops true once the server accepted.
class BecomeCourierPage extends StatefulWidget {
  const BecomeCourierPage({super.key, required this.deliveries, required this.catalog, this.countryCode = 'CG'});

  final DeliveryRepository deliveries;
  final CatalogRepository catalog;
  final String countryCode;

  @override
  State<BecomeCourierPage> createState() => _BecomeCourierPageState();
}

class _BecomeCourierPageState extends State<BecomeCourierPage> {
  final _radius = TextEditingController();
  LocationSuggestion? _location;
  CoverageMode _coverage = CoverageMode.city;
  bool _submitted = false;
  bool _busy = false;
  ApiFailure? _failure;

  @override
  void dispose() {
    _radius.dispose();
    super.dispose();
  }

  int? get _radiusValue => int.tryParse(_radius.text.trim());
  String? get _locationIssue {
    final place = _location;
    if (place == null) return Strings.t('deliveries.become.locationRequired');
    return _coverage == CoverageMode.neighborhood && place.district == null ? Strings.t('provider.become.validation.districtRequired') : null;
  }

  String? get _radiusIssue {
    if (_coverage != CoverageMode.radius) return null;
    final r = _radiusValue;
    return (r == null || r < 1 || r > 500) ? Strings.t('provider.become.validation.radiusRange') : null;
  }

  Future<void> _pickLocation() async {
    final r = await showModalBottomSheet<SheetResult<LocationSuggestion>>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => LocationPickerSheet(
        catalog: widget.catalog,
        countryCode: widget.countryCode,
        title: Strings.t('deliveries.become.location'),
        help: Strings.t('deliveries.become.locationHelp'),
        searchHelp: Strings.t('provider.profile.fields.location.searchHelp'),
        placeholder: Strings.t('provider.profile.fields.location.placeholder'),
        emptyLabel: Strings.t('provider.profile.fields.location.empty'),
        selectedId: _location?.id,
        quarterRequired: _coverage == CoverageMode.neighborhood,
      ),
    );
    final picked = r?.value;
    if (picked != null) setState(() => _location = picked);
  }

  Future<void> _submit() async {
    setState(() => _submitted = true);
    if (_locationIssue != null || _radiusIssue != null || _busy) return;
    setState(() {
      _busy = true;
      _failure = null;
    });
    try {
      await widget.deliveries.activateCourier(CourierActivation(
        locationId: _location!.id,
        coverageMode: _coverage,
        radiusKm: _coverage == CoverageMode.radius ? _radiusValue : null,
      ));
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      if (mounted) {
        setState(() {
          _failure = ApiFailure.from(e);
          _busy = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: Text(Strings.t('deliveries.become.title'))),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 420),
              child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Text(Strings.t('deliveries.become.subtitle'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
                const SizedBox(height: 24),
                FieldLabel(label: Strings.t('deliveries.become.location'), help: Strings.t('deliveries.become.locationHelp')),
                const SizedBox(height: 4),
                InkWell(
                  key: const Key('courier-location'),
                  onTap: _busy ? null : _pickLocation,
                  child: InputDecorator(
                    decoration: InputDecoration(
                      errorText: _submitted ? _locationIssue : null,
                      errorMaxLines: 2,
                      suffixIcon: const Icon(Icons.arrow_drop_down),
                    ),
                    child: Text(_location?.label ?? Strings.t('provider.become.fields.location.placeholder'),
                        style: _location == null ? const TextStyle(color: AppColors.muted) : null),
                  ),
                ),
                const SizedBox(height: 16),
                FieldLabel(label: Strings.t('deliveries.become.coverage'), help: Strings.t('deliveries.become.coverageHelp')),
                const SizedBox(height: 8),
                Wrap(spacing: 8, runSpacing: 8, children: [
                  for (final m in CoverageMode.selectable)
                    ChoiceChip(
                      key: Key('courier-coverage-${m.wire}'),
                      label: Text(Strings.t('provider.become.fields.coverage.options.${m.name}')),
                      selected: _coverage == m,
                      onSelected: _busy ? null : (_) => setState(() => _coverage = m),
                    ),
                ]),
                if (_coverage == CoverageMode.radius) ...[
                  const SizedBox(height: 12),
                  TextField(
                    key: const Key('courier-radius'),
                    controller: _radius,
                    keyboardType: TextInputType.number,
                    decoration: InputDecoration(
                      labelText: Strings.t('provider.become.fields.radius.label'),
                      errorText: _submitted ? _radiusIssue : null,
                    ),
                    onChanged: (_) => setState(() {}),
                  ),
                ],
                if (_failure != null) ...[
                  const SizedBox(height: 16),
                  Text(Strings.error(_failure!.code, retryAfterSeconds: _failure!.retryAfterSeconds),
                      style: t.bodyMedium?.copyWith(color: AppColors.danger)),
                ],
                const SizedBox(height: 24),
                FilledButton(
                  key: const Key('courier-submit'),
                  style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
                  onPressed: _busy ? null : _submit,
                  child: Text(Strings.t('deliveries.become.submit')),
                ),
              ]),
            ),
          ),
        ),
      ),
    );
  }
}
