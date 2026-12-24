import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../domain/message_models.dart';

/// The conversation of a prestation (D89).
abstract class MessageRepository {
  /// EP-129, newest first; [cursor] asks for older messages.
  Future<Conversation> conversation(String prestationId, {String? cursor, int limit = 30});

  /// EP-130. The same [idempotencyKey] sent again (after a network failure)
  /// gives the first answer back instead of sending the message twice.
  Future<ChatMessage> send(String prestationId, String text, {required String idempotencyKey});

  /// EP-131: every message received so far is read.
  Future<void> markRead(String prestationId);
}

class HttpMessageRepository implements MessageRepository {
  HttpMessageRepository(this._api);
  final ApiClient _api;

  @override
  Future<Conversation> conversation(String prestationId, {String? cursor, int limit = 30}) async {
    final body = await _api.getJson(ApiRoutes.prestationMessages(prestationId), query: {
      'limit': '${limit.clamp(1, 100)}',
      if (cursor != null) 'cursor': cursor,
    });
    return parseBody(() => Conversation.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<ChatMessage> send(String prestationId, String text, {required String idempotencyKey}) async {
    final body = await _api
        .postJson(ApiRoutes.prestationMessages(prestationId), body: {'text': text.trim()}, headers: {'Idempotency-Key': idempotencyKey});
    return parseBody(() => ChatMessage.fromJson(body as Map<String, dynamic>));
  }

  @override
  Future<void> markRead(String prestationId) async {
    await _api.postJson(ApiRoutes.prestationMessagesRead(prestationId));
  }
}

/// In-memory version for the demo build and the tests.
class FakeMessageRepository implements MessageRepository {
  FakeMessageRepository({DateTime Function()? now, this.canWrite = true, this.counterpartName = 'Jordan M.'}) : _now = now ?? DateTime.now;

  final DateTime Function() _now;
  bool canWrite;
  final String counterpartName;

  /// Keys received by [send], for the tests.
  final List<String> keys = [];

  /// Thrown by the next call of any method, then forgotten.
  Object? failNext;

  final Map<String, List<ChatMessage>> _byPrestation = {}; // oldest first
  int _n = 0;

  void _maybeFail() {
    final f = failNext;
    failNext = null;
    if (f != null) throw f;
  }

  List<ChatMessage> _of(String id) => _byPrestation[id] ??= [];

  /// The other party writes.
  void receive(String prestationId, String text) =>
      _of(prestationId).add(ChatMessage(id: 'm${++_n}', mine: false, text: text, sentAt: _now().toUtc()));

  @override
  Future<Conversation> conversation(String prestationId, {String? cursor, int limit = 30}) async {
    _maybeFail();
    final all = _of(prestationId).reversed.toList();
    final start = cursor == null ? 0 : int.parse(cursor);
    final page = all.skip(start).take(limit).toList();
    return Conversation(
      messages: page,
      canWrite: canWrite,
      counterpartName: counterpartName,
      unreadCount: all.where((m) => !m.mine && m.readAt == null).length,
      nextCursor: start + page.length < all.length ? '${start + page.length}' : null,
    );
  }

  @override
  Future<ChatMessage> send(String prestationId, String text, {required String idempotencyKey}) async {
    keys.add(idempotencyKey);
    _maybeFail();
    if (!canWrite) throw const ApiException(status: 409, code: 'CONVERSATION_CLOSED');
    final m = ChatMessage(id: 'm${++_n}', mine: true, text: text.trim(), sentAt: _now().toUtc());
    _of(prestationId).add(m);
    return m;
  }

  @override
  Future<void> markRead(String prestationId) async {
    final list = _of(prestationId);
    for (var i = 0; i < list.length; i++) {
      final m = list[i];
      if (!m.mine && m.readAt == null) {
        list[i] = ChatMessage(id: m.id, mine: false, text: m.text, sentAt: m.sentAt, readAt: _now().toUtc());
      }
    }
  }
}
