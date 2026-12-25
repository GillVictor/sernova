import '../../../core/format/money.dart';

/// One tool or material of a quote (D91), as the provider types it (schema
/// `quoteLineInput`). The currency is that of the terms.
class QuoteLineInput {
  const QuoteLineInput({required this.designation, required this.quantity, required this.unitPrice});
  final String designation;
  final int quantity;
  final int unitPrice;

  static const maxLines = 30;
  static const maxQuantity = 999;
  static const maxUnitPrice = 1000000000;

  int get total => quantity * unitPrice;

  Map<String, dynamic> toJson() => {
        'designation': designation.trim(),
        'quantity': quantity,
        'unitPrice': {'amount': unitPrice},
      };
}

/// Schema `quoteLine`.
class QuoteLine {
  const QuoteLine({required this.designation, required this.quantity, required this.unitPrice, required this.total});
  final String designation;
  final int quantity;
  final Money unitPrice;
  final Money total;

  factory QuoteLine.fromJson(Map<String, dynamic> j) => QuoteLine(
        designation: j['designation'] as String,
        quantity: (j['quantity'] as num).toInt(),
        unitPrice: Money.tryParse(j['unitPrice'])!,
        total: Money.tryParse(j['total'])!,
      );
}

/// Schema `quote`: the tools and materials included in the agreed price; the
/// deposit never exceeds [total].
class Quote {
  const Quote({required this.lines, required this.total});
  final List<QuoteLine> lines;
  final Money total;

  static Quote? tryParse(Object? j) => j is Map<String, dynamic> ? Quote(lines: _lines(j['lines']), total: Money.tryParse(j['total'])!) : null;

  /// What the provider typed, as the server would return it (demo mode); null
  /// for an empty list.
  static Quote? of(List<QuoteLineInput>? input, String currency) {
    if (input == null || input.isEmpty) return null;
    Money money(int amount) => Money(amount: amount, currency: currency);
    return Quote(
      lines: [
        for (final l in input)
          QuoteLine(designation: l.designation.trim(), quantity: l.quantity, unitPrice: money(l.unitPrice), total: money(l.total)),
      ],
      total: money(input.fold(0, (sum, l) => sum + l.total)),
    );
  }
}

List<QuoteLine> _lines(Object? v) => [for (final e in v as List) QuoteLine.fromJson(e as Map<String, dynamic>)];

/// `StatutDevis`: only [pending] can still change.
enum QuoteStatus {
  pending('EnAttente'),
  accepted('Accepte'),
  refused('Refuse'),
  withdrawn('Retire'),
  lapsed('Caduc');

  const QuoteStatus(this.wire);
  final String wire;

  static QuoteStatus parse(Object? v) => values.firstWhere((s) => s.wire == v, orElse: () => lapsed);
}

/// Schema `supplementaryQuote`: articles needed once the prestation is agreed.
/// Accepted by the client, its total is owed on top of the agreed price.
class SupplementaryQuote {
  const SupplementaryQuote({
    required this.id,
    required this.reason,
    required this.quote,
    required this.status,
    required this.createdAt,
    this.refusalReason,
  });

  final String id;
  final String reason;
  final Quote quote;
  final QuoteStatus status;
  final String? refusalReason;
  final DateTime createdAt;

  factory SupplementaryQuote.fromJson(Map<String, dynamic> j) => SupplementaryQuote(
        id: j['id'] as String,
        reason: (j['reason'] as String?) ?? '',
        quote: Quote.tryParse(j)!,
        status: QuoteStatus.parse(j['status']),
        refusalReason: j['refusalReason'] as String?,
        createdAt: DateTime.tryParse((j['createdAt'] as String?) ?? '') ?? DateTime.now().toUtc(),
      );
}

/// The answers to a supplementary quote (EP-141 to EP-143).
enum QuoteAction {
  accept('accept', QuoteStatus.accepted),
  refuse('refuse', QuoteStatus.refused),
  withdraw('withdraw', QuoteStatus.withdrawn);

  const QuoteAction(this.path, this.result);
  final String path;
  final QuoteStatus result;
}
