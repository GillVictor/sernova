import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../orders/data/order_repository.dart' show newIdempotencyKey;
import '../../orders/presentation/order_widgets.dart';
import '../../orders/presentation/quote_widgets.dart';
import '../data/request_repository.dart';
import '../domain/request_models.dart';
import 'request_widgets.dart';

/// The client's request (EP-040) and the proposals received (EP-048): compare by
/// price or rating, refuse one (EP-049) or select one (EP-050), which opens the
/// prestation born scheduled. The request can be extended (EP-041) or closed (EP-042).
class RequestDetailPage extends StatefulWidget {
  const RequestDetailPage({
    super.key,
    required this.requests,
    required this.requestId,
    required this.onOpenPrestation,
    this.now = DateTime.now,
  });

  final RequestRepository requests;
  final String requestId;
  final Future<void> Function(BuildContext context, String prestationId) onOpenPrestation;
  final DateTime Function() now;

  @override
  State<RequestDetailPage> createState() => _RequestDetailPageState();
}

class _RequestDetailPageState extends State<RequestDetailPage> {
  ServiceRequest? _request;
  List<ReceivedProposal>? _proposals;
  ApiFailure? _failure;
  String _sort = 'price';
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _failure = null);
    try {
      final results = await Future.wait([
        widget.requests.getRequest(widget.requestId),
        widget.requests.received(widget.requestId, sort: _sort),
      ]);
      if (!mounted) return;
      setState(() {
        _request = results[0] as ServiceRequest;
        _proposals = results[1] as List<ReceivedProposal>;
      });
    } catch (e) {
      if (mounted) setState(() => _failure = ApiFailure.from(e));
    }
  }

  Future<void> _do(Future<void> Function() action) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      await action();
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
      await _load();
    }
  }

  Future<void> _extend() => _do(() async {
        await widget.requests.extend(widget.requestId, 24);
        if (mounted) showDone(context, Strings.t('requests.detail.extended'));
      });

  Future<void> _close() async {
    final yes = await confirmAction(context,
        text: Strings.t('requests.detail.closeConfirm'),
        yes: Strings.t('requests.detail.closeYes'),
        no: Strings.t('requests.detail.keep'),
        yesKey: const Key('request-close-confirm'));
    if (!yes || !mounted) return;
    await _do(() async {
      await widget.requests.close(widget.requestId);
      if (mounted) showDone(context, Strings.t('requests.detail.closed'));
    });
  }

  Future<void> _reject(ReceivedProposal line) async {
    final reason = await askReason(context, Strings.t('requests.detail.rejectTitle'));
    if (reason == null || !mounted) return;
    await _do(() async {
      await widget.requests.reject(line.proposal.id, reason: reason);
      if (mounted) showDone(context, Strings.t('requests.detail.rejected'));
    });
  }

  Future<void> _select(ReceivedProposal line) async {
    final yes = await confirmAction(context,
        text: Strings.t('requests.detail.selectConfirm', params: {'name': line.provider?.businessName ?? '', 'price': line.proposal.price.format()}),
        yes: Strings.t('requests.detail.selectYes'),
        no: Strings.t('requests.detail.keep'),
        yesKey: const Key('proposal-select-confirm'));
    if (!yes || !mounted) return;
    final key = newIdempotencyKey();
    String? prestationId;
    await _do(() async {
      prestationId = await widget.requests.select(line.proposal.id, idempotencyKey: key);
      if (mounted) showDone(context, Strings.t('requests.detail.selected'));
    });
    if (prestationId != null && mounted) await widget.onOpenPrestation(context, prestationId!);
    if (mounted) await _load();
  }

  Future<void> _sortBy(String sort) async {
    if (sort == _sort) return;
    setState(() => _sort = sort);
    await _load();
  }

  @override
  Widget build(BuildContext context) {
    final r = _request;
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(title: Text(Strings.t('requests.detail.title'))),
      body: r != null
          ? RefreshIndicator(onRefresh: _load, child: _body(context, r))
          : _failure != null
              ? RequestsMessage(
                  icon: Icons.cloud_off,
                  text: Strings.error(_failure!.code),
                  action: FilledButton(onPressed: _load, child: Text(Strings.t('common.retry'))),
                )
              : const Center(child: CircularProgressIndicator()),
    );
  }

  Widget _body(BuildContext context, ServiceRequest r) {
    final t = Theme.of(context).textTheme;
    final open = r.isOpenAt(widget.now().toUtc());
    final lines = _proposals ?? const <ReceivedProposal>[];
    return ListView(padding: const EdgeInsets.all(16), children: [
      OrderCard(title: r.title, trailing: RequestStatusPill(r.status), children: [
        Text(r.description, style: t.bodyLarge),
        const SizedBox(height: 8),
        ...requestFacts(r),
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 5),
          child: Text(Strings.t('requests.detail.recipients', params: {'count': r.recipientCount}),
              style: t.bodyLarge?.copyWith(color: AppColors.muted)),
        ),
        if (open)
          Text(Strings.t('requests.expires', params: {'date': formatDateTime(r.expiresAt.toLocal())}),
              style: t.bodyMedium?.copyWith(color: AppColors.primary)),
      ]),
      if (r.prestationId != null)
        Padding(
          padding: const EdgeInsets.only(bottom: 12),
          child: FilledButton.icon(
            key: const Key('request-open-prestation'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: () => widget.onOpenPrestation(context, r.prestationId!),
            icon: const Icon(Icons.assignment_turned_in_outlined),
            label: Text(Strings.t('requests.detail.openPrestation')),
          ),
        ),
      if (open)
        Padding(
          padding: const EdgeInsets.only(bottom: 12),
          child: Row(children: [
            Expanded(
              child: OutlinedButton(
                key: const Key('request-extend'),
                onPressed: _busy ? null : _extend,
                child: Text(Strings.t('requests.detail.extend')),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: OutlinedButton(
                key: const Key('request-close'),
                style: OutlinedButton.styleFrom(foregroundColor: AppColors.danger),
                onPressed: _busy ? null : _close,
                child: Text(Strings.t('requests.detail.close')),
              ),
            ),
          ]),
        ),
      Row(children: [
        Expanded(child: Text(Strings.t('requests.detail.proposals'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800))),
        ChoiceChip(
          key: const Key('proposals-sort-price'),
          label: Text(Strings.t('requests.detail.sortPrice')),
          selected: _sort == 'price',
          onSelected: (_) => _sortBy('price'),
        ),
        const SizedBox(width: 6),
        ChoiceChip(
          key: const Key('proposals-sort-rating'),
          label: Text(Strings.t('requests.detail.sortRating')),
          selected: _sort == 'rating',
          onSelected: (_) => _sortBy('rating'),
        ),
      ]),
      const SizedBox(height: 10),
      if (lines.isEmpty)
        InfoBox(open
            ? Strings.t('requests.detail.noProposal', params: {'date': formatDateTime(r.expiresAt.toLocal())})
            : Strings.t('requests.detail.noProposalClosed')),
      for (final line in lines)
        _ProposalCard(
          line: line,
          canDecide: open && line.proposal.status == ProposalStatus.active && !_busy,
          onReject: () => _reject(line),
          onSelect: () => _select(line),
        ),
    ]);
  }
}

class _ProposalCard extends StatelessWidget {
  const _ProposalCard({required this.line, required this.canDecide, required this.onReject, required this.onSelect});
  final ReceivedProposal line;
  final bool canDecide;
  final VoidCallback onReject;
  final VoidCallback onSelect;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final p = line.proposal;
    final who = line.provider;
    final rating = who?.rating;
    return OrderCard(
      key: Key('proposal-${p.id}'),
      title: who?.businessName ?? '—',
      trailing: p.status == ProposalStatus.active ? null : ProposalStatusPill(p.status),
      children: [
        Text(
          [
            rating == null || who!.reviewCount == 0
                ? Strings.t('requests.detail.newProvider')
                : Strings.t('requests.detail.rating', params: {'rating': rating.toStringAsFixed(1).replaceAll('.', ','), 'count': who.reviewCount}),
            if (who?.place != null) who!.place!,
          ].join(' · '),
          style: t.bodyMedium?.copyWith(color: AppColors.muted),
        ),
        const SizedBox(height: 6),
        KeyValueRow(Strings.t('requests.detail.price'), p.price.format(), strong: true),
        KeyValueRow(Strings.t('requests.detail.deposit'), p.deposit?.format() ?? Strings.t('requests.detail.noDeposit')),
        DepositQuote(quote: p.quote, hasDeposit: p.deposit != null, isClient: true),
        if (p.delay != null) KeyValueRow(Strings.t('requests.detail.delay'), p.delay!),
        if (p.startDate != null) KeyValueRow(Strings.t('requests.detail.start'), formatDateTime(p.startDate!.toLocal())),
        if (p.conditions != null) ...[
          const SizedBox(height: 4),
          Text(Strings.t('requests.detail.conditions'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
          Text(p.conditions!, style: t.bodyLarge),
        ],
        if (p.reason != null) ...[
          const SizedBox(height: 4),
          Text(Strings.t('requests.detail.reason', params: {'reason': p.reason!}), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
        ],
        if (canDecide) ...[
          const SizedBox(height: 10),
          Row(children: [
            Expanded(
              child: OutlinedButton(
                key: Key('proposal-reject-${p.id}'),
                onPressed: onReject,
                child: Text(Strings.t('requests.detail.reject')),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: FilledButton(
                key: Key('proposal-select-${p.id}'),
                onPressed: onSelect,
                child: Text(Strings.t('requests.detail.select')),
              ),
            ),
          ]),
        ],
      ],
    );
  }
}
