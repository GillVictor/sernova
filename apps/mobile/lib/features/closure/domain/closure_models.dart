/// Closing of a prestation (lot 5, D76): disputes (EP-070 to EP-072) and cross
/// reviews (EP-073), as the prestation view carries them.
library;

/// `MotifLitige` (mockup D27).
enum DisputeReason {
  nonConforme('NonConforme'),
  incomplet('Incomplet'),
  retard('Retard'),
  autre('Autre');

  const DisputeReason(this.wire);
  final String wire;

  static DisputeReason parse(Object? v) => values.firstWhere((r) => r.wire == v, orElse: () => autre);
}

/// `StatutLitige`.
enum DisputeStatus {
  open('Ouvert'),
  inProgress('EnTraitement'),
  resolved('Resolu');

  const DisputeStatus(this.wire);
  final String wire;

  static DisputeStatus parse(Object? v) => values.firstWhere((s) => s.wire == v, orElse: () => open);
}

/// `DecisionLitige` (mockup D32). No refund: the platform holds no funds (D53).
enum DisputeDecision {
  dismissed('ClasseSansSuite'),
  warning('Avertissement'),
  reviewCorrection('CorrectionAvis'),
  suspension('Suspension'),
  revocation('RevocationPrestation');

  const DisputeDecision(this.wire);
  final String wire;

  static DisputeDecision? parse(Object? v) {
    for (final d in values) {
      if (d.wire == v) return d;
    }
    return null;
  }
}

/// A piece of a dispute: a file (short signed link) or an https link.
class DisputePiece {
  const DisputePiece({required this.id, required this.author, required this.createdAt, this.fileName, this.fileUrl, this.link, this.description});

  final String id;

  /// `client` or `provider`.
  final String author;
  final String? fileName;
  final String? fileUrl;
  final String? link;
  final String? description;
  final DateTime createdAt;

  bool get isImage {
    final n = (fileName ?? '').toLowerCase();
    return n.endsWith('.png') || n.endsWith('.jpg') || n.endsWith('.jpeg') || n.endsWith('.webp');
  }

  factory DisputePiece.fromJson(Map<String, dynamic> j) => DisputePiece(
        id: j['id'] as String,
        author: (j['author'] as String?) ?? '',
        fileName: j['fileName'] as String?,
        fileUrl: j['fileUrl'] as String?,
        link: j['link'] as String?,
        description: j['description'] as String?,
        createdAt: _date(j['createdAt']) ?? DateTime.now().toUtc(),
      );
}

/// Schema `dispute`.
class Dispute {
  const Dispute({
    required this.id,
    required this.reason,
    required this.description,
    required this.status,
    required this.openedBy,
    required this.role,
    required this.openedAt,
    this.decision,
    this.decisionReason,
    this.decidedAt,
    this.evidence = const [],
  });

  final String id;
  final DisputeReason reason;
  final String description;
  final DisputeStatus status;

  /// `client` or `provider`.
  final String openedBy;

  /// The reader's place: `client`, `provider` or `admin`.
  final String role;
  final DisputeDecision? decision;
  final String? decisionReason;
  final DateTime openedAt;
  final DateTime? decidedAt;
  final List<DisputePiece> evidence;

  bool get openedByMe => openedBy == role;
  bool get isResolved => status == DisputeStatus.resolved;

  factory Dispute.fromJson(Map<String, dynamic> j) => Dispute(
        id: j['id'] as String,
        reason: DisputeReason.parse(j['reason']),
        description: (j['description'] as String?) ?? '',
        status: DisputeStatus.parse(j['status']),
        openedBy: (j['openedBy'] as String?) ?? '',
        role: (j['role'] as String?) ?? '',
        decision: DisputeDecision.parse(j['decision']),
        decisionReason: j['decisionReason'] as String?,
        openedAt: _date(j['openedAt']) ?? DateTime.now().toUtc(),
        decidedAt: _date(j['decidedAt']),
        evidence: [
          for (final e in (j['evidence'] as List?) ?? const []) DisputePiece.fromJson(e as Map<String, dynamic>),
        ],
      );
}

/// Schema `review` (EP-073).
class ReviewInfo {
  const ReviewInfo({required this.id, required this.author, required this.rating, required this.createdAt, this.comment});
  final String id;
  final String author;
  final int rating;
  final String? comment;
  final DateTime createdAt;

  factory ReviewInfo.fromJson(Map<String, dynamic> j) => ReviewInfo(
        id: j['id'] as String,
        author: (j['author'] as String?) ?? '',
        rating: (j['rating'] as num?)?.toInt() ?? 0,
        comment: j['comment'] as String?,
        createdAt: _date(j['createdAt']) ?? DateTime.now().toUtc(),
      );
}

/// The reviews of a prestation for one party: theirs, the one received, and
/// whether they may still rate (within `fenetreEvaluation` after validation).
class PrestationReviews {
  const PrestationReviews({this.mine, this.received, this.canReview = false, this.deadline});
  final ReviewInfo? mine;
  final ReviewInfo? received;
  final bool canReview;
  final DateTime? deadline;

  static PrestationReviews? tryParse(Object? j) => j is Map<String, dynamic>
      ? PrestationReviews(
          mine: j['mine'] is Map<String, dynamic> ? ReviewInfo.fromJson(j['mine'] as Map<String, dynamic>) : null,
          received: j['received'] is Map<String, dynamic> ? ReviewInfo.fromJson(j['received'] as Map<String, dynamic>) : null,
          canReview: j['canReview'] == true,
          deadline: _date(j['deadline']),
        )
      : null;
}

DateTime? _date(Object? v) => v is String ? DateTime.tryParse(v) : null;
