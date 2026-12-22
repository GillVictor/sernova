import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/api/media_urls.dart';
import '../../../core/files/picked_file.dart';
import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../../../shared/widgets/help_tooltip.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../../orders/presentation/order_widgets.dart';
import '../../orders/presentation/status_ui.dart';
import '../data/closure_repository.dart';
import '../domain/closure_models.dart';

/// Five stars, read only or tappable (mockup D26).
class StarRating extends StatelessWidget {
  const StarRating({super.key, required this.value, this.onChanged, this.size = 22});
  final int value;
  final ValueChanged<int>? onChanged;
  final double size;

  @override
  Widget build(BuildContext context) => Row(mainAxisSize: MainAxisSize.min, children: [
        for (var i = 1; i <= 5; i++)
          onChanged == null
              ? Icon(i <= value ? Icons.star_rounded : Icons.star_outline_rounded, size: size, color: AppColors.star)
              : IconButton(
                  key: Key('star-$i'),
                  visualDensity: VisualDensity.compact,
                  tooltip: Strings.t('closure.review.starTooltip', params: {'n': i}),
                  onPressed: () => onChanged!(i),
                  icon: Icon(i <= value ? Icons.star_rounded : Icons.star_outline_rounded, size: size, color: AppColors.star),
                ),
      ]);
}

/// The dispute of a prestation (mockup D27): reason, statement, pieces, and
/// the administrator's decision once taken. A party adds pieces until then.
class DisputeCard extends StatelessWidget {
  const DisputeCard({super.key, required this.dispute, this.onAddPiece});
  final Dispute dispute;
  final VoidCallback? onAddPiece;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final d = dispute;
    return OrderCard(
      title: Strings.t('closure.dispute.title'),
      trailing: _StatusChip(d.status),
      children: [
        KeyValueRow(Strings.t('closure.dispute.reason'), Strings.t('closure.reasons.${d.reason.wire}'), strong: true),
        KeyValueRow(Strings.t('closure.dispute.openedBy'),
            Strings.t(d.openedByMe ? 'closure.dispute.byYou' : 'closure.dispute.byOther', params: {'date': formatDateTime(d.openedAt)})),
        const SizedBox(height: 6),
        Text(d.description, style: t.bodyLarge),
        if (d.isResolved && d.decision != null) ...[
          const SizedBox(height: 12),
          InfoBox(Strings.t('closure.dispute.decided', params: {
            'decision': Strings.t('closure.decisions.${d.decision!.wire}'),
            'reason': d.decisionReason ?? '',
          })),
        ] else
          InfoBox(Strings.t(d.status == DisputeStatus.open ? 'closure.dispute.waiting' : 'closure.dispute.inProgress')),
        const SizedBox(height: 4),
        Text(Strings.t('closure.dispute.pieces', params: {'count': d.evidence.length}), style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700)),
        if (d.evidence.isEmpty) Text(Strings.t('closure.dispute.noPiece'), style: const TextStyle(color: AppColors.muted)),
        for (final e in d.evidence) _PieceTile(e),
        if (!d.isResolved && onAddPiece != null) ...[
          const SizedBox(height: 8),
          OutlinedButton(
            key: const Key('dispute-add-piece'),
            style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: onAddPiece,
            child: Text(Strings.t('closure.dispute.addPiece')),
          ),
        ],
        const SizedBox(height: 6),
        Text(Strings.t('closure.dispute.noRefund'), style: t.bodySmall?.copyWith(color: AppColors.muted)),
      ],
    );
  }
}

class _StatusChip extends StatelessWidget {
  const _StatusChip(this.status);
  final DisputeStatus status;

  @override
  Widget build(BuildContext context) {
    final color = switch (status) {
      DisputeStatus.open => AppColors.warning,
      DisputeStatus.inProgress => AppColors.primary,
      DisputeStatus.resolved => AppColors.success,
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(color: color.withValues(alpha: 0.12), borderRadius: BorderRadius.circular(20)),
      child: Text(Strings.t('closure.status.${status.wire}'), style: TextStyle(color: color, fontWeight: FontWeight.w700)),
    );
  }
}

class _PieceTile extends StatelessWidget {
  const _PieceTile(this.piece);
  final DisputePiece piece;

  @override
  Widget build(BuildContext context) {
    final url = MediaUrls.resolve(piece.fileUrl);
    final leading = piece.isImage && url != null
        ? ClipRRect(
            borderRadius: BorderRadius.circular(10),
            child: Image.network(url, width: 44, height: 44, fit: BoxFit.cover, errorBuilder: (_, __, ___) => const _PieceIcon(Icons.image_outlined)),
          )
        : _PieceIcon(piece.link != null ? Icons.link : Icons.insert_drive_file_outlined);
    final title = (piece.description ?? '').isNotEmpty ? piece.description! : piece.fileName ?? piece.link ?? '';
    return ListTile(
      contentPadding: EdgeInsets.zero,
      leading: leading,
      title: Text(title, maxLines: 2, overflow: TextOverflow.ellipsis),
      subtitle: Text([
        if ((piece.description ?? '').isNotEmpty && (piece.fileName ?? piece.link) != null) piece.fileName ?? piece.link!,
        Strings.t('orders.prestation.actor.${piece.author}'),
        formatDateTime(piece.createdAt),
      ].join(' · ')),
    );
  }
}

class _PieceIcon extends StatelessWidget {
  const _PieceIcon(this.icon);
  final IconData icon;

  @override
  Widget build(BuildContext context) => CircleAvatar(backgroundColor: AppColors.iconBubble, child: Icon(icon, color: AppColors.primary));
}

/// The cross reviews of a validated prestation (mockup D26): the reader's own,
/// the one received, and the button to rate while the window is open.
class ReviewCard extends StatelessWidget {
  const ReviewCard({super.key, required this.reviews, required this.counterpartName, this.onReview});
  final PrestationReviews reviews;
  final String? counterpartName;
  final VoidCallback? onReview;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final r = reviews;
    Widget line(String label, ReviewInfo review) => Padding(
          padding: const EdgeInsets.symmetric(vertical: 6),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              Expanded(child: Text(label, style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700))),
              StarRating(value: review.rating, size: 18),
            ]),
            if ((review.comment ?? '').isNotEmpty) Text('« ${review.comment!} »', style: t.bodyMedium),
          ]),
        );
    return OrderCard(title: Strings.t('closure.review.title'), children: [
      if (r.mine != null) line(Strings.t('closure.review.mine'), r.mine!),
      if (r.received != null) line(Strings.t('closure.review.received'), r.received!),
      if (r.mine == null && r.received == null && !r.canReview)
        Text(Strings.t('closure.review.closed'), style: const TextStyle(color: AppColors.muted)),
      if (r.canReview && onReview != null) ...[
        if (r.deadline != null)
          Text(Strings.t('closure.review.until', params: {'date': formatDateTime(r.deadline!)}),
              style: t.bodySmall?.copyWith(color: AppColors.muted)),
        const SizedBox(height: 8),
        FilledButton.icon(
          key: const Key('review-open'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
          onPressed: onReview,
          icon: const Icon(Icons.star_rounded),
          label: Text(
              counterpartName == null ? Strings.t('closure.review.rate') : Strings.t('closure.review.rateName', params: {'name': counterpartName!})),
        ),
      ],
    ]);
  }
}

/// Contest the prestation (EP-070), a full page as mockup D27: the
/// prestation, the reason as a list, the statement, the pieces, a tip.
/// Pops true once the dispute is open.
class DisputePage extends StatefulWidget {
  const DisputePage({super.key, required this.closure, required this.prestationId, required this.header, this.files});
  final ClosureRepository closure;
  final String prestationId;
  final ClosureHeader header;
  final FileSource? files;

  @override
  State<DisputePage> createState() => _DisputePageState();
}

class _DisputePageState extends State<DisputePage> {
  static const maxFiles = 5;
  DisputeReason? _reason;
  final _description = TextEditingController();
  final List<PickedFile> _files = [];
  final String _key = newIdempotencyKey();
  String? _error;
  bool _sending = false;

  @override
  void dispose() {
    _description.dispose();
    super.dispose();
  }

  Future<void> _pick() async {
    final f = await widget.files?.pick();
    if (f != null && mounted) setState(() => _files.add(f));
  }

  Future<void> _send() async {
    if (_reason == null) {
      setState(() => _error = Strings.t('closure.contest.noReason'));
      return;
    }
    if (_description.text.trim().isEmpty) {
      setState(() => _error = Strings.t('closure.contest.noDescription'));
      return;
    }
    setState(() {
      _sending = true;
      _error = null;
    });
    try {
      await widget.closure.openDispute(widget.prestationId, reason: _reason!, description: _description.text, files: _files, idempotencyKey: _key);
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      final f = ApiFailure.from(e);
      if (mounted) setState(() => _error = Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds));
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(title: Text(Strings.t('closure.contest.title'))),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 16), children: [
        widget.header,
        FormSection(children: [
          FieldCaption(Strings.t('closure.contest.reason'), help: Strings.t('closure.contest.help')),
          for (final r in DisputeReason.values)
            Padding(
              padding: const EdgeInsets.only(top: 8),
              child: RadioCard(
                key: Key('contest-reason-${r.wire}'),
                label: Strings.t('closure.reasons.${r.wire}'),
                selected: _reason == r,
                onTap: () => setState(() {
                  _reason = r;
                  _error = null;
                }),
              ),
            ),
        ]),
        FormSection(children: [
          FieldCaption(Strings.t('closure.contest.description'), help: Strings.t('closure.contest.descriptionHelp')),
          TextField(
            key: const Key('contest-description'),
            controller: _description,
            maxLength: 2000,
            minLines: 3,
            maxLines: 6,
            decoration: InputDecoration(hintText: Strings.t('closure.contest.descriptionHint')),
          ),
          if (widget.files != null) ...[
            for (final f in _files)
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.attach_file),
                title: Text(f.name),
                trailing: IconButton(
                  tooltip: Strings.t('common.remove'),
                  icon: const Icon(Icons.close),
                  onPressed: () => setState(() => _files.remove(f)),
                ),
              ),
            if (_files.length < maxFiles)
              DashedButton(
                key: const Key('contest-pick'),
                label: Strings.t('closure.contest.addFile'),
                onPressed: _sending ? null : _pick,
              ),
          ],
        ]),
        TipBox(title: Strings.t('closure.contest.tipTitle'), text: Strings.t('closure.contest.note')),
      ]),
      bottomNavigationBar: BottomAction(
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (_error != null) InfoBox(_error!, warning: true),
          FilledButton(
            key: const Key('contest-send'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _sending ? null : _send,
            child: Text(Strings.t('closure.contest.send')),
          ),
          const SizedBox(height: 10),
          OutlinedButton(
            key: const Key('contest-cancel'),
            style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _sending ? null : () => Navigator.of(context).pop(false),
            child: Text(Strings.t('common.cancel')),
          ),
        ]),
      ),
    );
  }
}

/// Add a piece to an open dispute (EP-071): an https link or a file.
class DisputePieceSheet extends StatefulWidget {
  const DisputePieceSheet({super.key, required this.closure, required this.disputeId, this.files});
  final ClosureRepository closure;
  final String disputeId;
  final FileSource? files;

  @override
  State<DisputePieceSheet> createState() => _DisputePieceSheetState();
}

class _DisputePieceSheetState extends State<DisputePieceSheet> {
  late bool _link = widget.files == null;
  final _url = TextEditingController();
  final _description = TextEditingController();
  PickedFile? _file;
  String? _error;
  bool _sending = false;

  @override
  void dispose() {
    _url.dispose();
    _description.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    if (_link && !_url.text.trim().startsWith('https://')) {
      setState(() => _error = Strings.t('orders.evidence.urlInvalid'));
      return;
    }
    if (!_link && _file == null) {
      setState(() => _error = Strings.t('orders.evidence.noFile'));
      return;
    }
    setState(() {
      _sending = true;
      _error = null;
    });
    try {
      await widget.closure.addPiece(widget.disputeId, file: _link ? null : _file, link: _link ? _url.text : null, description: _description.text);
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      final f = ApiFailure.from(e);
      if (mounted) setState(() => _error = Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds));
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
        child: SheetFrame(
          title: Strings.t('closure.piece.title'),
          help: Strings.t('closure.piece.help'),
          child: ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(20, 0, 20, 20), children: [
            if (widget.files != null)
              SegmentedButton<bool>(
                segments: [
                  ButtonSegment(value: false, label: Text(Strings.t('orders.evidence.file')), icon: const Icon(Icons.attach_file)),
                  ButtonSegment(value: true, label: Text(Strings.t('orders.evidence.link')), icon: const Icon(Icons.link)),
                ],
                selected: {_link},
                onSelectionChanged: (s) => setState(() => _link = s.first),
              ),
            const SizedBox(height: 12),
            if (_link)
              TextField(
                key: const Key('piece-url'),
                controller: _url,
                keyboardType: TextInputType.url,
                decoration: InputDecoration(labelText: Strings.t('orders.evidence.url')),
              )
            else
              OutlinedButton.icon(
                key: const Key('piece-pick'),
                onPressed: () async {
                  final f = await widget.files?.pick();
                  if (f != null && mounted) setState(() => _file = f);
                },
                icon: const Icon(Icons.upload_file),
                label: Text(_file?.name ?? Strings.t('orders.evidence.pickFile')),
              ),
            const SizedBox(height: 10),
            TextField(
              key: const Key('piece-description'),
              controller: _description,
              maxLength: 300,
              decoration: InputDecoration(labelText: Strings.t('orders.evidence.description')),
            ),
            if (_error != null) InfoBox(_error!, warning: true),
            FilledButton(
              key: const Key('piece-send'),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
              onPressed: _sending ? null : _send,
              child: Text(Strings.t('orders.evidence.send')),
            ),
          ]),
        ),
      );
}

/// Rate the other party (EP-073), a full page as mockup D26: the
/// prestation, one to five stars with their meaning, a comment, a tip.
/// Pops true once sent.
class ReviewPage extends StatefulWidget {
  const ReviewPage({super.key, required this.closure, required this.prestationId, required this.header, this.counterpartName});
  final ClosureRepository closure;
  final String prestationId;
  final ClosureHeader header;
  final String? counterpartName;

  @override
  State<ReviewPage> createState() => _ReviewPageState();
}

class _ReviewPageState extends State<ReviewPage> {
  int _rating = 0;
  final _comment = TextEditingController();
  String? _error;
  bool _sending = false;

  @override
  void dispose() {
    _comment.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    if (_rating == 0) {
      setState(() => _error = Strings.t('closure.review.noRating'));
      return;
    }
    setState(() {
      _sending = true;
      _error = null;
    });
    try {
      await widget.closure.review(widget.prestationId, rating: _rating, comment: _comment.text);
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      final f = ApiFailure.from(e);
      if (mounted) setState(() => _error = Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds));
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final name = widget.counterpartName;
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(
        title: Text(name == null ? Strings.t('closure.review.rate') : Strings.t('closure.review.rateName', params: {'name': name})),
      ),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 16), children: [
        widget.header,
        FormSection(children: [
          Row(children: [
            Expanded(child: Text(Strings.t('closure.review.yourRating'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700))),
            HelpTooltip(Strings.t('closure.review.help'), size: 18, padding: 4),
          ]),
          const SizedBox(height: 12),
          Center(
              child: StarRating(
                  value: _rating,
                  size: 40,
                  onChanged: (v) => setState(() {
                        _rating = v;
                        _error = null;
                      }))),
          const SizedBox(height: 6),
          Center(
            child: Text(
              _rating == 0
                  ? Strings.t('closure.review.tapStars')
                  : Strings.t('closure.review.ratingOf', params: {'n': _rating, 'label': Strings.t('closure.review.labels.$_rating')}),
              style: t.titleSmall?.copyWith(color: _rating == 0 ? AppColors.muted : AppColors.ink, fontWeight: FontWeight.w600),
            ),
          ),
          const SizedBox(height: 16),
          FieldCaption(Strings.t('closure.review.comment'), help: Strings.t('closure.review.commentHelp')),
          TextField(
            key: const Key('review-comment'),
            controller: _comment,
            maxLength: 1000,
            minLines: 2,
            maxLines: 5,
          ),
        ]),
        TipBox(
          title: Strings.t('closure.review.tipTitle'),
          text: Strings.t('closure.review.tipText', params: {'name': name ?? Strings.t('closure.review.otherParty')}),
        ),
      ]),
      bottomNavigationBar: BottomAction(
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (_error != null) InfoBox(_error!, warning: true),
          FilledButton(
            key: const Key('review-send'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _sending ? null : _send,
            child: Text(Strings.t('closure.review.send')),
          ),
        ]),
      ),
    );
  }
}

/// Card at the top of the closing pages (mockups D25 to D27): the
/// prestation, the other party and a coloured badge.
class ClosureHeader extends StatelessWidget {
  const ClosureHeader({super.key, required this.title, this.subtitle, this.badge, this.badgeStyle});
  final String title;
  final String? subtitle;
  final String? badge;
  final OrderStatusStyle? badgeStyle;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final style = badgeStyle ?? const OrderStatusStyle(AppColors.warning, AppColors.warningBg, AppColors.warningBorder);
    return FormSection(children: [
      Text(title, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
      if (subtitle != null || badge != null) ...[
        const SizedBox(height: 4),
        Row(children: [
          Expanded(child: Text(subtitle ?? '', style: t.bodyMedium?.copyWith(color: AppColors.muted))),
          if (badge != null)
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
              decoration: BoxDecoration(color: style.background, borderRadius: BorderRadius.circular(20)),
              child: Text(badge!, style: t.labelMedium?.copyWith(color: style.foreground, fontWeight: FontWeight.w700)),
            ),
        ]),
      ],
    ]);
  }
}
