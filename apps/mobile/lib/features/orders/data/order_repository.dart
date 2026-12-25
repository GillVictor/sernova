import 'dart:math';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../../../core/files/picked_file.dart';
import '../domain/order_models.dart';
import '../domain/quote_models.dart';

/// Voie A: orders (EP-051 to EP-054, EP-116, EP-117) and prestations
/// (EP-062 to EP-069, EP-118 to EP-120).
abstract class OrderRepository {
  /// EP-065 `GET /prestations` (role: `client` or `provider`).
  Future<OrderPage> listMine({required String role, TransactionStatus? status, int limit = 20});

  /// EP-116 `GET /orders` (role: `client` or `provider`).
  Future<OrderPage> listOrders({required String role, TransactionStatus? status, int limit = 20});

  /// EP-051. [idempotencyKey] is made once per form: sending again after a
  /// network failure replays the first answer instead of ordering twice.
  Future<Order> createOrder(String offerId, OrderInput input, {required String idempotencyKey});

  Future<Order> getOrder(String id); // EP-117

  /// EP-052: returns the prestation the acceptance opened.
  Future<Prestation> acceptOrder(String id, TermsInput terms);

  Future<Order> declineOrder(String id, String reason); // EP-053

  Future<Order> cancelOrder(String id); // EP-054

  Future<Prestation> getPrestation(String id); // EP-066

  Future<List<HistoryLine>> history(String prestationId); // EP-067

  Future<List<Evidence>> evidence(String prestationId); // EP-068

  /// EP-063 with an https link.
  Future<Evidence> addLinkEvidence(String prestationId, {required String url, String? description});

  /// EP-024 (purpose Justificatif) then EP-063.
  Future<Evidence> addFileEvidence(String prestationId, {required EvidenceType type, required PickedFile file, String? description});

  /// EP-025: short signed link to read an evidence file.
  Future<String> fileLink(String fileId);

  Future<Prestation> act(String prestationId, PrestationAction action, {String? reason});

  /// EP-140: more tools or materials than agreed (D91). [idempotencyKey] is
  /// made once per form, as for [createOrder].
  Future<SupplementaryQuote> sendQuote(String prestationId,
      {required String reason, required List<QuoteLineInput> lines, required String idempotencyKey});

  /// EP-141 to EP-143. [reason] goes with a refusal only.
  Future<SupplementaryQuote> actOnQuote(String prestationId, String quoteId, QuoteAction action, {String? reason});
}

/// Random version 4 identifier for the Idempotency-Key header.
String newIdempotencyKey([Random? random]) {
  final r = random ?? Random.secure();
  final b = List<int>.generate(16, (_) => r.nextInt(256));
  b[6] = (b[6] & 0x0f) | 0x40;
  b[8] = (b[8] & 0x3f) | 0x80;
  final h = b.map((x) => x.toRadixString(16).padLeft(2, '0')).join();
  return '${h.substring(0, 8)}-${h.substring(8, 12)}-${h.substring(12, 16)}-${h.substring(16, 20)}-${h.substring(20)}';
}

class HttpOrderRepository implements OrderRepository {
  HttpOrderRepository(this._api);
  final ApiClient _api;

  static const evidencePurpose = 'Justificatif';

  Map<String, String> _query(String role, TransactionStatus? status, int limit) => {
        'role': role,
        if (status != null && status.wire.isNotEmpty) 'status': status.wire,
        'limit': '${limit.clamp(1, 100)}',
      };

  @override
  Future<OrderPage> listMine({required String role, TransactionStatus? status, int limit = 20}) async {
    final body = await _api.getJson(ApiRoutes.myPrestations, query: _query(role, status, limit));
    return OrderPage(items: parseItems(body, OrderSummary.fromPrestationJson), nextCursor: parseNextCursor(body));
  }

  @override
  Future<OrderPage> listOrders({required String role, TransactionStatus? status, int limit = 20}) async {
    final body = await _api.getJson(ApiRoutes.orders, query: _query(role, status, limit));
    return OrderPage(
      items: parseItems(body, (j) => OrderSummary.fromOrder(Order.fromJson(j))),
      nextCursor: parseNextCursor(body),
    );
  }

  @override
  Future<Order> createOrder(String offerId, OrderInput input, {required String idempotencyKey}) async {
    final body = await _api.postJson(ApiRoutes.offerOrders(offerId), body: input.toJson(), headers: {'Idempotency-Key': idempotencyKey});
    return _order(body);
  }

  @override
  Future<Order> getOrder(String id) async => _order(await _api.getJson(ApiRoutes.order(id)));

  @override
  Future<Prestation> acceptOrder(String id, TermsInput terms) async =>
      _prestation(await _api.postJson(ApiRoutes.orderAction(id, 'accept'), body: terms.toJson()));

  @override
  Future<Order> declineOrder(String id, String reason) async =>
      _order(await _api.postJson(ApiRoutes.orderAction(id, 'decline'), body: {'reason': reason.trim()}));

  @override
  Future<Order> cancelOrder(String id) async => _order(await _api.postJson(ApiRoutes.orderAction(id, 'cancel')));

  @override
  Future<Prestation> getPrestation(String id) async => _prestation(await _api.getJson(ApiRoutes.prestation(id)));

  @override
  Future<List<HistoryLine>> history(String prestationId) async {
    final body = await _api.getJson(ApiRoutes.prestationHistory(prestationId));
    return parseBody(() => [for (final e in body as List) HistoryLine.fromJson(e as Map<String, dynamic>)]);
  }

  @override
  Future<List<Evidence>> evidence(String prestationId) async {
    final body = await _api.getJson(ApiRoutes.prestationEvidence(prestationId));
    return parseBody(() => [for (final e in body as List) Evidence.fromJson(e as Map<String, dynamic>)]);
  }

  @override
  Future<Evidence> addLinkEvidence(String prestationId, {required String url, String? description}) async {
    final body = await _api.postJson(ApiRoutes.prestationEvidence(prestationId), body: {
      'type': EvidenceType.link.wire,
      'url': url.trim(),
      if (description != null && description.trim().isNotEmpty) 'description': description.trim(),
    });
    return parseBody(() => Evidence.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<Evidence> addFileEvidence(String prestationId, {required EvidenceType type, required PickedFile file, String? description}) async {
    final uploaded = await _api.postMultipart(
      ApiRoutes.files,
      FileUpload(field: 'file', filename: file.name, bytes: file.bytes, fields: const {'purpose': evidencePurpose}),
    );
    final fileId = uploaded is Map<String, dynamic> ? uploaded['fileId'] : null;
    if (fileId is! String || fileId.isEmpty) throw const ApiException(status: 201, code: 'UNKNOWN');
    final body = await _api.postJson(ApiRoutes.prestationEvidence(prestationId), body: {
      'type': type.wire,
      'fileId': fileId,
      if (description != null && description.trim().isNotEmpty) 'description': description.trim(),
    });
    return parseBody(() => Evidence.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<String> fileLink(String fileId) async {
    final body = await _api.getJson(ApiRoutes.fileLink(fileId));
    return parseBody(() => (body as Map<String, dynamic>)['url'] as String);
  }

  @override
  Future<Prestation> act(String prestationId, PrestationAction action, {String? reason}) async {
    final body = await _api.postJson(ApiRoutes.prestationAction(prestationId, action.path),
        body: action.needsReason ? {'reason': (reason ?? '').trim()} : null);
    return _prestation(body);
  }

  @override
  Future<SupplementaryQuote> sendQuote(String prestationId,
      {required String reason, required List<QuoteLineInput> lines, required String idempotencyKey}) async {
    final body = await _api.postJson(
      ApiRoutes.prestationQuotes(prestationId),
      body: {
        'reason': reason.trim(),
        'quote': [for (final l in lines) l.toJson()],
      },
      headers: {'Idempotency-Key': idempotencyKey},
    );
    return parseBody(() => SupplementaryQuote.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<SupplementaryQuote> actOnQuote(String prestationId, String quoteId, QuoteAction action, {String? reason}) async {
    final body = await _api.postJson(ApiRoutes.quoteAction(prestationId, quoteId, action.path),
        body: action == QuoteAction.refuse ? {'reason': (reason ?? '').trim()} : null);
    return parseBody(() => SupplementaryQuote.fromJson(body as Map<String, dynamic>));
  }

  Order _order(Object? body) => parseBody(() => Order.fromJson(body as Map<String, dynamic>));

  Prestation _prestation(Object? body) => parseBody(() => Prestation.fromJson(body as Map<String, dynamic>));
}
