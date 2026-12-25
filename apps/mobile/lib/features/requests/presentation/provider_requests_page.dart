import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/api/load_state.dart';
import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../orders/presentation/order_widgets.dart';
import '../../orders/presentation/quote_widgets.dart';
import '../data/request_repository.dart';
import '../domain/request_models.dart';
import 'proposal_sheet.dart';
import 'request_widgets.dart';

/// "Demandes" tab of the provider (voie B): the open requests of their services
/// that their coverage reaches (EP-043) and their own proposals (EP-047).
class ProviderRequestsPage extends StatefulWidget {
  const ProviderRequestsPage({super.key, required this.requests, required this.onOpenPrestation, this.now = DateTime.now});

  final RequestRepository requests;
  final Future<void> Function(BuildContext context, String prestationId) onOpenPrestation;
  final DateTime Function() now;

  @override
  State<ProviderRequestsPage> createState() => _ProviderRequestsPageState();
}

class _ProviderRequestsPageState extends State<ProviderRequestsPage> {
  LoadState<List<ServiceRequest>> _feed = const LoadState.loading();
  LoadState<List<Proposal>> _mine = const LoadState.loading();
  int _generation = 0;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final gen = ++_generation;
    setState(() {
      _feed = const LoadState.loading();
      _mine = const LoadState.loading();
    });
    Future<LoadState<T>> run<T>(Future<T> Function() f) async {
      try {
        return LoadState.data(await f());
      } catch (e) {
        return LoadState.failed(ApiFailure.from(e));
      }
    }

    final feed = await run(widget.requests.feed);
    final mine = await run(widget.requests.myProposals);
    if (!mounted || gen != _generation) return;
    setState(() {
      _feed = feed;
      _mine = mine;
    });
  }

  Future<void> _open(String requestId) async {
    await Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) => ProviderRequestPage(
        requests: widget.requests,
        requestId: requestId,
        onOpenPrestation: widget.onOpenPrestation,
        now: widget.now,
      ),
    ));
    if (mounted) await _load();
  }

  Widget _state<T>(LoadState<List<T>> state, String empty, Widget Function(T row) tile, {String? intro}) {
    if (state.isLoading) return const Center(child: CircularProgressIndicator());
    if (state.hasFailed) {
      final f = state.failure!;
      return RequestsMessage(
        icon: Icons.cloud_off,
        text: '${Strings.t('requests.error')} ${Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds)}',
        action: FilledButton(onPressed: _load, child: Text(Strings.t('common.retry'))),
      );
    }
    final rows = state.data!;
    return RefreshIndicator(
      onRefresh: _load,
      child: rows.isEmpty
          ? ListView(children: [RequestsMessage(icon: Icons.search_off, text: empty)])
          : ListView(padding: const EdgeInsets.all(16), children: [
              if (intro != null)
                Padding(
                  padding: const EdgeInsets.only(bottom: 12),
                  child: Text(intro, style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: AppColors.muted)),
                ),
              for (final (i, row) in rows.indexed) ...[
                if (i > 0) const SizedBox(height: 12),
                tile(row),
              ],
            ]),
    );
  }

  @override
  Widget build(BuildContext context) => DefaultTabController(
        length: 2,
        child: Scaffold(
          backgroundColor: AppColors.background,
          appBar: AppBar(
            title: Text(Strings.t('requests.provider.title')),
            bottom: TabBar(tabs: [
              Tab(key: const Key('requests-tab-feed'), text: Strings.t('requests.provider.feedTab')),
              Tab(key: const Key('requests-tab-mine'), text: Strings.t('requests.provider.mineTab')),
            ]),
          ),
          body: TabBarView(children: [
            _state<ServiceRequest>(
              _feed,
              Strings.t('requests.provider.feedEmpty'),
              (r) => RequestTile(
                request: r,
                onTap: () => _open(r.id),
                badge: r.myProposalStatus == null ? null : Pill(Strings.t('requests.provider.alreadyProposed'), proposedStyle),
              ),
              intro: Strings.t('requests.provider.feedIntro'),
            ),
            _state<Proposal>(_mine, Strings.t('requests.provider.mineEmpty'), (p) => _ProposalTile(proposal: p, onTap: () => _open(p.requestId))),
          ]),
        ),
      );
}

class _ProposalTile extends StatelessWidget {
  const _ProposalTile({required this.proposal, required this.onTap});
  final Proposal proposal;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final p = proposal;
    return Material(
      color: AppColors.surface,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14), side: const BorderSide(color: AppColors.border)),
      child: InkWell(
        key: Key('my-proposal-${p.id}'),
        borderRadius: BorderRadius.circular(14),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Row(children: [
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(p.requestTitle, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
                const SizedBox(height: 2),
                Text(p.price.format(), style: t.bodyMedium?.copyWith(fontWeight: FontWeight.w600)),
                Text(formatDateTime(p.createdAt.toLocal()), style: t.bodySmall?.copyWith(color: AppColors.muted)),
              ]),
            ),
            ProposalStatusPill(p.status),
          ]),
        ),
      ),
    );
  }
}

/// A request seen by a provider (EP-040, never the client's identity) and their
/// proposal: send (EP-044), change (EP-045) or withdraw it (EP-046).
class ProviderRequestPage extends StatefulWidget {
  const ProviderRequestPage({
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
  State<ProviderRequestPage> createState() => _ProviderRequestPageState();
}

class _ProviderRequestPageState extends State<ProviderRequestPage> {
  ServiceRequest? _request;
  Proposal? _mine;
  ApiFailure? _failure;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _failure = null);
    try {
      final r = await widget.requests.getRequest(widget.requestId);
      Proposal? mine;
      if (r.myProposalId != null) {
        final all = await widget.requests.myProposals();
        for (final p in all) {
          if (p.id == r.myProposalId) mine = p;
        }
      }
      if (!mounted) return;
      setState(() {
        _request = r;
        _mine = mine;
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

  Future<ProposalInput?> _sheet(ServiceRequest r, Proposal? current) => showModalBottomSheet<ProposalInput>(
        context: context,
        isScrollControlled: true,
        showDragHandle: true,
        builder: (_) => ProposalSheet(currency: r.currency, current: current, now: widget.now),
      );

  Future<void> _propose(ServiceRequest r) async {
    final input = await _sheet(r, null);
    if (input == null || !mounted) return;
    await _do(() async {
      await widget.requests.propose(r.id, input);
      if (mounted) showDone(context, Strings.t('requests.provider.proposed'));
    });
  }

  Future<void> _edit(ServiceRequest r, Proposal p) async {
    final input = await _sheet(r, p);
    if (input == null || !mounted) return;
    await _do(() async {
      await widget.requests.updateProposal(p.id, input);
      if (mounted) showDone(context, Strings.t('requests.provider.updated'));
    });
  }

  Future<void> _withdraw(Proposal p) async {
    final yes = await confirmAction(context,
        text: Strings.t('requests.provider.withdrawConfirm'),
        yes: Strings.t('requests.provider.withdrawYes'),
        no: Strings.t('requests.detail.keep'),
        yesKey: const Key('proposal-withdraw-confirm'));
    if (!yes || !mounted) return;
    await _do(() async {
      await widget.requests.withdraw(p.id);
      if (mounted) showDone(context, Strings.t('requests.provider.withdrawn'));
    });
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
    final p = _mine;
    final full = r.proposalCount >= r.maxProposals && r.maxProposals > 0;
    return ListView(padding: const EdgeInsets.all(16), children: [
      OrderCard(title: r.title, trailing: RequestStatusPill(r.status), children: [
        Text(r.description, style: t.bodyLarge),
        const SizedBox(height: 8),
        ...requestFacts(r),
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 5),
          child: Text(Strings.t('requests.count', params: {'count': r.proposalCount, 'max': r.maxProposals}),
              style: t.bodyLarge?.copyWith(color: AppColors.muted)),
        ),
        if (open)
          Text(Strings.t('requests.expires', params: {'date': formatDateTime(r.expiresAt.toLocal())}),
              style: t.bodyMedium?.copyWith(color: AppColors.primary)),
      ]),
      if (p == null) ...[
        InfoBox(Strings.t('requests.provider.privacy')),
        if (!open)
          InfoBox(Strings.t('requests.provider.closedInfo'), warning: true)
        else if (full)
          InfoBox(Strings.t('requests.provider.full'), warning: true)
        else
          FilledButton.icon(
            key: const Key('proposal-create'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _busy ? null : () => _propose(r),
            icon: const Icon(Icons.send_outlined),
            label: Text(Strings.t('requests.provider.propose')),
          ),
      ] else
        OrderCard(title: Strings.t('requests.provider.yourProposal'), trailing: ProposalStatusPill(p.status), children: [
          KeyValueRow(Strings.t('requests.detail.price'), p.price.format(), strong: true),
          KeyValueRow(Strings.t('requests.detail.deposit'), p.deposit?.format() ?? Strings.t('requests.detail.noDeposit')),
          if (p.quote != null) QuoteDetails(p.quote!, title: Strings.t('quote.included')),
          if (p.delay != null) KeyValueRow(Strings.t('requests.detail.delay'), p.delay!),
          if (p.startDate != null) KeyValueRow(Strings.t('requests.detail.start'), formatDateTime(p.startDate!.toLocal())),
          if (p.conditions != null) ...[
            const SizedBox(height: 4),
            Text(Strings.t('requests.detail.conditions'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
            Text(p.conditions!, style: t.bodyLarge),
          ],
          const SizedBox(height: 8),
          if (p.status == ProposalStatus.withdrawn) InfoBox(Strings.t('requests.provider.withdrawnInfo')),
          if (p.status == ProposalStatus.notSelected) ...[
            InfoBox(Strings.t('requests.provider.notSelectedInfo')),
            if (p.reason != null) Text(Strings.t('requests.detail.reason', params: {'reason': p.reason!})),
          ],
          if (p.status == ProposalStatus.selected) ...[
            InfoBox(Strings.t('requests.provider.selectedInfo')),
            if (p.prestationId != null)
              FilledButton.icon(
                key: const Key('proposal-open-prestation'),
                style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
                onPressed: () => widget.onOpenPrestation(context, p.prestationId!),
                icon: const Icon(Icons.assignment_turned_in_outlined),
                label: Text(Strings.t('requests.detail.openPrestation')),
              ),
          ],
          if (p.status == ProposalStatus.active && open)
            Row(children: [
              Expanded(
                child: OutlinedButton(
                  key: const Key('proposal-withdraw'),
                  style: OutlinedButton.styleFrom(foregroundColor: AppColors.danger),
                  onPressed: _busy ? null : () => _withdraw(p),
                  child: Text(Strings.t('requests.provider.withdraw')),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: FilledButton(
                  key: const Key('proposal-edit'),
                  onPressed: _busy ? null : () => _edit(r, p),
                  child: Text(Strings.t('requests.provider.edit')),
                ),
              ),
            ]),
        ]),
    ]);
  }
}
