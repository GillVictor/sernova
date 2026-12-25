import '../../../core/api/api_exception.dart';
import '../../../core/files/picked_file.dart';
import '../../../core/format/money.dart';
import '../../closure/domain/closure_models.dart';
import '../domain/order_models.dart';
import '../domain/quote_models.dart';
import 'order_repository.dart';

/// In-memory voie A for the demo mode (`USE_FAKE_API=true`) and the widget
/// tests. It follows the same rules as the server for the transitions the
/// screens offer; the server stays the reference (backend tests).
class FakeOrderRepository implements OrderRepository {
  FakeOrderRepository({DateTime Function()? now, this.role = 'provider'}) : _now = now ?? DateTime.now {
    final t = _now().toUtc();
    _orders['o1'] = Order(
      id: 'o1',
      reference: 'CMD-2026-000012',
      offerId: 'off1',
      title: 'Réparation de fuite',
      status: TransactionStatus.pending,
      role: role,
      counterpartName: 'Jordan M.',
      lines: const [],
      plannedPaymentMode: PaymentMode.cash,
      expiresAt: t.add(const Duration(hours: 23, minutes: 41)),
      locationName: 'Bacongo, Brazzaville',
      details: "Fuite sous l'évier de la cuisine.",
      desiredStart: t.add(const Duration(days: 1)),
      createdAt: t,
      updatedAt: t,
    );
  }

  final DateTime Function() _now;

  /// Part the demo user plays in the sample data.
  final String role;

  final Map<String, Order> _orders = {};
  final Map<String, Prestation> _prestations = {};
  final Map<String, List<HistoryLine>> _history = {};
  final Map<String, List<Evidence>> _evidence = {};
  int _next = 100;

  /// Calls of [createOrder], for the tests.
  final List<({String offerId, OrderInput input, String key})> created = [];

  String _id(String prefix) => '$prefix${_next++}';

  @override
  Future<OrderPage> listMine({required String role, TransactionStatus? status, int limit = 20}) async => OrderPage(
        items: [
          for (final p in _prestations.values.toList().reversed)
            if (status == null || p.status == status)
              OrderSummary(
                  id: p.id, reference: p.reference, title: p.title, status: p.status, counterpartName: p.counterpartName, total: p.terms.price),
        ].take(limit).toList(),
      );

  @override
  Future<OrderPage> listOrders({required String role, TransactionStatus? status, int limit = 20}) async => OrderPage(
        items: [
          for (final o in _orders.values.toList().reversed)
            if (o.role == role && (status == null || o.status == status)) OrderSummary.fromOrder(o),
        ].take(limit).toList(),
      );

  @override
  Future<Order> createOrder(String offerId, OrderInput input, {required String idempotencyKey}) async {
    created.add((offerId: offerId, input: input, key: idempotencyKey));
    final replay = _orders['k$idempotencyKey'];
    if (replay != null) return replay;
    final t = _now().toUtc();
    final order = Order(
      id: 'k$idempotencyKey',
      reference: 'CMD-2026-${(_next++).toString().padLeft(6, '0')}',
      offerId: offerId,
      title: 'Commande',
      status: TransactionStatus.pending,
      role: 'client',
      counterpartName: 'Démo Plomberie',
      lines: [for (final e in input.quantities.entries) OrderLine(itemId: e.key, designation: e.key, quantity: e.value)],
      handover: input.handover,
      address: input.address,
      desiredStart: input.desiredStart,
      plannedPaymentMode: input.paymentMode,
      details: input.details,
      expiresAt: t.add(const Duration(hours: 48)),
      createdAt: t,
      updatedAt: t,
    );
    _orders[order.id] = order;
    return order;
  }

  @override
  Future<Order> getOrder(String id) async => _orders[id] ?? (throw const ApiException(status: 404, code: 'NOT_FOUND'));

  Order _set(Order o, TransactionStatus status, {String? reason, String? prestationId, String? address}) {
    final next = Order(
      id: o.id,
      reference: o.reference,
      offerId: o.offerId,
      title: o.title,
      status: status,
      role: o.role,
      counterpartName: o.counterpartName,
      lines: o.lines,
      linesTotal: o.linesTotal,
      handover: o.handover,
      address: address ?? o.address,
      locationName: o.locationName,
      desiredStart: o.desiredStart,
      plannedPaymentMode: o.plannedPaymentMode,
      details: o.details,
      expiresAt: o.expiresAt,
      reason: reason ?? o.reason,
      prestationId: prestationId ?? o.prestationId,
      createdAt: o.createdAt,
      updatedAt: _now().toUtc(),
    );
    _orders[o.id] = next;
    return next;
  }

  Order _pending(String id) {
    final o = _orders[id] ?? (throw const ApiException(status: 404, code: 'NOT_FOUND'));
    if (o.status != TransactionStatus.pending) throw const ApiException(status: 409, code: 'INVALID_TRANSITION');
    return o;
  }

  void _log(String objectId, String? from, String to, String actor, [String? reason]) =>
      (_history[objectId] ??= []).add(HistoryLine(from: from, to: to, actor: actor, reason: reason, at: _now().toUtc()));

  @override
  Future<Prestation> acceptOrder(String id, TermsInput terms) async {
    final o = _pending(id);
    final pid = _id('p');
    _set(o, TransactionStatus.accepted, prestationId: pid, address: '12 rue Mbochi, Bacongo');
    final p = Prestation(
      id: pid,
      reference: 'SN-2026-${_next.toString().padLeft(6, '0')}',
      title: o.title,
      status: TransactionStatus.awaitingTerms,
      role: o.role,
      orderId: o.id,
      counterpartName: o.counterpartName,
      terms: FrozenTerms(
          description: terms.description,
          price: terms.price,
          deposit: terms.deposit,
          delay: terms.delay,
          startsAt: terms.startDate,
          quote: Quote.of(terms.quote, terms.price.currency),
          commissionRate: 5),
      termsDeadline: _now().toUtc().add(const Duration(hours: 48)),
      version: 0,
    );
    _prestations[pid] = p;
    _log(pid, null, 'EnAttente', 'client');
    _log(pid, 'EnAttente', 'Acceptee', 'provider');
    _log(pid, null, 'EnAttenteDeValidation', 'provider');
    return p;
  }

  @override
  Future<Order> declineOrder(String id, String reason) async {
    if (reason.trim().isEmpty) {
      throw const ApiException(status: 422, code: 'VALIDATION_FAILED');
    }
    return _set(_pending(id), TransactionStatus.cancelled, reason: reason.trim());
  }

  @override
  Future<Order> cancelOrder(String id) async => _set(_pending(id), TransactionStatus.cancelled);

  @override
  Future<Prestation> getPrestation(String id) async => _prestations[id] ?? (throw const ApiException(status: 404, code: 'NOT_FOUND'));

  @override
  Future<List<HistoryLine>> history(String prestationId) async => List.of(_history[prestationId] ?? const []);

  @override
  Future<List<Evidence>> evidence(String prestationId) async => List.of(_evidence[prestationId] ?? const []);

  Evidence _addEvidence(String prestationId, EvidenceType type, {String? url, String? fileId, String? description}) {
    final e = Evidence(id: _id('e'), type: type, url: url, fileId: fileId, description: description, author: role, createdAt: _now().toUtc());
    (_evidence[prestationId] ??= []).add(e);
    return e;
  }

  @override
  Future<Evidence> addLinkEvidence(String prestationId, {required String url, String? description}) async =>
      _addEvidence(prestationId, EvidenceType.link, url: url, description: description);

  @override
  Future<Evidence> addFileEvidence(String prestationId, {required EvidenceType type, required PickedFile file, String? description}) async =>
      _addEvidence(prestationId, type, fileId: _id('f'), description: description ?? file.name);

  @override
  Future<String> fileLink(String fileId) async => 'about:blank';

  @override
  Future<Prestation> act(String prestationId, PrestationAction action, {String? reason}) async {
    final p = await getPrestation(prestationId);
    if (action == PrestationAction.proposeResume) {
      if (!p.canProposeResume) throw const ApiException(status: 409, code: 'RESUME_NOT_ALLOWED');
      final proposed = Prestation(
        id: p.id,
        reference: p.reference,
        title: p.title,
        status: p.status,
        role: p.role,
        orderId: p.orderId,
        counterpartName: p.counterpartName,
        terms: p.terms,
        version: p.version + 1,
        revokedBy: p.revokedBy,
        resumeProposedAt: _now().toUtc(),
      );
      _prestations[p.id] = proposed;
      return proposed;
    }
    final (from, to) = switch (action) {
      PrestationAction.acceptTerms => (TransactionStatus.awaitingTerms, TransactionStatus.scheduled),
      PrestationAction.refuseTerms => (TransactionStatus.awaitingTerms, TransactionStatus.revoked),
      PrestationAction.start => (TransactionStatus.scheduled, TransactionStatus.inProgress),
      PrestationAction.complete => (TransactionStatus.inProgress, TransactionStatus.completed),
      PrestationAction.validate => (TransactionStatus.completed, TransactionStatus.validated),
      PrestationAction.revoke => (p.status, TransactionStatus.revoked),
      PrestationAction.proposeResume => (p.status, p.status),
    };
    if (p.status != from) throw const ApiException(status: 409, code: 'INVALID_TRANSITION');
    if (action.needsReason && (reason ?? '').trim().isEmpty) throw const ApiException(status: 422, code: 'VALIDATION_FAILED');
    if (action == PrestationAction.complete && (_evidence[prestationId] ?? const []).isEmpty) {
      throw const ApiException(status: 422, code: 'EVIDENCE_REQUIRED');
    }
    final next = Prestation(
      id: p.id,
      reference: p.reference,
      title: p.title,
      status: to,
      role: p.role,
      orderId: p.orderId,
      counterpartName: p.counterpartName,
      terms: p.terms,
      termsDeadline: p.termsDeadline,
      validationDeadline: to == TransactionStatus.completed ? _now().toUtc().add(const Duration(hours: 72)) : p.validationDeadline,
      version: p.version + 1,
      revokedBy: to == TransactionStatus.revoked ? role : p.revokedBy,
      supplementaryQuotes: [
        for (final q in p.supplementaryQuotes)
          // The work is over: a quote without an answer has no object.
          q.status == QuoteStatus.pending && (to == TransactionStatus.completed || to == TransactionStatus.revoked)
              ? _answered(q, QuoteStatus.lapsed)
              : q,
      ],
    );
    _prestations[p.id] = next;
    _log(p.id, from.wire, to.wire, role, reason);
    return next;
  }

  SupplementaryQuote _answered(SupplementaryQuote q, QuoteStatus status, {String? reason}) => SupplementaryQuote(
      id: q.id, reason: q.reason, quote: q.quote, status: status, refusalReason: reason, createdAt: q.createdAt);

  void _setQuotes(Prestation p, List<SupplementaryQuote> quotes) => _prestations[p.id] = Prestation(
        id: p.id,
        reference: p.reference,
        title: p.title,
        status: p.status,
        role: p.role,
        orderId: p.orderId,
        counterpartName: p.counterpartName,
        terms: p.terms,
        termsDeadline: p.termsDeadline,
        validationDeadline: p.validationDeadline,
        version: p.version + 1,
        supplementaryQuotes: quotes,
      );

  @override
  Future<SupplementaryQuote> sendQuote(String prestationId,
      {required String reason, required List<QuoteLineInput> lines, required String idempotencyKey}) async {
    final p = await getPrestation(prestationId);
    if (p.supplementaryQuotes.any((q) => q.status == QuoteStatus.pending)) throw const ApiException(status: 409, code: 'QUOTE_PENDING');
    if (!p.canSendQuote) throw const ApiException(status: 409, code: 'INVALID_TRANSITION');
    return seedQuote(p.id, reason: reason.trim(), lines: lines);
  }

  @override
  Future<SupplementaryQuote> actOnQuote(String prestationId, String quoteId, QuoteAction action, {String? reason}) async {
    final p = await getPrestation(prestationId);
    final q = p.supplementaryQuotes.firstWhere((q) => q.id == quoteId, orElse: () => throw const ApiException(status: 404, code: 'NOT_FOUND'));
    if (q.status != QuoteStatus.pending) throw const ApiException(status: 409, code: 'QUOTE_NOT_PENDING');
    final next = _answered(q, action.result, reason: reason);
    _setQuotes(p, [for (final x in p.supplementaryQuotes) x.id == quoteId ? next : x]);
    return next;
  }

  /// A supplementary quote waiting for the client (tests).
  SupplementaryQuote seedQuote(String prestationId, {required String reason, required List<QuoteLineInput> lines}) {
    final p = _prestations[prestationId]!;
    final q = SupplementaryQuote(
      id: _id('d'),
      reason: reason,
      quote: Quote.of(lines, p.terms.price.currency)!,
      status: QuoteStatus.pending,
      createdAt: _now().toUtc(),
    );
    _setQuotes(p, [...p.supplementaryQuotes, q]);
    return q;
  }

  /// A prestation as the client sees it after the provider's answer (tests).
  Prestation seedPrestation(
      {TransactionStatus status = TransactionStatus.awaitingTerms,
      String role = 'client',
      Money? deposit,
      Quote? quote,
      String? orderId,
      String? revokedBy,
      DateTime? validationDeadline,
      Dispute? dispute,
      PrestationReviews? reviews}) {
    final id = _id('p');
    final p = Prestation(
      id: id,
      reference: 'SN-2026-000042',
      title: 'Réparation de fuite',
      status: status,
      role: role,
      counterpartName: role == 'client' ? 'Démo Plomberie' : 'Jordan M.',
      terms: FrozenTerms(
          description: 'Remplacement du joint et du siphon.',
          price: const Money(amount: 15000, currency: 'XAF'),
          deposit: deposit,
          quote: quote,
          delay: '2 h',
          startsAt: _now().toUtc().add(const Duration(days: 1))),
      termsDeadline: _now().toUtc().add(const Duration(hours: 48)),
      version: 1,
      orderId: orderId,
      revokedBy: revokedBy,
      validationDeadline: validationDeadline,
      dispute: dispute,
      reviews: reviews,
    );
    _prestations[id] = p;
    _log(id, null, status.wire, 'provider');
    return p;
  }
}
