import '../../../core/format/money.dart';
import '../../closure/domain/closure_models.dart';
import '../../deliveries/domain/delivery_models.dart';
import 'quote_models.dart';

/// Status of an order (`StatutCommande`) or of a prestation (`StatutPrestation`),
/// docs/transaction-state-machine.md sections 1 and 2. [wire] is the value of
/// the contract, also sent in the `status` query parameter.
enum TransactionStatus {
  // Order (EP-051 to EP-054).
  pending('EnAttente'),
  accepted('Acceptee'),
  cancelled('Annulee'),
  expired('Expiree'),
  // Prestation (EP-062 to EP-069, EP-118 to EP-120).
  awaitingTerms('EnAttenteDeValidation'),
  scheduled('Planifiee'),
  inProgress('EnCours'),
  completed('Terminee'),
  validated('Validee'),
  disputed('Contestee'),
  revoked('Revoquee'),
  unknown('');

  const TransactionStatus(this.wire);
  final String wire;

  static TransactionStatus parse(Object? v) =>
      TransactionStatus.values.firstWhere((s) => s.wire.isNotEmpty && s.wire == v, orElse: () => TransactionStatus.unknown);

  /// No action can follow (the row is kept for the history).
  bool get isFinal => switch (this) {
        cancelled || expired || validated || revoked => true,
        _ => false,
      };
}

/// What a row of a list opens: the order (EP-117) or the prestation (EP-066).
enum RowKind { order, prestation }

/// A row of EP-116 (orders) or EP-065 (prestations). Only a display name of
/// the other party, never contact details.
class OrderSummary {
  const OrderSummary({
    required this.id,
    required this.reference,
    required this.title,
    required this.status,
    this.kind = RowKind.prestation,
    this.counterpartName,
    this.total,
    this.updatedAt,
    this.unreadMessages = 0,
  });

  final String id;
  final String reference; // e.g. "CMD-2026-000012" or "SN-2026-000007"
  final String title;
  final TransactionStatus status;
  final RowKind kind;
  final String? counterpartName;
  final Money? total;
  final DateTime? updatedAt;

  /// Messages received and not read (D89); always 0 for an order.
  final int unreadMessages;

  factory OrderSummary.fromPrestationJson(Map<String, dynamic> j) => OrderSummary(
        id: j['id'] as String,
        reference: (j['reference'] as String?) ?? '',
        title: (j['title'] as String?) ?? '',
        status: TransactionStatus.parse(j['status']),
        counterpartName: j['counterpartName'] as String?,
        total: Money.tryParse(j['total']),
        updatedAt: DateTime.tryParse((j['updatedAt'] as String?) ?? ''),
        unreadMessages: (j['unreadMessages'] as num?)?.toInt() ?? 0,
      );

  factory OrderSummary.fromOrder(Order o) => OrderSummary(
        id: o.id,
        reference: o.reference,
        title: o.title,
        status: o.status,
        kind: RowKind.order,
        counterpartName: o.counterpartName,
        total: o.linesTotal,
        updatedAt: o.updatedAt,
      );
}

class OrderPage {
  const OrderPage({required this.items, this.nextCursor});
  final List<OrderSummary> items;
  final String? nextCursor;
}

/// `ModeRemise` of a goods order.
enum Handover {
  pickup('RetraitClient'),
  sellerDelivery('LivraisonVendeur'),
  platformDelivery('LivraisonPlateforme');

  const Handover(this.wire);
  final String wire;

  static Handover? parse(Object? v) {
    for (final h in Handover.values) {
      if (h.wire == v) return h;
    }
    return null;
  }

  /// The seller or ServNova brings the goods: the client's address is needed.
  bool get needsAddress => this != Handover.pickup;
}

/// `ModeReglement` (D62): settled directly between the parties.
enum PaymentMode {
  cash('Especes'),
  mobileMoney('MobileMoney');

  const PaymentMode(this.wire);
  final String wire;

  static PaymentMode? parse(Object? v) {
    for (final m in PaymentMode.values) {
      if (m.wire == v) return m;
    }
    return null;
  }
}

class OrderLine {
  const OrderLine({required this.itemId, required this.designation, required this.quantity, this.unitPrice});
  final String itemId;
  final String designation;
  final int quantity;
  final Money? unitPrice;

  factory OrderLine.fromJson(Map<String, dynamic> j) => OrderLine(
        itemId: j['itemId'] as String,
        designation: (j['designation'] as String?) ?? '',
        quantity: (j['quantity'] as num?)?.toInt() ?? 1,
        unitPrice: Money.tryParse(j['unitPrice']),
      );
}

/// Schema `order` (EP-051, EP-116, EP-117). [address] is null for the provider
/// until the order is accepted (no precise home shown before it is needed).
class Order {
  const Order({
    required this.id,
    required this.reference,
    required this.offerId,
    required this.title,
    required this.status,
    required this.role,
    required this.lines,
    required this.plannedPaymentMode,
    required this.expiresAt,
    this.counterpartName,
    this.linesTotal,
    this.handover,
    this.address,
    this.locationName,
    this.desiredStart,
    this.details,
    this.cancelledBy,
    this.reason,
    this.prestationId,
    this.createdAt,
    this.updatedAt,
    this.locationId,
    this.resumesPrestationId,
  });

  final String id;
  final String reference;
  final String offerId;
  final String title;
  final TransactionStatus status;

  /// `client` or `provider`: the part the reader plays.
  final String role;
  final String? counterpartName;
  final List<OrderLine> lines;
  final Money? linesTotal;
  final Handover? handover;
  final String? address;
  final String? locationName;
  final DateTime? desiredStart;
  final PaymentMode? plannedPaymentMode;
  final String? details;
  final DateTime expiresAt;
  final String? cancelledBy;
  final String? reason;
  final String? prestationId;
  final DateTime? createdAt;
  final DateTime? updatedAt;
  final String? locationId;

  /// The revoked prestation that this order resumes (D75).
  final String? resumesPrestationId;

  bool get isProvider => role == 'provider';

  factory Order.fromJson(Map<String, dynamic> j) => Order(
        id: j['id'] as String,
        reference: (j['reference'] as String?) ?? '',
        offerId: (j['offerId'] as String?) ?? '',
        title: (j['title'] as String?) ?? '',
        status: TransactionStatus.parse(j['status']),
        role: (j['role'] as String?) ?? 'client',
        counterpartName: j['counterpartName'] as String?,
        lines: [
          for (final e in (j['lines'] as List? ?? const [])) OrderLine.fromJson(e as Map<String, dynamic>),
        ],
        linesTotal: Money.tryParse(j['linesTotal']),
        handover: Handover.parse(j['handoverMode']),
        address: j['address'] as String?,
        locationName: j['locationName'] as String?,
        desiredStart: _date(j['desiredStart']),
        plannedPaymentMode: PaymentMode.parse(j['plannedPaymentMode']),
        details: j['details'] as String?,
        expiresAt: _date(j['expiresAt']) ?? DateTime.now().toUtc(),
        cancelledBy: j['cancelledBy'] as String?,
        reason: j['reason'] as String?,
        prestationId: j['prestationId'] as String?,
        createdAt: _date(j['createdAt']),
        updatedAt: _date(j['updatedAt']),
        locationId: j['locationId'] as String?,
        resumesPrestationId: j['resumesPrestationId'] as String?,
      );
}

/// What the client sends with EP-051.
class OrderInput {
  const OrderInput({
    required this.paymentMode,
    this.quantities = const {},
    this.handover,
    this.address,
    this.locationId,
    this.desiredStart,
    this.details,
    this.resumesPrestationId,
  });

  /// itemId to quantity (goods only).
  final Map<String, int> quantities;
  final Handover? handover;
  final String? address;
  final String? locationId;
  final DateTime? desiredStart;
  final PaymentMode paymentMode;
  final String? details;

  /// Set when the client orders again after a revocation (D75).
  final String? resumesPrestationId;

  Map<String, dynamic> toJson() => {
        if (quantities.isNotEmpty)
          'items': [
            for (final e in quantities.entries)
              if (e.value > 0) {'itemId': e.key, 'quantity': e.value},
          ],
        if (handover != null) 'handoverMode': handover!.wire,
        if (address != null && address!.trim().isNotEmpty) 'address': address!.trim(),
        if (locationId != null) 'locationId': locationId,
        if (desiredStart != null) 'desiredStart': desiredStart!.toUtc().toIso8601String(),
        'plannedPaymentMode': paymentMode.wire,
        if (details != null && details!.trim().isNotEmpty) 'details': details!.trim(),
        if (resumesPrestationId != null) 'resumesPrestationId': resumesPrestationId,
      };
}

/// What the provider proposes when accepting (EP-052): the terms to freeze.
class TermsInput {
  const TermsInput({
    required this.price,
    required this.description,
    this.deposit,
    this.delay,
    this.startDate,
    this.quote = const [],
  });

  final Money price;
  final Money? deposit;
  final String? delay;
  final DateTime? startDate;
  final String description;

  /// The tools and materials included in the price (D91); empty: no quote.
  final List<QuoteLineInput> quote;

  /// Amounts only: the order's currency applies (the server refuses another one).
  Map<String, dynamic> toJson() => {
        'price': {'amount': price.amount},
        if (deposit != null && deposit!.amount > 0) 'deposit': {'amount': deposit!.amount},
        if (delay != null && delay!.trim().isNotEmpty) 'delay': delay!.trim(),
        if (startDate != null) 'startDate': startDate!.toUtc().toIso8601String(),
        'description': description.trim(),
        if (quote.isNotEmpty) 'quote': [for (final l in quote) l.toJson()],
      };
}

/// `ConditionsFigees`: what both parties agreed, frozen at acceptance.
class FrozenTerms {
  const FrozenTerms({
    required this.description,
    required this.price,
    this.deposit,
    this.delay,
    this.startsAt,
    this.place,
    this.handover,
    this.deliveryFee,
    this.commissionRate,
    this.quote,
  });

  final String description;
  final Money price;
  final Money? deposit;
  final String? delay;
  final DateTime? startsAt;
  final String? place;
  final Handover? handover;
  final Money? deliveryFee;

  /// Shown to the provider only (the commission concerns their part, D53).
  final num? commissionRate;

  /// The tools and materials that the price includes (D91), if detailed.
  final Quote? quote;

  factory FrozenTerms.fromJson(Map<String, dynamic> j) => FrozenTerms(
        description: (j['description'] as String?) ?? '',
        price: Money.tryParse(j['price']) ?? const Money(amount: 0, currency: 'XAF'),
        deposit: Money.tryParse(j['deposit']),
        delay: j['delay'] as String?,
        startsAt: _date(j['startsAt']),
        place: j['place'] as String?,
        handover: Handover.parse(j['handoverMode']),
        deliveryFee: Money.tryParse(j['deliveryFee']),
        commissionRate: j['commissionRate'] as num?,
        quote: Quote.tryParse(j['quote']),
      );
}

/// Schema `prestation` (EP-066 and the answers of its transitions).
class Prestation {
  const Prestation({
    required this.id,
    required this.reference,
    required this.title,
    required this.status,
    required this.role,
    required this.terms,
    required this.version,
    this.orderId,
    this.counterpartName,
    this.termsDeadline,
    this.validationDeadline,
    this.revokedBy,
    this.resumeProposedAt,
    this.dispute,
    this.reviews,
    this.delivery,
    this.unreadMessages = 0,
    this.supplementaryQuotes = const [],
  });

  final String id;
  final String reference;
  final String title;
  final TransactionStatus status;
  final String role;
  final String? orderId;
  final String? counterpartName;
  final FrozenTerms terms;
  final DateTime? termsDeadline;
  final DateTime? validationDeadline;
  final int version;

  /// Who revoked it (`client`, `provider`, `system`, `admin`); null otherwise.
  final String? revokedBy;

  /// When the provider proposed to resume it (D75).
  final DateTime? resumeProposedAt;

  /// The dispute on this prestation, if any (D76).
  final Dispute? dispute;

  /// The cross reviews, for a party (D76).
  final PrestationReviews? reviews;

  /// The delivery by ServNova of a sale, once the seller declared it ready (lot 7).
  final Delivery? delivery;

  /// Messages of the other party not read yet (D89).
  final int unreadMessages;
  /// Asked for after the agreement (D91), oldest first.
  final List<SupplementaryQuote> supplementaryQuotes;

  /// EP-140: while scheduled or in progress, one waiting for the client at most.
  bool get canSendQuote =>
      isProvider &&
      (status == TransactionStatus.scheduled || status == TransactionStatus.inProgress) &&
      !supplementaryQuotes.any((q) => q.status == QuoteStatus.pending);

  /// The terms chose the delivery by ServNova (D78).
  bool get deliveredByPlatform => terms.handover == Handover.platformDelivery;

  /// D76: during the execution either party may contest; once completed, the
  /// client only and before the validation deadline (the server decides).
  bool canContest(DateTime now) =>
      dispute == null &&
      (status == TransactionStatus.inProgress ||
          (status == TransactionStatus.completed && isClient && (validationDeadline == null || now.isBefore(validationDeadline!))));

  bool get isClient => role == 'client';
  bool get isProvider => role == 'provider';

  /// D75: a revoked order can be ordered again by the client (a new order).
  bool get canOrderAgain => isClient && status == TransactionStatus.revoked && orderId != null;

  /// D75: the provider may invite the client once, unless the provider revoked it.
  bool get canProposeResume =>
      isProvider && status == TransactionStatus.revoked && orderId != null && revokedBy != 'provider' && resumeProposedAt == null;

  factory Prestation.fromJson(Map<String, dynamic> j) => Prestation(
        id: j['id'] as String,
        reference: (j['reference'] as String?) ?? '',
        title: (j['title'] as String?) ?? '',
        status: TransactionStatus.parse(j['status']),
        role: (j['role'] as String?) ?? 'client',
        orderId: j['orderId'] as String?,
        counterpartName: j['counterpartName'] as String?,
        terms: FrozenTerms.fromJson((j['terms'] as Map<String, dynamic>?) ?? const {}),
        termsDeadline: _date(j['termsDeadline']),
        validationDeadline: _date(j['validationDeadline']),
        version: (j['version'] as num?)?.toInt() ?? 0,
        revokedBy: j['revokedBy'] as String?,
        resumeProposedAt: _date(j['resumeProposedAt']),
        dispute: j['dispute'] is Map<String, dynamic> ? Dispute.fromJson(j['dispute'] as Map<String, dynamic>) : null,
        reviews: PrestationReviews.tryParse(j['review']),
        delivery: Delivery.tryParse(j['delivery']),
        unreadMessages: (j['unreadMessages'] as num?)?.toInt() ?? 0,
        supplementaryQuotes: [
          for (final e in (j['supplementaryQuotes'] as List? ?? const [])) SupplementaryQuote.fromJson(e as Map<String, dynamic>),
        ],
      );
}

/// A line of EP-067: one accepted transition, of the order then of the prestation.
class HistoryLine {
  const HistoryLine({required this.to, required this.actor, required this.at, this.from, this.reason});
  final String? from;
  final String to;

  /// `client`, `provider`, `system` or `admin`.
  final String actor;
  final String? reason;
  final DateTime at;

  TransactionStatus get status => TransactionStatus.parse(to);

  factory HistoryLine.fromJson(Map<String, dynamic> j) => HistoryLine(
        from: j['from'] as String?,
        to: (j['to'] as String?) ?? '',
        actor: (j['actor'] as String?) ?? 'system',
        reason: j['reason'] as String?,
        at: _date(j['at']) ?? DateTime.now().toUtc(),
      );
}

/// `TypeJustificatif`.
enum EvidenceType {
  deliverable('Livrable'),
  photo('Photo'),
  document('Document'),
  link('Lien');

  const EvidenceType(this.wire);
  final String wire;

  static EvidenceType parse(Object? v) => EvidenceType.values.firstWhere((t) => t.wire == v, orElse: () => EvidenceType.document);
}

/// A line of EP-068. A file is opened through a short signed link (EP-025).
class Evidence {
  const Evidence({required this.id, required this.type, required this.author, required this.createdAt, this.fileId, this.url, this.description});
  final String id;
  final EvidenceType type;
  final String? fileId;
  final String? url;
  final String? description;
  final String author;
  final DateTime createdAt;

  factory Evidence.fromJson(Map<String, dynamic> j) => Evidence(
        id: j['id'] as String,
        type: EvidenceType.parse(j['type']),
        fileId: j['fileId'] as String?,
        url: j['url'] as String?,
        description: j['description'] as String?,
        author: (j['author'] as String?) ?? '',
        createdAt: _date(j['createdAt']) ?? DateTime.now().toUtc(),
      );
}

/// The transitions a party sends on a prestation (EP-062, EP-064, EP-069, EP-118 to EP-120).
enum PrestationAction {
  acceptTerms('conditions/accept'),
  refuseTerms('conditions/refuse'),
  start('start'),
  complete('complete'),
  validate('validate'),
  revoke('revoke'),
  proposeResume('resume-proposal');

  const PrestationAction(this.path);
  final String path;

  bool get needsReason => this == refuseTerms || this == revoke;
}

DateTime? _date(Object? v) => v is String ? DateTime.tryParse(v) : null;
