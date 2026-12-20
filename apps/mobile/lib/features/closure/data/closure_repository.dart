import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../../../core/files/picked_file.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../domain/closure_models.dart';

/// Closing of a prestation (lot 5, D76): contest (EP-070), add a piece
/// (EP-071), rate the other party (EP-073).
abstract class ClosureRepository {
  /// Sends the files first (purpose PieceLitige), then opens the dispute. The
  /// same [idempotencyKey] sent again replays the first answer.
  Future<Dispute> openDispute(String prestationId,
      {required DisputeReason reason, required String description, List<PickedFile> files = const [], String? idempotencyKey});

  /// A file or an https link.
  Future<DisputePiece> addPiece(String disputeId, {PickedFile? file, String? link, String? description});

  Future<ReviewInfo> review(String prestationId, {required int rating, String? comment});
}

class HttpClosureRepository implements ClosureRepository {
  HttpClosureRepository(this._api);
  final ApiClient _api;

  static const piecePurpose = 'PieceLitige';

  Future<String> _upload(PickedFile file) async {
    final uploaded = await _api.postMultipart(
      ApiRoutes.files,
      FileUpload(field: 'file', filename: file.name, bytes: file.bytes, fields: const {'purpose': piecePurpose}),
    );
    final fileId = uploaded is Map<String, dynamic> ? uploaded['fileId'] : null;
    if (fileId is! String || fileId.isEmpty) throw const ApiException(status: 201, code: 'UNKNOWN');
    return fileId;
  }

  @override
  Future<Dispute> openDispute(String prestationId,
      {required DisputeReason reason, required String description, List<PickedFile> files = const [], String? idempotencyKey}) async {
    final ids = <String>[for (final f in files) await _upload(f)];
    final body = await _api.postJson(ApiRoutes.prestationDisputes(prestationId), body: {
      'reason': reason.wire,
      'description': description.trim(),
      if (ids.isNotEmpty) 'evidenceFileIds': ids,
    }, headers: {
      'Idempotency-Key': idempotencyKey ?? newIdempotencyKey(),
    });
    return parseBody(() => Dispute.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<DisputePiece> addPiece(String disputeId, {PickedFile? file, String? link, String? description}) async {
    final fileId = file == null ? null : await _upload(file);
    final body = await _api.postJson(ApiRoutes.disputeEvidence(disputeId), body: {
      if (fileId != null) 'fileId': fileId,
      if (fileId == null && link != null) 'link': link.trim(),
      if (description != null && description.trim().isNotEmpty) 'description': description.trim(),
    });
    return parseBody(() => DisputePiece.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<ReviewInfo> review(String prestationId, {required int rating, String? comment}) async {
    final body = await _api.postJson(ApiRoutes.prestationReviews(prestationId), body: {
      'rating': rating,
      if (comment != null && comment.trim().isNotEmpty) 'comment': comment.trim(),
    });
    return parseBody(() => ReviewInfo.fromJson(body as Map<String, dynamic>));
  }
}

/// In-memory version for the demo build and the tests: remembers what was sent.
class FakeClosureRepository implements ClosureRepository {
  final List<String> calls = [];
  int _n = 0;

  @override
  Future<Dispute> openDispute(String prestationId,
      {required DisputeReason reason, required String description, List<PickedFile> files = const [], String? idempotencyKey}) async {
    calls.add('dispute:$prestationId:${reason.wire}:${files.length}');
    return Dispute(
      id: 'd${++_n}',
      reason: reason,
      description: description.trim(),
      status: DisputeStatus.open,
      openedBy: 'client',
      role: 'client',
      openedAt: DateTime.now().toUtc(),
    );
  }

  @override
  Future<DisputePiece> addPiece(String disputeId, {PickedFile? file, String? link, String? description}) async {
    calls.add('piece:$disputeId:${file?.name ?? link}');
    return DisputePiece(
        id: 'e${++_n}', author: 'client', createdAt: DateTime.now().toUtc(), fileName: file?.name, link: link, description: description);
  }

  @override
  Future<ReviewInfo> review(String prestationId, {required int rating, String? comment}) async {
    calls.add('review:$prestationId:$rating');
    return ReviewInfo(id: 'r${++_n}', author: 'client', rating: rating, comment: comment, createdAt: DateTime.now().toUtc());
  }
}
