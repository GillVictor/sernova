import '../../catalog/domain/attribute_definition.dart';
import '../../catalog/domain/enums.dart';

/// `TypeOffre`.
enum OfferType {
  service('Service'),
  good('Bien');

  const OfferType(this.wire);
  final String wire;
}

/// `ModeRemise` (goods only).
/// `ModeRemise` of the data dictionary.
enum HandoverMode {
  pickup('RetraitClient'),
  sellerDelivery('LivraisonVendeur'),
  platformDelivery('LivraisonPlateforme');

  const HandoverMode(this.wire);
  final String wire;
}

extension PricingModeWire on PricingMode {
  /// Dictionary value; null for an unknown mode (never sent).
  String? get wire => switch (this) {
        PricingMode.fixed => 'Fixe',
        PricingMode.hourly => 'Horaire',
        PricingMode.onQuote => 'SurDevis',
        PricingMode.unknown => null,
      };

  /// Fixe and Horaire need a price (> 0).
  bool get needsPrice => this == PricingMode.fixed || this == PricingMode.hourly;
}

extension ModalityWire on Modality {
  String? get wire => switch (this) {
        Modality.remote => 'ADistance',
        Modality.atHome => 'ADomicile',
        Modality.onSite => 'EnLocal',
        Modality.unknown => null,
      };
}

/// What the form holds, as typed (texts are raw).
class OfferDraft {
  const OfferDraft({
    required this.categoryId,
    required this.title,
    required this.description,
    this.type = OfferType.service,
    this.modality = Modality.atHome,
    this.pricingMode = PricingMode.fixed,
    this.priceText = '',
    this.deliveryFeeText = '',
    this.handoverModes = const {},
    this.attributes = const {},
  });

  final String? categoryId;
  final String title;
  final String description;
  final OfferType type;
  final Modality modality;
  final PricingMode pricingMode;
  final String priceText;
  final String deliveryFeeText;
  final Set<HandoverMode> handoverModes;

  /// Value typed for each characteristic, by definition id.
  final Map<String, String> attributes;
}

const maxTitleLength = 120;
const maxDescriptionLength = 2000;

/// "15 000" -> 15000; null when it is not a whole number.
int? parseWholeAmount(String s) => int.tryParse(s.trim().replaceAll(RegExp(r'[\s  ]'), ''));

/// Local checks before EP-026. Keys: `category`, `title`, `description`,
/// `price`, `deliveryFee`, `attr-<definitionId>`; values: `required`,
/// `tooLong`, `invalid`, `notInList`.
Map<String, String> validateOfferDraft(OfferDraft d, List<AttributeDefinition> definitions) {
  final out = <String, String>{};
  if (d.categoryId == null) out['category'] = 'required';
  final title = d.title.trim();
  if (title.isEmpty) {
    out['title'] = 'required';
  } else if (title.length > maxTitleLength) {
    out['title'] = 'tooLong';
  }
  final desc = d.description.trim();
  if (desc.isEmpty) {
    out['description'] = 'required';
  } else if (desc.length > maxDescriptionLength) {
    out['description'] = 'tooLong';
  }
  if (d.pricingMode.needsPrice) {
    final price = parseWholeAmount(d.priceText);
    if (d.priceText.trim().isEmpty) {
      out['price'] = 'required';
    } else if (price == null || price <= 0) {
      out['price'] = 'invalid';
    }
  }
  if (d.type == OfferType.good && d.deliveryFeeText.trim().isNotEmpty) {
    final fee = parseWholeAmount(d.deliveryFeeText);
    if (fee == null || fee < 0) out['deliveryFee'] = 'invalid';
  }
  for (final def in definitions) {
    final v = (d.attributes[def.id] ?? '').trim();
    final key = 'attr-${def.id}';
    if (v.isEmpty) {
      if (def.required) out[key] = 'required';
      continue;
    }
    if (def.valueType == AttributeValueType.number && num.tryParse(v.replaceAll(',', '.')) == null) {
      out[key] = 'invalid';
    } else if (def.valueType == AttributeValueType.list && !def.options.contains(v)) {
      out[key] = 'notInList';
    }
  }
  return out;
}

/// EP-026 body. Call only after [validateOfferDraft] found nothing. Amounts are
/// `{amount, currency}` in the smallest currency unit (contract, "Montants"); goods only carry delivery fee and handover
/// modes; empty characteristics are left out.
Map<String, Object?> offerDraftToJson(OfferDraft d, {required String currency}) {
  final good = d.type == OfferType.good;
  final fee = good ? parseWholeAmount(d.deliveryFeeText) : null;
  return {
    'categoryId': d.categoryId,
    'title': d.title.trim(),
    'description': d.description.trim(),
    'type': d.type.wire,
    'modality': d.modality.wire,
    'pricingMode': d.pricingMode.wire,
    if (d.pricingMode.needsPrice) 'price': {'amount': parseWholeAmount(d.priceText), 'currency': currency},
    'currency': currency,
    if (fee != null) 'deliveryFee': {'amount': fee, 'currency': currency},
    if (good && d.handoverModes.isNotEmpty)
      'handoverModes': [
        for (final m in HandoverMode.values)
          if (d.handoverModes.contains(m)) m.wire
      ],
    'attributes': [
      for (final e in d.attributes.entries)
        if (e.value.trim().isNotEmpty) {'definitionId': e.key, 'value': e.value.trim()},
    ],
  };
}

/// Currency of the country of the profile (the contract's default for `currency`):
/// CFA franc BEAC (XAF) or BCEAO (XOF); XAF when the country is not listed (OP-62).
String defaultCurrencyFor(String countryCode) =>
    const {'SN', 'CI', 'ML', 'BF', 'BJ', 'TG', 'NE', 'GW'}.contains(countryCode.toUpperCase()) ? 'XOF' : 'XAF';
