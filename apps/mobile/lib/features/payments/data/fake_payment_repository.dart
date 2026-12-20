import '../../../core/api/api_exception.dart';
import '../../../core/format/money.dart';
import '../domain/payment_models.dart';
import 'payment_repository.dart';

/// In-memory settlement for the demo mode and the widget tests. It follows the
/// server's rules for the transitions the screens offer (the server stays the
/// reference: backend tests).
class FakePaymentRepository implements PaymentRepository {
  FakePaymentRepository({this.exemptions = 2});

  final int exemptions;
  final Map<String, List<Payment>> _byPrestation = {};
  final List<Commission> _commissions = [];
  Mandate _mandate = Mandate.none;
  int _next = 1;

  /// Adds a payment « Attendu » to a prestation, as the server does at
  /// planning (deposit) or at validation (balance).
  Payment seed(String prestationId,
      {PaymentNature nature = PaymentNature.balance, int amount = 8000, String role = 'payer', PaymentStatus status = PaymentStatus.expected}) {
    final p = Payment(
      id: 'pay${_next++}',
      prestationId: prestationId,
      prestationReference: 'SN-2026-000123',
      nature: nature,
      amount: Money(amount: amount, currency: 'XAF'),
      status: status,
      role: role,
      version: 0,
      counterpartName: role == 'payer' ? 'Atelier Nadège' : 'Jordan M.',
      payeeAccount: role == 'payer' ? const PayeeAccount(operator: MobileOperator.mtn, number: '+242061234541', masked: false) : null,
      mode: status == PaymentStatus.expected ? null : PayMode.mobileMoney,
      operator: status == PaymentStatus.expected ? null : MobileOperator.mtn,
      declaredAt: status == PaymentStatus.expected ? null : DateTime.now().toUtc(),
    );
    (_byPrestation[prestationId] ??= []).add(p);
    return p;
  }

  @override
  Future<List<Payment>> listForPrestation(String prestationId) async => List.of(_byPrestation[prestationId] ?? const []);

  (String, int, Payment) _find(String id) {
    for (final e in _byPrestation.entries) {
      final i = e.value.indexWhere((p) => p.id == id);
      if (i >= 0) return (e.key, i, e.value[i]);
    }
    throw const ApiException(status: 404, code: 'NOT_FOUND');
  }

  Payment _replace(String id, Payment Function(Payment) change) {
    final (key, i, p) = _find(id);
    final updated = change(p);
    _byPrestation[key]![i] = updated;
    return updated;
  }

  static Payment _copy(Payment p,
          {PaymentStatus? status, PayMode? mode, MobileOperator? operator, Commission? commission, bool keepOperator = true}) =>
      Payment(
        id: p.id,
        prestationId: p.prestationId,
        prestationReference: p.prestationReference,
        nature: p.nature,
        amount: p.amount,
        status: status ?? p.status,
        role: p.role,
        version: p.version + 1,
        mode: mode ?? p.mode,
        operator: keepOperator ? (operator ?? p.operator) : operator,
        counterpartName: p.counterpartName,
        payeeAccount: p.payeeAccount,
        declaredAt: p.declaredAt ?? DateTime.now().toUtc(),
        confirmedAt: p.confirmedAt,
        commission: commission ?? p.commission,
      );

  @override
  Future<Payment> declare(String paymentId, PayMode mode, {MobileOperator? operator, String? idempotencyKey}) async => _replace(paymentId, (p) {
        if (!p.isPayer) throw const ApiException(status: 403, code: 'FORBIDDEN');
        if (!p.status.isOwed) throw const ApiException(status: 409, code: 'PAYMENT_NOT_ALLOWED_STATE');
        return _copy(p, status: PaymentStatus.declared, mode: mode, operator: mode == PayMode.mobileMoney ? operator : null, keepOperator: false);
      });

  @override
  Future<Payment> confirm(String paymentId) async => _replace(paymentId, (p) {
        if (!p.isBeneficiary) throw const ApiException(status: 403, code: 'NOT_BENEFICIARY');
        if (p.status != PaymentStatus.declared) throw const ApiException(status: 409, code: 'PAYMENT_NOT_ALLOWED_STATE');
        final rank = _commissions.length + 1;
        final amount = p.amount.amount * 5 ~/ 100;
        final c = Commission(
          id: 'com$rank',
          prestationReference: p.prestationReference,
          base: p.amount,
          rate: 5,
          amount: Money(amount: amount, currency: p.amount.currency),
          status: rank <= exemptions ? CommissionStatus.exempted : CommissionStatus.due,
          rank: rank,
          createdAt: DateTime.now().toUtc(),
          dueAt: rank <= exemptions ? null : DateTime.now().toUtc(),
        );
        _commissions.insert(0, c);
        return _copy(p, status: PaymentStatus.confirmed, commission: c);
      });

  @override
  Future<Payment> notReceived(String paymentId) async => _replace(paymentId, (p) {
        if (!p.isBeneficiary) throw const ApiException(status: 403, code: 'NOT_BENEFICIARY');
        if (p.status != PaymentStatus.declared) throw const ApiException(status: 409, code: 'PAYMENT_NOT_ALLOWED_STATE');
        return _copy(p, status: PaymentStatus.contested);
      });

  @override
  Future<CommissionsOverview> commissions({CommissionStatus? status}) async {
    final due = _commissions.any((c) => c.status == CommissionStatus.due);
    return CommissionsOverview(
      exemptionsUsed: _commissions.where((c) => c.rank <= exemptions).length,
      exemptionsTotal: exemptions,
      blocked: due && _mandate.status != MandateStatus.approved,
      mandate: _mandate,
      items: [
        for (final c in _commissions)
          if (status == null || c.status == status) c
      ],
    );
  }

  @override
  Future<Mandate> mandate() async => _mandate;

  @override
  Future<Mandate> requestMandate(MobileOperator operator, String phone, {String? idempotencyKey}) async {
    if (!_mandate.status.canRequest) throw const ApiException(status: 409, code: 'MANDATE_ALREADY_ACTIVE');
    final digits = phone.replaceAll(RegExp(r'\D'), '');
    if (digits.length < 9) throw const ApiException(status: 422, code: 'VALIDATION_FAILED');
    final national = digits.substring(digits.length - 9);
    _mandate = Mandate(
      status: MandateStatus.pending,
      operator: operator,
      maskedNumber: '${national.substring(0, 2)} ••• •• ${national.substring(7)}',
      requestedAt: DateTime.now().toUtc(),
    );
    return _mandate;
  }

  /// The simulated operator approves (demo and tests).
  void approveMandate() => _mandate = Mandate(
      status: MandateStatus.approved,
      operator: _mandate.operator,
      maskedNumber: _mandate.maskedNumber,
      requestedAt: _mandate.requestedAt,
      approvedAt: DateTime.now().toUtc());
}
