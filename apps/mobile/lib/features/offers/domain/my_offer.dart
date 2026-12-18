import '../../../core/format/money.dart';
import '../../catalog/domain/enums.dart';

/// `StatutOffre` of the data dictionary.
enum OfferStatus {
  draft,
  underReview,
  published,
  deactivated,
  unknown;

  static OfferStatus parse(Object? v) => switch (v) {
        'Brouillon' => OfferStatus.draft,
        'EnVerification' => OfferStatus.underReview,
        'Publiee' => OfferStatus.published,
        'Desactivee' => OfferStatus.deactivated,
        _ => OfferStatus.unknown,
      };

  /// Value of the `status` filter of EP-030; null for an unknown status.
  String? get wire => switch (this) {
        OfferStatus.draft => 'Brouillon',
        OfferStatus.underReview => 'EnVerification',
        OfferStatus.published => 'Publiee',
        OfferStatus.deactivated => 'Desactivee',
        OfferStatus.unknown => null,
      };
}

/// One item of EP-030 (the provider's own offers): offerSummary plus status,
/// currency, rejection reason and article count.
class MyOffer {
  const MyOffer({
    required this.id,
    required this.title,
    required this.status,
    required this.pricingMode,
    required this.modality,
    this.price,
    this.categoryName,
    this.currency = 'XAF',
    this.rejectionReason,
    this.isGood = false,
  });

  final String id;
  final String title;
  final OfferStatus status;
  final PricingMode pricingMode;
  final Modality modality;
  final Money? price;
  final String? categoryName;

  /// Currency of the offer (ISO 4217): the articles are priced in it.
  final String currency;

  /// Why an administrator sent the offer back to draft (D58), if so.
  final String? rejectionReason;

  /// `type` is Bien (OP-63): only goods have items (EP-031).
  final bool isGood;

  MyOffer withStatus(OfferStatus s) => MyOffer(
        id: id,
        title: title,
        status: s,
        pricingMode: pricingMode,
        modality: modality,
        price: price,
        categoryName: categoryName,
        currency: currency,
        rejectionReason: rejectionReason,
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
        currency: (j['currency'] as String?) ?? Money.tryParse(j['price'])?.currency ?? 'XAF',
        rejectionReason: j['rejectionReason'] as String?,
        isGood: j['type'] == 'Bien',
      );
}

class MyOfferPage {
  const MyOfferPage({required this.items, this.nextCursor});
  final List<MyOffer> items;
  final String? nextCursor;
}
