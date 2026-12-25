import '../../../core/domain/country.dart';
import '../../../core/format/money.dart';

/// `StatutPaiement` (D53): the client pays the beneficiary directly; the
/// platform only records the declaration and the confirmation.
enum PaymentStatus {
  expected('Attendu'),
  declared('Declare'),
  confirmed('Confirme'),
  contested('Conteste'),
  unknown('');

  const PaymentStatus(this.wire);
  final String wire;

  static PaymentStatus parse(Object? v) => PaymentStatus.values.firstWhere((s) => s.wire == v && s != unknown, orElse: () => PaymentStatus.unknown);

  /// The client still owes it (declare, or declare again).
  bool get isOwed => this == expected || this == contested;
}

/// `NaturePaiement`.
enum PaymentNature {
  deposit('Acompte'),
  balance('Solde'),
  deliveryFee('FraisLivraison'),

  /// An accepted supplementary quote (D91).
  supplement('Complement');

  const PaymentNature(this.wire);
  final String wire;

  static PaymentNature parse(Object? v) => PaymentNature.values.firstWhere((n) => n.wire == v, orElse: () => PaymentNature.balance);
}

/// `ModePaiement`.
enum PayMode {
  cash('Especes'),
  mobileMoney('MobileMoney');

  const PayMode(this.wire);
  final String wire;

  static PayMode? parse(Object? v) {
    for (final m in PayMode.values) {
      if (m.wire == v) return m;
    }
    return null;
  }
}

/// `OperateurMobileMoney`.
enum MobileOperator {
  mtn('MTN'),
  airtel('Airtel'),
  orange('Orange');

  const MobileOperator(this.wire);
  final String wire;

  /// The operators of a country (D92).
  static List<MobileOperator> of(String countryCode) => [
        for (final wire in Country.of(countryCode).operators) MobileOperator.values.firstWhere((o) => o.wire == wire),
      ];

  static MobileOperator? parse(Object? v) {
    for (final o in MobileOperator.values) {
      if (o.wire == v) return o;
    }
    return null;
  }
}

/// Where the client sends Mobile Money: the whole number only while the
/// payment is owed, masked otherwise.
class PayeeAccount {
  const PayeeAccount({required this.operator, required this.number, required this.masked});
  final MobileOperator operator;
  final String number;
  final bool masked;

  static PayeeAccount? tryParse(Object? j) {
    if (j is! Map<String, dynamic>) return null;
    final op = MobileOperator.parse(j['operator']);
    final number = j['number'];
    if (op == null || number is! String) return null;
    return PayeeAccount(operator: op, number: number, masked: j['masked'] == true);
  }
}

/// `StatutCommission` (D54).
enum CommissionStatus {
  exempted('Exoneree'),
  due('Due'),
  settled('Reglee'),
  unknown('');

  const CommissionStatus(this.wire);
  final String wire;

  static CommissionStatus parse(Object? v) =>
      CommissionStatus.values.firstWhere((s) => s.wire == v && s != unknown, orElse: () => CommissionStatus.unknown);
}

/// The last debit attempt of a commission.
class CollectionInfo {
  const CollectionInfo({required this.attempt, required this.status, required this.at, this.cause});
  final int attempt;

  /// `Initie`, `Reussi` or `Echoue`.
  final String status;
  final String? cause;
  final DateTime at;

  static CollectionInfo? tryParse(Object? j) {
    if (j is! Map<String, dynamic>) return null;
    return CollectionInfo(
      attempt: (j['attempt'] as num?)?.toInt() ?? 1,
      status: (j['status'] as String?) ?? '',
      cause: j['cause'] as String?,
      at: _date(j['at']) ?? DateTime.now().toUtc(),
    );
  }
}

/// Schema `commission` (EP-059): the beneficiary's part, the rate, the result.
class Commission {
  const Commission({
    required this.id,
    required this.prestationReference,
    required this.base,
    required this.rate,
    required this.amount,
    required this.status,
    required this.rank,
    required this.createdAt,
    this.dueAt,
    this.settledAt,
    this.lastCollection,
  });

  final String id;
  final String prestationReference;
  final Money base;
  final num rate;
  final Money amount;
  final CommissionStatus status;

  /// 1 for the beneficiary's first confirmed operation, 2 for the second...
  final int rank;
  final DateTime createdAt;
  final DateTime? dueAt;
  final DateTime? settledAt;
  final CollectionInfo? lastCollection;

  /// What remains to pay: nothing when exempted.
  Money get payable => status == CommissionStatus.exempted ? Money(amount: 0, currency: amount.currency) : amount;

  static Commission? tryParse(Object? j) => j is Map<String, dynamic> ? Commission.fromJson(j) : null;

  factory Commission.fromJson(Map<String, dynamic> j) {
    final base = Money.tryParse(j['base']) ?? const Money(amount: 0, currency: 'XAF');
    return Commission(
      id: (j['id'] as String?) ?? '',
      prestationReference: (j['prestationReference'] as String?) ?? '',
      base: base,
      rate: (j['rate'] as num?) ?? 0,
      amount: Money.tryParse(j['amount']) ?? Money(amount: 0, currency: base.currency),
      status: CommissionStatus.parse(j['status']),
      rank: (j['rank'] as num?)?.toInt() ?? 1,
      createdAt: _date(j['createdAt']) ?? DateTime.now().toUtc(),
      dueAt: _date(j['dueAt']),
      settledAt: _date(j['settledAt']),
      lastCollection: CollectionInfo.tryParse(j['lastCollection']),
    );
  }
}

/// Schema `payment` (EP-055 to EP-057, EP-121).
class Payment {
  const Payment({
    required this.id,
    required this.prestationId,
    required this.prestationReference,
    required this.nature,
    required this.amount,
    required this.status,
    required this.role,
    required this.version,
    this.mode,
    this.operator,
    this.counterpartName,
    this.payeeAccount,
    this.declaredAt,
    this.confirmedAt,
    this.notReceivedAt,
    this.commission,
  });

  final String id;
  final String prestationId;
  final String prestationReference;
  final PaymentNature nature;
  final Money amount;
  final PaymentStatus status;

  /// `payer`, `beneficiary` or `admin`.
  final String role;
  final PayMode? mode;
  final MobileOperator? operator;
  final String? counterpartName;
  final PayeeAccount? payeeAccount;
  final DateTime? declaredAt;
  final DateTime? confirmedAt;
  final DateTime? notReceivedAt;

  /// For the beneficiary only, once confirmed.
  final Commission? commission;
  final int version;

  bool get isPayer => role == 'payer';
  bool get isBeneficiary => role == 'beneficiary';

  /// Something for the reader to do now.
  bool get needsMe => (isPayer && status.isOwed) || (isBeneficiary && status == PaymentStatus.declared);

  factory Payment.fromJson(Map<String, dynamic> j) => Payment(
        id: j['id'] as String,
        prestationId: (j['prestationId'] as String?) ?? '',
        prestationReference: (j['prestationReference'] as String?) ?? '',
        nature: PaymentNature.parse(j['nature']),
        amount: Money.tryParse(j['amount']) ?? const Money(amount: 0, currency: 'XAF'),
        status: PaymentStatus.parse(j['status']),
        role: (j['role'] as String?) ?? 'payer',
        mode: PayMode.parse(j['mode']),
        operator: MobileOperator.parse(j['operator']),
        counterpartName: j['counterpartName'] as String?,
        payeeAccount: PayeeAccount.tryParse(j['payeeAccount']),
        declaredAt: _date(j['declaredAt']),
        confirmedAt: _date(j['confirmedAt']),
        notReceivedAt: _date(j['notReceivedAt']),
        commission: Commission.tryParse(j['commission']),
        version: (j['version'] as num?)?.toInt() ?? 0,
      );
}

/// `StatutMandat` (D54). `none` = never asked.
enum MandateStatus {
  none('NonDemande'),
  pending('EnAttenteApprobation'),
  approved('Approuve'),
  refused('Refuse'),
  revoked('Revoque'),
  expired('Expire');

  const MandateStatus(this.wire);
  final String wire;

  static MandateStatus parse(Object? v) => MandateStatus.values.firstWhere((s) => s.wire == v, orElse: () => MandateStatus.none);

  /// A new mandate can be asked for.
  bool get canRequest => this == none || this == refused || this == revoked || this == expired;
}

/// Schema `mandate` (EP-060, EP-122): the number is masked.
class Mandate {
  const Mandate({required this.status, this.operator, this.maskedNumber, this.requestedAt, this.approvedAt});
  final MandateStatus status;
  final MobileOperator? operator;
  final String? maskedNumber;
  final DateTime? requestedAt;
  final DateTime? approvedAt;

  static const none = Mandate(status: MandateStatus.none);

  factory Mandate.fromJson(Map<String, dynamic> j) => Mandate(
        status: MandateStatus.parse(j['status']),
        operator: MobileOperator.parse(j['operator']),
        maskedNumber: j['maskedNumber'] as String?,
        requestedAt: _date(j['requestedAt']),
        approvedAt: _date(j['approvedAt']),
      );
}

/// EP-059 (mockup D23): exemptions, mandate, blocking and the commissions.
class CommissionsOverview {
  const CommissionsOverview({
    required this.exemptionsUsed,
    required this.exemptionsTotal,
    required this.blocked,
    required this.mandate,
    required this.items,
    this.nextCursor,
  });

  final int exemptionsUsed;
  final int exemptionsTotal;
  final bool blocked;
  final Mandate mandate;
  final List<Commission> items;
  final String? nextCursor;

  Money get totalDue {
    final due = items.where((c) => c.status == CommissionStatus.due).toList();
    if (due.isEmpty) return const Money(amount: 0, currency: 'XAF');
    return Money(amount: due.fold(0, (s, c) => s + c.amount.amount), currency: due.first.amount.currency);
  }

  factory CommissionsOverview.fromJson(Map<String, dynamic> j) => CommissionsOverview(
        exemptionsUsed: (j['exemptionsUsed'] as num?)?.toInt() ?? 0,
        exemptionsTotal: (j['exemptionsTotal'] as num?)?.toInt() ?? 2,
        blocked: j['blocked'] == true,
        mandate: j['mandate'] is Map<String, dynamic> ? Mandate.fromJson(j['mandate'] as Map<String, dynamic>) : Mandate.none,
        items: [
          for (final e in (j['items'] as List?) ?? const [])
            if (e is Map<String, dynamic>) Commission.fromJson(e),
        ],
        nextCursor: j['nextCursor'] as String?,
      );
}

DateTime? _date(Object? v) => v is String ? DateTime.tryParse(v) : null;
