import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../data/catalog_repository.dart';
import '../domain/offer_models.dart';

/// Multi-choice list of the category tree (EP-021), at most [max] choices.
/// Pops the chosen [CategoryNode]s when "done" is pressed (dismissing the sheet
/// returns null). Used by "Devenir prestataire" (EP-011) and the profile (EP-016).
class CategoriesPickerSheet extends StatefulWidget {
  const CategoriesPickerSheet({
    super.key,
    required this.catalog,
    required this.initial,
    required this.title,
    required this.help,
    required this.doneLabel,
    this.leavesOnly = false,
    this.max = 5,
  });

  final CatalogRepository catalog;
  final List<CategoryNode> initial;
  final String title;
  final String help;
  final String doneLabel;
  final int max;

  /// Only the most precise categories can be chosen (a request is for one leaf service, EP-038).
  final bool leavesOnly;

  @override
  State<CategoriesPickerSheet> createState() => _CategoriesPickerSheetState();
}

class _CategoriesPickerSheetState extends State<CategoriesPickerSheet> {
  late Future<List<CategoryNode>> _future = widget.catalog.fetchCategories();
  late final Map<String, CategoryNode> _chosen = {for (final n in widget.initial) n.id: n};

  @override
  Widget build(BuildContext context) => SheetFrame(
        title: widget.title,
        help: widget.help,
        child: FutureBuilder<List<CategoryNode>>(
          future: _future,
          builder: (context, snap) {
            if (snap.hasError) {
              return Padding(
                padding: const EdgeInsets.all(24),
                child: Column(mainAxisSize: MainAxisSize.min, children: [
                  Text(Strings.error('NETWORK'), textAlign: TextAlign.center),
                  const SizedBox(height: 12),
                  OutlinedButton(
                    onPressed: () => setState(() => _future = widget.catalog.fetchCategories()),
                    child: Text(Strings.t('common.retry')),
                  ),
                ]),
              );
            }
            if (!snap.hasData) {
              return const Padding(
                padding: EdgeInsets.all(32),
                child: Center(child: CircularProgressIndicator()),
              );
            }
            final rows = CategoryNode.flatten(snap.data!);
            final full = _chosen.length >= widget.max;
            return Column(mainAxisSize: MainAxisSize.min, children: [
              Flexible(
                child: ListView(shrinkWrap: true, children: [
                  for (final (node, depth) in rows)
                    CheckboxListTile(
                      key: Key('category-${node.id}'),
                      contentPadding: EdgeInsets.only(left: 16.0 + 20 * depth, right: 16),
                      title: Text(node.name),
                      value: _chosen.containsKey(node.id),
                      // With max 1 a new choice replaces the previous one.
                      onChanged: (widget.leavesOnly && node.children.isNotEmpty) ||
                              (!_chosen.containsKey(node.id) && full && widget.max > 1)
                          ? null
                          : (v) => setState(() {
                                if (v == true) {
                                  if (widget.max == 1) _chosen.clear();
                                  _chosen[node.id] = node;
                                } else {
                                  _chosen.remove(node.id);
                                }
                              }),
                    ),
                ]),
              ),
              Padding(
                padding: const EdgeInsets.all(16),
                child: FilledButton(
                  key: const Key('categories-done'),
                  onPressed: () => Navigator.pop(context, _chosen.values.toList()),
                  child: Text(widget.doneLabel),
                ),
              ),
            ]);
          },
        ),
      );
}
