import 'package:flutter/foundation.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/api/api_failure.dart';
import '../../catalog/data/catalog_repository.dart';
import '../../catalog/domain/attribute_definition.dart';
import '../../catalog/domain/offer_models.dart';
import '../data/my_offers_repository.dart';
import '../domain/offer_draft.dart';

enum DefinitionsStatus { idle, loading, ready, error }

/// State of the "Nouvelle offre" form (EP-026, EP-022). The typed values live
/// in the page; they are handed over as an [OfferDraft] on submit.
class OfferFormController extends ChangeNotifier {
  OfferFormController({
    required MyOffersRepository offers,
    required CatalogRepository catalog,
    required this.currency,
  })  : _offers = offers,
        _catalog = catalog;

  final MyOffersRepository _offers;
  final CatalogRepository _catalog;
  final String currency;

  CategoryNode? category;

  /// `notLeaf` (a parent was chosen, or EP-026 answered CATEGORY_NOT_LEAF).
  String? categoryIssue;

  DefinitionsStatus definitionsStatus = DefinitionsStatus.idle;
  List<AttributeDefinition> definitions = const [];
  ApiFailure? definitionsFailure;

  bool busy = false;

  /// Problems by field key: local keys (`required`, `tooLong`…) or server codes.
  Map<String, String> issues = const {};
  ApiFailure? failure;

  bool _disposed = false;

  /// Only a leaf can carry an offer (CATEGORY_NOT_LEAF): a parent is refused
  /// here, the previous choice is kept.
  Future<void> selectCategory(CategoryNode node) async {
    if (node.children.isNotEmpty) {
      categoryIssue = 'notLeaf';
      _notify();
      return;
    }
    categoryIssue = null;
    category = node;
    await reloadDefinitions();
  }

  Future<void> reloadDefinitions() async {
    final node = category;
    if (node == null) return;
    definitionsStatus = DefinitionsStatus.loading;
    definitionsFailure = null;
    _notify();
    try {
      final defs = await _catalog.fetchCategoryAttributes(node.id);
      if (category?.id != node.id) return; // another category was chosen meanwhile
      definitions = defs;
      definitionsStatus = DefinitionsStatus.ready;
    } catch (e) {
      if (category?.id != node.id) return;
      definitions = const [];
      definitionsFailure = ApiFailure.from(e);
      definitionsStatus = DefinitionsStatus.error;
    }
    _notify();
  }

  /// True when the draft offer was created. A second call while one is
  /// running does nothing.
  Future<bool> submit(OfferDraft draft) async {
    if (busy) return false;
    failure = null;
    final local = validateOfferDraft(draft, definitions);
    if (definitionsStatus == DefinitionsStatus.loading) return false;
    if (definitionsStatus == DefinitionsStatus.error) {
      // The characteristics are unknown: do not send an offer that may lack required ones.
      failure = definitionsFailure ?? const ApiFailure('UNKNOWN');
      issues = local;
      _notify();
      return false;
    }
    issues = local;
    if (local.isNotEmpty) {
      _notify();
      return false;
    }
    busy = true;
    _notify();
    try {
      await _offers.createOffer(draft, currency: currency);
      busy = false;
      _notify();
      return true;
    } on ApiException catch (e) {
      if (e.code == 'CATEGORY_NOT_LEAF') {
        categoryIssue = 'notLeaf';
      } else if (e.status == 422 && e.fieldErrors.isNotEmpty) {
        issues = {for (final f in e.fieldErrors) _field(f.field): f.code};
      } else {
        failure = ApiFailure.from(e);
      }
    } catch (e) {
      failure = ApiFailure.from(e);
    }
    busy = false;
    _notify();
    return false;
  }

  /// Contract field names -> form keys.
  String _field(String name) => switch (name) {
        'categoryId' => 'category',
        'price' => 'price',
        _ => name,
      };

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
