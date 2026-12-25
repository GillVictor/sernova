/// Voie B (lot 6, D77): a client publishes a request for one service, the
/// eligible providers answer with a private proposal, the client selects one
/// and the prestation is born scheduled with its terms.
library;

import '../../../core/format/money.dart';
import '../../orders/domain/quote_models.dart';

/// `StatutDemande`.
enum RequestStatus {
  open('Ouverte'),
  assigned('Attribuee'),
  expired('Expiree'),
  closed('Fermee');

  const RequestStatus(this.wire);
  final String wire;

  static RequestStatus parse(Object? v) => values.firstWhere((s) => s.wire == v, orElse: () => closed);
}

/// `StatutProposition`.
enum ProposalStatus {
  active('Active'),
  selected('Retenue'),
  notSelected('NonRetenue'),
  withdrawn('Retiree');

  const ProposalStatus(this.wire);
  final String wire;

  static ProposalStatus? tryParse(Object? v) {
    for (final s in values) {
      if (s.wire == v) return s;
    }
    return null;
  }

  static ProposalStatus parse(Object? v) => tryParse(v) ?? notSelected;
}

DateTime? _date(Object? v) => v is String ? DateTime.tryParse(v)?.toUtc() : null;

/// Schema `request`. A provider never receives the client's identity.
/// LieuRealisation (D87): how the client sees the work, for information only.
enum RequestPlace {
  remote('ADistance'),
  inPerson('EnPresentiel');

  const RequestPlace(this.wire);
  final String wire;

  static RequestPlace? tryParse(Object? v) => values.where((p) => p.wire == v).firstOrNull;
}

class ServiceRequest {
  const ServiceRequest({
    required this.id,
    required this.title,
    required this.description,
    required this.categoryId,
    required this.currency,
    required this.status,
    required this.expiresAt,
    required this.createdAt,
    this.categoryName,
    this.locationId,
    this.location,
    this.place,
    this.deadline,
    this.budget,
    this.recipientCount = 0,
    this.proposalCount = 0,
    this.maxProposals = 0,
    this.role = 'client',
    this.myProposalId,
    this.myProposalStatus,
    this.prestationId,
  });

  final String id;
  final String title;
  final String description;
  final String categoryId;
  final String? categoryName;
  final String? locationId;

  /// City or district; none when the client gave no place (then every provider
  /// of the service sees it).
  final String? location;

  /// Remote or in person, for information only (D87); null when not said.
  final RequestPlace? place;
  final DateTime? deadline;
  final Money? budget;
  final String currency;
  final RequestStatus status;
  final DateTime expiresAt;
  final int recipientCount;
  final int proposalCount;
  final int maxProposals;

  /// `client` (the author), `provider` or `admin`.
  final String role;
  final String? myProposalId;
  final ProposalStatus? myProposalStatus;

  /// The prestation born from the selection (author only).
  final String? prestationId;
  final DateTime createdAt;

  /// Open and not past its date (the server expires it by a scheduled task).
  bool isOpenAt(DateTime now) => status == RequestStatus.open && now.isBefore(expiresAt);

  factory ServiceRequest.fromJson(Map<String, dynamic> j) => ServiceRequest(
        id: j['id'] as String,
        title: (j['title'] as String?) ?? '',
        description: (j['description'] as String?) ?? '',
        categoryId: (j['categoryId'] as String?) ?? '',
        categoryName: j['categoryName'] as String?,
        locationId: j['locationId'] as String?,
        location: j['location'] as String?,
        place: RequestPlace.tryParse(j['place']),
        deadline: j['deadline'] is String ? DateTime.tryParse(j['deadline'] as String) : null,
        budget: Money.tryParse(j['budget']),
        currency: (j['currency'] as String?) ?? 'XAF',
        status: RequestStatus.parse(j['status']),
        expiresAt: _date(j['expiresAt']) ?? DateTime.now().toUtc(),
        recipientCount: (j['recipientCount'] as num?)?.toInt() ?? 0,
        proposalCount: (j['proposalCount'] as num?)?.toInt() ?? 0,
        maxProposals: (j['maxProposals'] as num?)?.toInt() ?? 0,
        role: (j['role'] as String?) ?? 'client',
        myProposalId: j['myProposalId'] as String?,
        myProposalStatus: ProposalStatus.tryParse(j['myProposalStatus']),
        prestationId: j['prestationId'] as String?,
        createdAt: _date(j['createdAt']) ?? DateTime.now().toUtc(),
      );
}

/// Schema `proposal`.
class Proposal {
  const Proposal({
    required this.id,
    required this.requestId,
    required this.requestTitle,
    required this.price,
    required this.status,
    required this.createdAt,
    this.deposit,
    this.delay,
    this.startDate,
    this.conditions,
    this.reason,
    this.prestationId,
    this.quote,
  });

  final String id;
  final String requestId;
  final String requestTitle;
  final Money price;
  final Money? deposit;

  /// The tools and materials included in the price (D91), if detailed.
  final Quote? quote;
  final String? delay;
  final DateTime? startDate;
  final String? conditions;
  final ProposalStatus status;

  /// Why the client did not select it (EP-049).
  final String? reason;
  final String? prestationId;
  final DateTime createdAt;

  factory Proposal.fromJson(Map<String, dynamic> j) => Proposal(
        id: j['id'] as String,
        requestId: (j['requestId'] as String?) ?? '',
        requestTitle: (j['requestTitle'] as String?) ?? '',
        price: Money.tryParse(j['price'])!,
        deposit: Money.tryParse(j['deposit']),
        quote: Quote.tryParse(j['quote']),
        delay: j['delay'] as String?,
        startDate: _date(j['startDate']),
        conditions: j['conditions'] as String?,
        status: ProposalStatus.parse(j['status']),
        reason: j['reason'] as String?,
        prestationId: j['prestationId'] as String?,
        createdAt: _date(j['createdAt']) ?? DateTime.now().toUtc(),
      );
}

/// What the client sees of a proposer: the public card, never a contact.
class Proposer {
  const Proposer({required this.id, required this.businessName, this.level, this.rating, this.reviewCount = 0, this.city, this.district});

  final String id;
  final String businessName;
  final String? level;
  final double? rating;
  final int reviewCount;
  final String? city;
  final String? district;

  String? get place => [city, district].whereType<String>().where((s) => s.isNotEmpty).join(', ').ifEmptyNull;

  factory Proposer.fromJson(Map<String, dynamic> j) => Proposer(
        id: j['id'] as String,
        businessName: (j['businessName'] as String?) ?? '',
        level: j['level'] as String?,
        rating: (j['rating'] as num?)?.toDouble(),
        reviewCount: (j['reviewCount'] as num?)?.toInt() ?? 0,
        city: j['city'] as String?,
        district: j['quartier'] as String?,
      );
}

extension on String {
  String? get ifEmptyNull => isEmpty ? null : this;
}

/// One line of EP-048.
class ReceivedProposal {
  const ReceivedProposal({required this.proposal, this.provider});
  final Proposal proposal;
  final Proposer? provider;

  factory ReceivedProposal.fromJson(Map<String, dynamic> j) => ReceivedProposal(
        proposal: Proposal.fromJson(j['proposal'] as Map<String, dynamic>),
        provider: j['provider'] is Map<String, dynamic> ? Proposer.fromJson(j['provider'] as Map<String, dynamic>) : null,
      );
}

/// What the client publishes (EP-038).
class RequestDraft {
  const RequestDraft({
    required this.categoryId,
    required this.title,
    required this.description,
    required this.currency,
    this.locationId,
    this.place,
    this.deadline,
    this.budget,
  });

  final String categoryId;
  final String? locationId;
  final RequestPlace? place;
  final String title;
  final String description;
  final DateTime? deadline;
  final int? budget;
  final String currency;

  Map<String, dynamic> toJson() => {
        'categoryId': categoryId,
        if (locationId != null) 'locationId': locationId,
        if (place != null) 'place': place!.wire,
        'title': title.trim(),
        'description': description.trim(),
        if (deadline != null)
          'deadline':
              '${deadline!.year.toString().padLeft(4, '0')}-${deadline!.month.toString().padLeft(2, '0')}-${deadline!.day.toString().padLeft(2, '0')}',
        if (budget != null) 'budget': {'amount': budget, 'currency': currency},
        'currency': currency,
      };
}

/// What the provider proposes (EP-044, EP-045). Amounts are in the request's currency.
class ProposalInput {
  const ProposalInput({required this.price, this.deposit, this.delay, this.startDate, this.conditions, this.quote});

  final int price;

  /// Null: one payment at the validation; 0 on an update removes the deposit.
  final int? deposit;

  /// Null: no quote, or left as it is on an update; an empty list removes it.
  final List<QuoteLineInput>? quote;
  final String? delay;
  final DateTime? startDate;
  final String? conditions;

  Map<String, dynamic> toJson() => {
        'price': {'amount': price},
        if (deposit != null) 'deposit': {'amount': deposit},
        if (delay != null && delay!.trim().isNotEmpty) 'delay': delay!.trim(),
        if (startDate != null) 'startDate': startDate!.toUtc().toIso8601String(),
        if (conditions != null && conditions!.trim().isNotEmpty) 'conditions': conditions!.trim(),
        if (quote != null) 'quote': [for (final l in quote!) l.toJson()],
      };
}
