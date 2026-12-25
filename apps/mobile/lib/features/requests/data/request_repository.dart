import '../../../core/api/api_client.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../../../core/domain/count.dart';
import '../../../core/format/money.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../../orders/domain/quote_models.dart';
import '../domain/request_models.dart';
import 'request_feed_repository.dart';

/// Voie B (lot 6, EP-038 to EP-050). The selection answers with the prestation
/// born from it: only its id is kept, the prestation page loads it (EP-066).
abstract class RequestRepository implements RequestFeedRepository {
  /// EP-038. Returns the request id and the number of providers told.
  Future<({String id, int recipientCount})> publish(RequestDraft draft, {String? idempotencyKey});

  Future<List<ServiceRequest>> myRequests(); // EP-039

  Future<ServiceRequest> getRequest(String id); // EP-040

  Future<ServiceRequest> extend(String id, int hours); // EP-041

  Future<ServiceRequest> close(String id); // EP-042

  /// EP-048, `price` (default) or `rating`.
  Future<List<ReceivedProposal>> received(String requestId, {String sort = 'price'});

  Future<Proposal> reject(String proposalId, {String? reason}); // EP-049

  /// EP-050: returns the id of the prestation born scheduled.
  Future<String> select(String proposalId, {String? idempotencyKey});

  Future<List<ServiceRequest>> feed(); // EP-043

  Future<Proposal> propose(String requestId, ProposalInput input, {String? idempotencyKey}); // EP-044

  Future<Proposal> updateProposal(String proposalId, ProposalInput input); // EP-045

  Future<Proposal> withdraw(String proposalId); // EP-046

  Future<List<Proposal>> myProposals(); // EP-047
}

class HttpRequestRepository extends HttpRequestFeedRepository implements RequestRepository {
  HttpRequestRepository(this._api) : super(_api);
  final ApiClient _api;

  ServiceRequest _request(Object? body) => parseBody(() => ServiceRequest.fromJson(body as Map<String, dynamic>));
  Proposal _proposal(Object? body) => parseBody(() => Proposal.fromJson(body as Map<String, dynamic>));

  @override
  Future<({String id, int recipientCount})> publish(RequestDraft draft, {String? idempotencyKey}) async {
    final body = await _api.postJson(ApiRoutes.requests, body: draft.toJson(), headers: {'Idempotency-Key': idempotencyKey ?? newIdempotencyKey()});
    return parseBody(() {
      final m = body as Map<String, dynamic>;
      return (id: m['requestId'] as String, recipientCount: (m['recipientCount'] as num).toInt());
    });
  }

  @override
  Future<List<ServiceRequest>> myRequests() async =>
      parseItems(await _api.getJson(ApiRoutes.myRequests, query: const {'limit': '50'}), ServiceRequest.fromJson);

  @override
  Future<ServiceRequest> getRequest(String id) async => _request(await _api.getJson(ApiRoutes.request(id)));

  @override
  Future<ServiceRequest> extend(String id, int hours) async =>
      _request(await _api.postJson(ApiRoutes.requestAction(id, 'extend'), body: {'hours': hours}));

  @override
  Future<ServiceRequest> close(String id) async => _request(await _api.postJson(ApiRoutes.requestAction(id, 'close')));

  @override
  Future<List<ReceivedProposal>> received(String requestId, {String sort = 'price'}) async =>
      parseItems(await _api.getJson(ApiRoutes.requestProposals(requestId), query: {'sort': sort, 'limit': '50'}), ReceivedProposal.fromJson);

  @override
  Future<Proposal> reject(String proposalId, {String? reason}) async => _proposal(await _api
      .postJson(ApiRoutes.proposalAction(proposalId, 'reject'), body: {if (reason != null && reason.trim().isNotEmpty) 'reason': reason.trim()}));

  @override
  Future<String> select(String proposalId, {String? idempotencyKey}) async {
    final body =
        await _api.postJson(ApiRoutes.proposalAction(proposalId, 'select'), headers: {'Idempotency-Key': idempotencyKey ?? newIdempotencyKey()});
    return parseBody(() => (body as Map<String, dynamic>)['id'] as String);
  }

  @override
  Future<List<ServiceRequest>> feed() async => parseItems(
      await _api.getJson(ApiRoutes.requestFeed, query: const {'limit': '50'}), (m) => ServiceRequest.fromJson(m['request'] as Map<String, dynamic>));

  @override
  Future<Proposal> propose(String requestId, ProposalInput input, {String? idempotencyKey}) async => _proposal(await _api
      .postJson(ApiRoutes.requestProposals(requestId), body: input.toJson(), headers: {'Idempotency-Key': idempotencyKey ?? newIdempotencyKey()}));

  @override
  Future<Proposal> updateProposal(String proposalId, ProposalInput input) async =>
      _proposal(await _api.patchJson(ApiRoutes.proposal(proposalId), body: input.toJson()));

  @override
  Future<Proposal> withdraw(String proposalId) async => _proposal(await _api.postJson(ApiRoutes.proposalAction(proposalId, 'withdraw')));

  @override
  Future<List<Proposal>> myProposals() async =>
      parseItems(await _api.getJson(ApiRoutes.myProposals, query: const {'limit': '50'}), Proposal.fromJson);
}

/// In-memory voie B for the demo build and the tests: one client, one
/// provider, the rules of the server that the screens show.
class FakeRequestRepository implements RequestRepository {
  FakeRequestRepository({DateTime Function()? now}) : _now = now ?? DateTime.now;

  final DateTime Function() _now;
  final List<ServiceRequest> requests = [];
  final Map<String, List<ReceivedProposal>> proposals = {};
  final List<String> calls = [];
  int _n = 0;

  /// Requests of other clients that the provider sees in the feed.
  final List<ServiceRequest> feedItems = [];

  ServiceRequest _copy(ServiceRequest r,
          {RequestStatus? status,
          int? proposalCount,
          String? prestationId,
          DateTime? expiresAt,
          String? myProposalId,
          ProposalStatus? myProposalStatus}) =>
      ServiceRequest(
        id: r.id,
        title: r.title,
        description: r.description,
        categoryId: r.categoryId,
        categoryName: r.categoryName,
        currency: r.currency,
        status: status ?? r.status,
        expiresAt: expiresAt ?? r.expiresAt,
        createdAt: r.createdAt,
        locationId: r.locationId,
        location: r.location,
        deadline: r.deadline,
        budget: r.budget,
        recipientCount: r.recipientCount,
        proposalCount: proposalCount ?? r.proposalCount,
        maxProposals: r.maxProposals,
        role: r.role,
        myProposalId: myProposalId ?? r.myProposalId,
        myProposalStatus: myProposalStatus ?? r.myProposalStatus,
        prestationId: prestationId ?? r.prestationId,
      );

  Proposal _with(Proposal p, ProposalStatus status, {String? reason, String? prestationId, ProposalInput? input}) => Proposal(
        id: p.id,
        requestId: p.requestId,
        requestTitle: p.requestTitle,
        price: input == null ? p.price : Money(amount: input.price, currency: p.price.currency),
        deposit: input == null
            ? p.deposit
            : (input.deposit == null || input.deposit == 0 ? null : Money(amount: input.deposit!, currency: p.price.currency)),
        quote: input?.quote == null ? p.quote : Quote.of(input!.quote, p.price.currency),
        delay: input?.delay ?? p.delay,
        startDate: input?.startDate ?? p.startDate,
        conditions: input?.conditions ?? p.conditions,
        status: status,
        reason: reason ?? p.reason,
        prestationId: prestationId ?? p.prestationId,
        createdAt: p.createdAt,
      );

  void _replace(List<ServiceRequest> list, ServiceRequest r) => list[list.indexWhere((x) => x.id == r.id)] = r;

  ServiceRequest _find(String id) => requests.firstWhere((r) => r.id == id, orElse: () => feedItems.firstWhere((r) => r.id == id));

  @override
  Future<({String id, int recipientCount})> publish(RequestDraft draft, {String? idempotencyKey}) async {
    calls.add('publish:${draft.title}');
    final now = _now().toUtc();
    final r = ServiceRequest(
      id: 'q${++_n}',
      title: draft.title.trim(),
      description: draft.description.trim(),
      categoryId: draft.categoryId,
      currency: draft.currency,
      status: RequestStatus.open,
      expiresAt: now.add(const Duration(hours: 72)),
      createdAt: now,
      locationId: draft.locationId,
      place: draft.place,
      deadline: draft.deadline,
      budget: draft.budget == null ? null : Money(amount: draft.budget!, currency: draft.currency),
      recipientCount: 3,
      maxProposals: 10,
    );
    requests.insert(0, r);
    proposals[r.id] = [];
    return (id: r.id, recipientCount: 3);
  }

  @override
  Future<List<ServiceRequest>> myRequests() async => List.of(requests);

  @override
  Future<ServiceRequest> getRequest(String id) async => _find(id);

  @override
  Future<ServiceRequest> extend(String id, int hours) async {
    calls.add('extend:$id:$hours');
    final r = _copy(_find(id), expiresAt: _find(id).expiresAt.add(Duration(hours: hours)));
    _replace(requests, r);
    return r;
  }

  @override
  Future<ServiceRequest> close(String id) async {
    calls.add('close:$id');
    final r = _copy(_find(id), status: RequestStatus.closed, proposalCount: 0);
    _replace(requests, r);
    return r;
  }

  @override
  Future<List<ReceivedProposal>> received(String requestId, {String sort = 'price'}) async {
    final list = List.of(proposals[requestId] ?? const <ReceivedProposal>[]);
    list.sort((a, b) =>
        sort == 'rating' ? (b.provider?.rating ?? 0).compareTo(a.provider?.rating ?? 0) : a.proposal.price.amount.compareTo(b.proposal.price.amount));
    return list;
  }

  ({String requestId, int index}) _locate(String proposalId) {
    for (final e in proposals.entries) {
      final i = e.value.indexWhere((p) => p.proposal.id == proposalId);
      if (i >= 0) return (requestId: e.key, index: i);
    }
    throw StateError('unknown proposal');
  }

  @override
  Future<Proposal> reject(String proposalId, {String? reason}) async {
    calls.add('reject:$proposalId');
    final at = _locate(proposalId);
    final line = proposals[at.requestId]![at.index];
    final next = _with(line.proposal, ProposalStatus.notSelected, reason: reason);
    proposals[at.requestId]![at.index] = ReceivedProposal(proposal: next, provider: line.provider);
    return next;
  }

  @override
  Future<String> select(String proposalId, {String? idempotencyKey}) async {
    calls.add('select:$proposalId');
    final at = _locate(proposalId);
    final list = proposals[at.requestId]!;
    const prestationId = 'prestation-b';
    for (var i = 0; i < list.length; i++) {
      final p = list[i].proposal;
      final status = i == at.index ? ProposalStatus.selected : (p.status == ProposalStatus.active ? ProposalStatus.notSelected : p.status);
      list[i] = ReceivedProposal(proposal: _with(p, status, prestationId: i == at.index ? prestationId : null), provider: list[i].provider);
    }
    _replace(requests, _copy(_find(at.requestId), status: RequestStatus.assigned, prestationId: prestationId, proposalCount: 0));
    return prestationId;
  }

  @override
  Future<Count> countOpenRequests() async => Count(feedItems.length);

  @override
  Future<List<ServiceRequest>> feed() async => List.of(feedItems);

  final List<Proposal> mine = [];

  @override
  Future<Proposal> propose(String requestId, ProposalInput input, {String? idempotencyKey}) async {
    calls.add('propose:$requestId:${input.price}');
    final r = _find(requestId);
    final p = Proposal(
      id: 'p${++_n}',
      requestId: requestId,
      requestTitle: r.title,
      price: Money(amount: input.price, currency: r.currency),
      deposit: input.deposit == null ? null : Money(amount: input.deposit!, currency: r.currency),
      quote: Quote.of(input.quote, r.currency),
      delay: input.delay,
      startDate: input.startDate,
      conditions: input.conditions,
      status: ProposalStatus.active,
      createdAt: _now().toUtc(),
    );
    mine.insert(0, p);
    _replace(feedItems, _copy(r, proposalCount: r.proposalCount + 1, myProposalId: p.id, myProposalStatus: ProposalStatus.active));
    return p;
  }

  @override
  Future<Proposal> updateProposal(String proposalId, ProposalInput input) async {
    calls.add('update:$proposalId:${input.price}');
    final i = mine.indexWhere((p) => p.id == proposalId);
    return mine[i] = _with(mine[i], mine[i].status, input: input);
  }

  @override
  Future<Proposal> withdraw(String proposalId) async {
    calls.add('withdraw:$proposalId');
    final i = mine.indexWhere((p) => p.id == proposalId);
    final next = mine[i] = _with(mine[i], ProposalStatus.withdrawn);
    final r = _find(next.requestId);
    _replace(feedItems, _copy(r, proposalCount: r.proposalCount - 1, myProposalStatus: ProposalStatus.withdrawn));
    return next;
  }

  @override
  Future<List<Proposal>> myProposals() async => List.of(mine);
}
