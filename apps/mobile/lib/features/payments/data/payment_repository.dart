import '../../../core/api/api_client.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../domain/payment_models.dart';

/// Direct settlement and commission (D53, D54): EP-055 to EP-057, EP-059,
/// EP-060, EP-121, EP-122.
abstract class PaymentRepository {
  Future<List<Payment>> listForPrestation(String prestationId); // EP-055

  /// EP-056: the client says how they paid (operator for Mobile Money only).
  /// The same [idempotencyKey] sent again replays the first answer.
  Future<Payment> declare(String paymentId, PayMode mode, {MobileOperator? operator, String? idempotencyKey});

  Future<Payment> confirm(String paymentId); // EP-057

  Future<Payment> notReceived(String paymentId); // EP-121

  Future<CommissionsOverview> commissions({CommissionStatus? status}); // EP-059

  Future<Mandate> mandate(); // EP-122

  /// EP-060: the operator (simulated in V1) approves later.
  Future<Mandate> requestMandate(MobileOperator operator, String phone, {String? idempotencyKey});
}

class HttpPaymentRepository implements PaymentRepository {
  HttpPaymentRepository(this._api);
  final ApiClient _api;

  @override
  Future<List<Payment>> listForPrestation(String prestationId) async {
    final body = await _api.getJson(ApiRoutes.prestationPayments(prestationId));
    return parseBody(() => [for (final e in body as List) Payment.fromJson(e as Map<String, dynamic>)]);
  }

  @override
  Future<Payment> declare(String paymentId, PayMode mode, {MobileOperator? operator, String? idempotencyKey}) async =>
      _payment(await _api.postJson(
        ApiRoutes.paymentAction(paymentId, 'declare'),
        body: {'mode': mode.wire, if (mode == PayMode.mobileMoney && operator != null) 'operator': operator.wire},
        headers: {'Idempotency-Key': idempotencyKey ?? newIdempotencyKey()},
      ));

  @override
  Future<Payment> confirm(String paymentId) async => _payment(await _api.postJson(ApiRoutes.paymentAction(paymentId, 'confirm')));

  @override
  Future<Payment> notReceived(String paymentId) async =>
      _payment(await _api.postJson(ApiRoutes.paymentAction(paymentId, 'not-received')));

  @override
  Future<CommissionsOverview> commissions({CommissionStatus? status}) async {
    final body = await _api.getJson(ApiRoutes.myCommissions, query: {
      if (status != null && status != CommissionStatus.unknown) 'status': status.wire,
      'limit': '50',
    });
    return parseBody(() => CommissionsOverview.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<Mandate> mandate() async {
    final body = await _api.getJson(ApiRoutes.myMandate);
    return parseBody(() => Mandate.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<Mandate> requestMandate(MobileOperator operator, String phone, {String? idempotencyKey}) async {
    final body = await _api.postJson(ApiRoutes.myMandate,
        body: {'operator': operator.wire, 'phone': phone.trim()}, headers: {'Idempotency-Key': idempotencyKey ?? newIdempotencyKey()});
    return parseBody(() => Mandate.fromJson(body as Map<String, dynamic>));
  }

  Payment _payment(Object? body) => parseBody(() => Payment.fromJson(body as Map<String, dynamic>));
}
