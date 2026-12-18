/// French dates without the intl package: "17 déc. 2026 · 10:42", local time.
const _months = ['janv.', 'févr.', 'mars', 'avr.', 'mai', 'juin', 'juil.', 'août', 'sept.', 'oct.', 'nov.', 'déc.'];

String _two(int n) => n.toString().padLeft(2, '0');

String formatDate(DateTime d) {
  final l = d.toLocal();
  return '${l.day} ${_months[l.month - 1]} ${l.year}';
}

String formatDateTime(DateTime d) {
  final l = d.toLocal();
  return '${formatDate(l)} · ${_two(l.hour)}:${_two(l.minute)}';
}

/// Time left before [deadline]: "23 h 41", "41 min", or null once passed.
String? formatTimeLeft(DateTime now, DateTime deadline) {
  final left = deadline.difference(now);
  if (left.isNegative || left == Duration.zero) return null;
  if (left.inHours >= 48) return '${left.inDays} j ${left.inHours % 24} h';
  if (left.inHours >= 1) return '${left.inHours} h ${_two(left.inMinutes % 60)}';
  return '${left.inMinutes.clamp(1, 59)} min';
}
