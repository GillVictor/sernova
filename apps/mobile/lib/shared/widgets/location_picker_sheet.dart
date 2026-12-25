import 'dart:async';

import 'package:flutter/material.dart';

import '../../core/l10n/strings.dart';
import '../../core/theme/app_colors.dart';
import '../../features/catalog/data/catalog_repository.dart';
import '../../features/catalog/domain/offer_models.dart';
import 'help_tooltip.dart';
import 'sheet_frame.dart';
import 'sheet_result.dart';

/// Location picker in two steps (EP-023, D92): the city, then its quarters, or
/// the whole city. Typing a quarter's name in the first step finds it directly.
/// Pops a `SheetResult<LocationSuggestion>`. When [allLabel] is set, a first row
/// clears the choice (`SheetResult(null)`).
class LocationPickerSheet extends StatefulWidget {
  const LocationPickerSheet({
    super.key,
    required this.catalog,
    required this.countryCode,
    required this.title,
    required this.help,
    required this.searchHelp,
    required this.placeholder,
    required this.emptyLabel,
    this.selectedId,
    this.allLabel,
    this.quarterRequired = false,
  });

  final CatalogRepository catalog;
  final String countryCode;
  final String title;
  final String help;
  final String searchHelp;
  final String placeholder;
  final String emptyLabel;
  final String? allLabel;
  final String? selectedId;

  /// The whole city is not offered (a coverage limited to the quarter).
  final bool quarterRequired;

  /// Longest lists EP-023 is asked for: every city, every quarter of a city.
  static const cityLimit = 50;
  static const quarterLimit = 100;

  @override
  State<LocationPickerSheet> createState() => _LocationPickerSheetState();
}

class _LocationPickerSheetState extends State<LocationPickerSheet> {
  final _text = TextEditingController();
  Timer? _timer;

  /// The city whose quarters are listed; null in the first step.
  LocationSuggestion? _city;
  late Future<List<LocationSuggestion>> _future = _search();

  Future<List<LocationSuggestion>> _search() => widget.catalog.searchLocations(
        countryCode: widget.countryCode,
        cityId: _city?.id,
        q: _text.text,
        limit: _city == null ? LocationPickerSheet.cityLimit : LocationPickerSheet.quarterLimit,
      );

  void _reload() => setState(() {
        _future = _search();
      });

  void _onChanged(String _) {
    _timer?.cancel();
    _timer = Timer(const Duration(milliseconds: 300), () {
      if (mounted) _reload();
    });
  }

  void _showQuartersOf(LocationSuggestion? city) {
    _timer?.cancel();
    _text.clear();
    _city = city;
    _reload();
  }

  void _choose(LocationSuggestion? place) => Navigator.pop(context, SheetResult<LocationSuggestion>(place));

  @override
  void dispose() {
    _timer?.cancel();
    _text.dispose();
    super.dispose();
  }

  Widget? _check(bool selected) => selected ? const Icon(Icons.check, color: AppColors.primary) : null;

  Widget _message(String text) => Padding(
        padding: const EdgeInsets.all(16),
        child: Text(text, style: const TextStyle(color: AppColors.muted)),
      );

  Widget _tile(LocationSuggestion place) {
    final opens = _city == null && place.districtCount > 0;
    return ListTile(
      key: Key('place-${place.id}'),
      leading: Icon(opens ? Icons.location_city_outlined : Icons.place_outlined),
      title: Text(_city == null ? place.label : place.district ?? place.city),
      subtitle: opens
          ? Text(Strings.t(place.districtCount == 1 ? 'locationPicker.quarterCountOne' : 'locationPicker.quarterCount',
              params: {'count': place.districtCount}))
          : null,
      trailing: opens ? const Icon(Icons.chevron_right, color: AppColors.muted) : _check(place.id == widget.selectedId),
      onTap: () => opens ? _showQuartersOf(place) : _choose(place),
    );
  }

  List<Widget> _rows(List<LocationSuggestion> found) {
    final city = _city;
    final allLabel = widget.allLabel;
    final typing = _text.text.trim().isNotEmpty;
    return [
      if (city == null && allLabel != null && !typing)
        ListTile(title: Text(allLabel), trailing: _check(widget.selectedId == null), onTap: () => _choose(null)),
      if (city != null && !widget.quarterRequired && !typing)
        ListTile(
          key: const Key('place-whole-city'),
          leading: const Icon(Icons.location_city_outlined),
          title: Text(Strings.t('locationPicker.wholeCity', params: {'city': city.city})),
          trailing: _check(city.id == widget.selectedId),
          onTap: () => _choose(city),
        ),
      if (found.isEmpty) _message(city == null ? widget.emptyLabel : Strings.t('locationPicker.noQuarter')),
      for (final place in found) _tile(place),
    ];
  }

  @override
  Widget build(BuildContext context) {
    final city = _city;
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SheetFrame(
        title: widget.title,
        help: widget.help,
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (city != null)
            Padding(
              padding: const EdgeInsets.fromLTRB(8, 0, 16, 4),
              child: Row(children: [
                IconButton(
                  key: const Key('place-back'),
                  tooltip: Strings.t('locationPicker.back'),
                  icon: const Icon(Icons.arrow_back),
                  onPressed: () => _showQuartersOf(null),
                ),
                Expanded(
                  child: Text(
                    Strings.t('locationPicker.quartersOf', params: {'city': city.city}),
                    style: Theme.of(context).textTheme.titleMedium,
                  ),
                ),
              ]),
            ),
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 0, 8, 8),
            child: TextField(
              controller: _text,
              onChanged: _onChanged,
              decoration: InputDecoration(
                hintText: city == null ? widget.placeholder : Strings.t('locationPicker.quarterPlaceholder'),
                prefixIcon: const Icon(Icons.search),
                suffixIcon: HelpTooltip(widget.searchHelp),
              ),
            ),
          ),
          Flexible(
            child: FutureBuilder<List<LocationSuggestion>>(
              future: _future,
              builder: (context, snap) {
                if (snap.connectionState != ConnectionState.done) {
                  return const Padding(padding: EdgeInsets.all(32), child: Center(child: CircularProgressIndicator()));
                }
                if (snap.hasError) {
                  return Padding(
                    padding: const EdgeInsets.all(24),
                    child: Column(mainAxisSize: MainAxisSize.min, children: [
                      Text(Strings.error('NETWORK'), textAlign: TextAlign.center),
                      const SizedBox(height: 12),
                      OutlinedButton(onPressed: _reload, child: Text(Strings.t('common.retry'))),
                    ]),
                  );
                }
                return ListView(shrinkWrap: true, children: _rows(snap.data!));
              },
            ),
          ),
        ]),
      ),
    );
  }
}
