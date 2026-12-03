import '../../../core/format/money.dart';
import '../../catalog/domain/enums.dart';
import '../../provider/domain/provider_models.dart';

/// `StatutOffre` of the data dictionary.
enum OfferStatus {
  draft,
  published,
  deactivated,
  unknown;

  static OfferStatus parse(Object? v) => switch (v) {
        'Brouillon' => OfferStatus.draft,
        'Publiee' => OfferStatus.published,
        'Desactivee' => OfferStatus.deactivated,
        _ => OfferStatus.unknown,
      };

  /// Value of the `status` filter of EP-030; null for an unknown status.
  String? get wire => switch (this) {
        OfferStatus.draft => 'Brouillon',
        OfferStatus.published => 'Publiee',
        OfferStatus.deactivated => 'Desactivee',
        OfferStatus.unknown => null,
      };
}

/// One item of EP-030 (the provider's own offers). The contract gives no item
/// schema: the fields are assumptions listed in OP-49.
class MyOffer {
  const MyOffer({
    required this.id,
    required this.title,
    required this.status,
    required this.pricingMode,
    required this.modality,
    this.price,
    this.categoryName,
    this.international = false,
    this.internationalState,
    this.isGood = false,
  });

  final String id;
  final String title;
  final OfferStatus status;
  final PricingMode pricingMode;
  final Modality modality;
  final Money? price;
  final String? categoryName;

  /// `portee` is Internationale.
  final bool international;

  /// `validationInternationale`, when the offer is international.
  final ValidationState? internationalState;

  /// `type` is Bien (OP-51): only goods have items (EP-031).
  final bool isGood;

  /// An international offer stays invisible until an administrator validates it.
  bool get waitsForInternationalValidation =>
      international && internationalState != ValidationState.validated;

  MyOffer withStatus(OfferStatus s) => MyOffer(
        id: id,
        title: title,
        status: s,
        pricingMode: pricingMode,
        modality: modality,
        price: price,
        categoryName: categoryName,
        international: international,
        internationalState: internationalState,
        isGood: isGood,
      );

  factory MyOffer.fromJson(Map<String, dynamic> j) => MyOffer(
        id: j['id'] as String,
        title: (j['title'] as String?) ?? '',
        status: OfferStatus.parse(j['status']),
        pricingMode: PricingMode.parse(j['pricingMode']),
        modality: Modality.parse(j['modality']),
        price: Money.tryParse(j['price']),
        categoryName: j['categoryName'] as String?,
        international: j['scope'] == 'Internationale',
        internationalState: j['internationalValidation'] == null
            ? null
            : ValidationState.parse(j['internationalValidation']),
        isGood: j['type'] == 'Bien',
      );
}

class MyOfferPage {
  const MyOfferPage({required this.items, this.nextCursor});
  final List<MyOffer> items;
  final String? nextCursor;
}
