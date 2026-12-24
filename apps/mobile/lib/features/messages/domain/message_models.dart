/// Schema `message` (EP-129, EP-130). The author is a role, never an identity.
class ChatMessage {
  const ChatMessage({required this.id, required this.mine, required this.text, required this.sentAt, this.readAt});

  final String id;
  final bool mine;
  final String text;
  final DateTime sentAt;

  /// When the other party read it; null until then.
  final DateTime? readAt;

  factory ChatMessage.fromJson(Map<String, dynamic> j) => ChatMessage(
        id: j['id'] as String,
        mine: (j['mine'] as bool?) ?? false,
        text: (j['text'] as String?) ?? '',
        sentAt: DateTime.parse(j['sentAt'] as String),
        readAt: DateTime.tryParse((j['readAt'] as String?) ?? ''),
      );
}

/// Schema `conversation` (EP-129): one page, newest message first.
class Conversation {
  const Conversation({required this.messages, required this.canWrite, this.counterpartName, this.unreadCount = 0, this.nextCursor});

  final List<ChatMessage> messages;

  /// False once the prestation is contested, validated or revoked (D89).
  final bool canWrite;
  final String? counterpartName;
  final int unreadCount;

  /// Cursor of the older messages; null when there are none.
  final String? nextCursor;

  factory Conversation.fromJson(Map<String, dynamic> j) => Conversation(
        messages: [for (final m in j['messages'] as List) ChatMessage.fromJson(m as Map<String, dynamic>)],
        canWrite: (j['canWrite'] as bool?) ?? false,
        counterpartName: j['counterpartName'] as String?,
        unreadCount: (j['unreadCount'] as num?)?.toInt() ?? 0,
        nextCursor: j['nextCursor'] as String?,
      );
}
