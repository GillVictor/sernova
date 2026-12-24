import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../data/message_repository.dart';
import '../domain/message_models.dart';

/// Conversation of a prestation (EP-129 to EP-131, D89): the two parties only.
/// While the page is on screen the newest messages are read again every
/// [refreshEvery]; nothing is asked when the application is in the background.
class ConversationPage extends StatefulWidget {
  const ConversationPage({
    super.key,
    required this.messages,
    required this.prestationId,
    required this.title,
    this.counterpartName,
    this.refreshEvery = const Duration(seconds: 5),
  });

  final MessageRepository messages;
  final String prestationId;

  /// Title of the prestation, under the other party's name.
  final String title;
  final String? counterpartName;
  final Duration refreshEvery;

  static const maxLength = 1000; // Message.MaxTextLength

  @override
  State<ConversationPage> createState() => _ConversationPageState();
}

class _ConversationPageState extends State<ConversationPage> with WidgetsBindingObserver {
  final _text = TextEditingController();
  List<ChatMessage>? _items; // newest first
  String? _older;
  String? _name;
  bool _canWrite = true;
  bool _refreshing = false;
  bool _loadingOlder = false;
  bool _sending = false;
  ApiFailure? _failure;
  String? _sendError;
  Timer? _timer;

  /// Kept with the text it was made for, until that text is sent.
  ({String text, String key})? _attempt;

  @override
  void initState() {
    super.initState();
    _name = widget.counterpartName;
    WidgetsBinding.instance.addObserver(this);
    _refresh();
    _startTimer();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _timer?.cancel();
    _text.dispose();
    super.dispose();
  }

  void _startTimer() {
    _timer?.cancel();
    _timer = Timer.periodic(widget.refreshEvery, (_) => _refresh());
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) {
      _refresh();
      _startTimer();
    } else {
      _timer?.cancel();
    }
  }

  Future<void> _refresh() async {
    if (_refreshing) return;
    _refreshing = true;
    try {
      final page = await widget.messages.conversation(widget.prestationId);
      if (!mounted) return;
      setState(() {
        final known = _items ?? const <ChatMessage>[];
        final fresh = {for (final m in page.messages) m.id};
        final kept = known.where((m) => !fresh.contains(m.id)).toList();
        // Nothing in common with what is shown (a long absence): start again from the newest page.
        final gap = known.isNotEmpty && kept.length == known.length && page.nextCursor != null;
        final reset = _items == null || gap;
        _items = reset ? page.messages : _sorted([...page.messages, ...kept]);
        if (reset) _older = page.nextCursor;
        _canWrite = page.canWrite;
        _name = page.counterpartName ?? _name;
        _failure = null;
      });
      if (page.unreadCount > 0) await widget.messages.markRead(widget.prestationId);
    } catch (e) {
      if (mounted) setState(() => _failure = ApiFailure.from(e));
    } finally {
      _refreshing = false;
    }
  }

  static List<ChatMessage> _sorted(List<ChatMessage> list) => list..sort((a, b) => b.sentAt.compareTo(a.sentAt));

  Future<void> _loadOlder() async {
    final cursor = _older;
    if (cursor == null || _loadingOlder) return;
    setState(() => _loadingOlder = true);
    try {
      final page = await widget.messages.conversation(widget.prestationId, cursor: cursor);
      if (!mounted) return;
      setState(() {
        final known = {for (final m in _items!) m.id};
        _items = _sorted([..._items!, ...page.messages.where((m) => !known.contains(m.id))]);
        _older = page.nextCursor;
      });
    } catch (e) {
      if (mounted) setState(() => _failure = ApiFailure.from(e));
    } finally {
      if (mounted) setState(() => _loadingOlder = false);
    }
  }

  Future<void> _send() async {
    final text = _text.text.trim();
    if (text.isEmpty || _sending) return;
    if (_attempt?.text != text) _attempt = (text: text, key: newIdempotencyKey());
    setState(() {
      _sending = true;
      _sendError = null;
    });
    try {
      final sent = await widget.messages.send(widget.prestationId, text, idempotencyKey: _attempt!.key);
      _attempt = null;
      if (!mounted) return;
      _text.clear();
      setState(() {
        final items = _items ?? const <ChatMessage>[];
        if (!items.any((m) => m.id == sent.id)) _items = _sorted([sent, ...items]);
      });
    } catch (e) {
      final f = ApiFailure.from(e);
      if (!mounted) return;
      setState(() => _sendError = Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds));
      if (f.code == 'CONVERSATION_CLOSED') await _refresh();
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final items = _items;
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(
        title: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text(_name ?? Strings.t('messages.title'), maxLines: 1, overflow: TextOverflow.ellipsis),
          Text(widget.title, style: t.bodySmall?.copyWith(color: AppColors.muted), maxLines: 1, overflow: TextOverflow.ellipsis),
        ]),
      ),
      body: SafeArea(
        child: Column(children: [
          if (_failure != null && items != null) _Banner(Strings.t('messages.offline')),
          Expanded(
            child: items != null
                ? _list(items)
                : _failure != null
                    ? _error(_failure!)
                    : const Center(child: CircularProgressIndicator()),
          ),
          if (items != null) _canWrite ? _composer(context) : _Banner(Strings.t('messages.closed'), key: const Key('messages-closed')),
        ]),
      ),
    );
  }

  Widget _error(ApiFailure f) => Center(
        child: Padding(
          padding: const EdgeInsets.all(32),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Text(Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds), textAlign: TextAlign.center),
            const SizedBox(height: 16),
            FilledButton(onPressed: _refresh, child: Text(Strings.t('common.retry'))),
          ]),
        ),
      );

  Widget _list(List<ChatMessage> items) {
    if (items.isEmpty) {
      return Center(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(32),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            const Icon(Icons.forum_outlined, size: 52, color: AppColors.muted),
            const SizedBox(height: 14),
            Text(Strings.t(_canWrite ? 'messages.empty' : 'messages.emptyClosed'),
                textAlign: TextAlign.center, style: const TextStyle(color: AppColors.muted)),
          ]),
        ),
      );
    }
    final lastRead = items.where((m) => m.mine && m.readAt != null).firstOrNull;
    return ListView.builder(
      key: const Key('messages-list'),
      reverse: true,
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
      itemCount: items.length + 1,
      itemBuilder: (context, i) {
        if (i == items.length) return _top();
        final m = items[i];
        final before = i + 1 < items.length ? items[i + 1] : null;
        final newDay = before == null || formatDate(before.sentAt) != formatDate(m.sentAt);
        return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (newDay)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 12),
              child: Text(formatDate(m.sentAt), textAlign: TextAlign.center, style: const TextStyle(color: AppColors.muted, fontSize: 12)),
            ),
          _Bubble(message: m, showRead: m.id == lastRead?.id),
        ]);
      },
    );
  }

  /// Above the oldest message shown: older ones, or how the exchange is kept.
  Widget _top() => _older != null
      ? Center(
          child: TextButton(
            key: const Key('messages-older'),
            onPressed: _loadingOlder ? null : _loadOlder,
            child: Text(Strings.t(_loadingOlder ? 'messages.loading' : 'messages.older')),
          ),
        )
      : Padding(
          padding: const EdgeInsets.fromLTRB(12, 8, 12, 4),
          child: Text(Strings.t('messages.kept'), textAlign: TextAlign.center, style: const TextStyle(color: AppColors.muted, fontSize: 12)),
        );

  Widget _composer(BuildContext context) => Container(
        color: AppColors.surface,
        padding: const EdgeInsets.fromLTRB(16, 10, 8, 10),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start, children: [
          if (_sendError != null)
            Padding(
              padding: const EdgeInsets.only(bottom: 8),
              child: Text(_sendError!, key: const Key('messages-send-error'), style: const TextStyle(color: AppColors.danger)),
            ),
          Row(crossAxisAlignment: CrossAxisAlignment.end, children: [
            Expanded(
              child: TextField(
                key: const Key('messages-text'),
                controller: _text,
                minLines: 1,
                maxLines: 5,
                maxLength: ConversationPage.maxLength,
                textCapitalization: TextCapitalization.sentences,
                // The counter only appears near the limit.
                buildCounter: (_, {required currentLength, required isFocused, maxLength}) =>
                    currentLength < ConversationPage.maxLength - 100 ? null : Text('$currentLength/$maxLength'),
                decoration: InputDecoration(hintText: Strings.t('messages.hint')),
              ),
            ),
            const SizedBox(width: 4),
            IconButton(
              key: const Key('messages-send'),
              tooltip: Strings.t('messages.send'),
              color: AppColors.primary,
              iconSize: 28,
              onPressed: _sending ? null : _send,
              icon: _sending
                  ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2))
                  : const Icon(Icons.send_rounded),
            ),
          ]),
        ]),
      );
}

class _Bubble extends StatelessWidget {
  const _Bubble({required this.message, required this.showRead});
  final ChatMessage message;
  final bool showRead;

  @override
  Widget build(BuildContext context) {
    final m = message;
    final time = formatDateTime(m.sentAt).split(' · ').last;
    const big = Radius.circular(16);
    const small = Radius.circular(4);
    return Align(
      alignment: m.mine ? Alignment.centerRight : Alignment.centerLeft,
      child: Container(
        margin: EdgeInsets.only(bottom: 8, left: m.mine ? 48 : 0, right: m.mine ? 0 : 48),
        padding: const EdgeInsets.fromLTRB(14, 10, 14, 8),
        decoration: BoxDecoration(
          color: m.mine ? AppColors.primary : AppColors.surface,
          border: m.mine ? null : Border.all(color: AppColors.border),
          borderRadius: BorderRadius.only(topLeft: big, topRight: big, bottomLeft: m.mine ? big : small, bottomRight: m.mine ? small : big),
        ),
        child: Column(crossAxisAlignment: m.mine ? CrossAxisAlignment.end : CrossAxisAlignment.start, children: [
          Text(m.text, style: TextStyle(color: m.mine ? Colors.white : AppColors.ink, fontSize: 15, height: 1.35)),
          const SizedBox(height: 2),
          Text(
            showRead ? '$time · ${Strings.t('messages.read')}' : time,
            style: TextStyle(color: m.mine ? Colors.white.withValues(alpha: 0.8) : AppColors.muted, fontSize: 11),
          ),
        ]),
      ),
    );
  }
}

class _Banner extends StatelessWidget {
  const _Banner(this.text, {super.key});
  final String text;

  @override
  Widget build(BuildContext context) => Container(
        width: double.infinity,
        color: AppColors.warningBg,
        padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
        child: Text(text, style: const TextStyle(color: AppColors.warning)),
      );
}

/// Number of unread messages, on a row or a button; nothing when there are none.
class UnreadBadge extends StatelessWidget {
  const UnreadBadge(this.count, {super.key});
  final int count;

  @override
  Widget build(BuildContext context) => count <= 0
      ? const SizedBox.shrink()
      : Semantics(
          label: Strings.t('messages.unread', params: {'count': count}),
          excludeSemantics: true,
          child: Container(
            padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
            decoration: BoxDecoration(color: AppColors.primary, borderRadius: BorderRadius.circular(12)),
            child: Text(count > 99 ? '99+' : '$count', style: const TextStyle(color: Colors.white, fontSize: 12, fontWeight: FontWeight.w700)),
          ),
        );
}
