import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/files/picked_file.dart';
import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../../../shared/widgets/sheet_frame.dart';
import '../../closure/data/closure_repository.dart';
import '../../closure/presentation/closure_widgets.dart';
import '../../deliveries/data/delivery_repository.dart';
import '../../deliveries/presentation/prestation_delivery_card.dart';
import '../../messages/data/message_repository.dart';
import '../../messages/presentation/conversation_page.dart';
import '../../payments/data/payment_repository.dart';
import '../../payments/domain/payment_models.dart';
import '../../payments/presentation/payment_page.dart';
import '../../payments/presentation/payment_widgets.dart';
import '../data/order_repository.dart';
import '../domain/order_models.dart';
import '../domain/quote_models.dart';
import 'order_widgets.dart';
import 'quote_widgets.dart';
import 'status_ui.dart';

/// Follow-up of a prestation (EP-066 to EP-069, EP-118 to EP-120; mockups D11
/// and D16): status steps, frozen terms, evidence, history, and the actions
/// the reader's role allows in the current status.
class PrestationPage extends StatefulWidget {
  const PrestationPage({
    super.key,
    required this.orders,
    required this.prestationId,
    this.files,
    this.payments,
    this.deliveries,
    this.closure,
    this.messages,
    this.countryCode = 'CG',
    this.onOpenCommissions,
    this.onOrderAgain,
    this.now = DateTime.now,
    this.disputeWindowHours = 72,
  });

  final OrderRepository orders;
  final String prestationId;

  /// File chooser for evidence files; null hides the "Fichier" choice.
  final FileSource? files;

  /// Direct settlement (lot 4); null hides the payments section.
  final PaymentRepository? payments;

  /// Delivery by ServNova (lot 7); null hides the delivery card.
  final DeliveryRepository? deliveries;

  /// Disputes and reviews (lot 5); null hides them.
  final ClosureRepository? closure;

  /// Conversation with the other party (D89); null hides its card.
  final MessageRepository? messages;
  /// Country of the account: Mobile Money operators of the payments.
  final String countryCode;

  /// Opens "Mes commissions" from a confirmed payment (provider).
  final VoidCallback? onOpenCommissions;

  /// D75: the client orders again after a revocation (a new order linked to
  /// this prestation); null hides the button.
  final Future<void> Function(Prestation prestation)? onOrderAgain;
  final DateTime Function() now;

  /// `delaiContestation`, shown in the provider's hint (the server enforces it).
  final int disputeWindowHours;

  @override
  State<PrestationPage> createState() => _PrestationPageState();
}

class _PrestationPageState extends State<PrestationPage> {
  Prestation? _p;
  List<HistoryLine> _history = const [];
  List<Evidence> _evidence = const [];
  List<Payment> _payments = const [];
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
      final results = await Future.wait([
        widget.orders.getPrestation(widget.prestationId),
        widget.orders.history(widget.prestationId),
        widget.orders.evidence(widget.prestationId),
        widget.payments?.listForPrestation(widget.prestationId) ?? Future.value(const <Payment>[]),
      ]);
      if (!mounted) return;
      setState(() {
        _p = results[0] as Prestation;
        _history = results[1] as List<HistoryLine>;
        _evidence = results[2] as List<Evidence>;
        _payments = results[3] as List<Payment>;
      });
    } catch (e) {
      if (mounted) setState(() => _failure = ApiFailure.from(e));
    }
  }

  Future<void> _act(PrestationAction action) async {
    String? reason;
    if (action.needsReason) {
      reason = await askReason(context, Strings.t(action == PrestationAction.revoke ? 'orders.reason.revokeTitle' : 'orders.reason.refuseTitle'));
      if (reason == null) return;
    }
    if (_busy || !mounted) return;
    setState(() => _busy = true);
    try {
      await widget.orders.act(widget.prestationId, action, reason: reason);
      if (mounted) showDone(context, Strings.t('orders.prestation.done.${action.name}'));
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
      await _load();
    }
  }

  Future<void> _orderAgain(Prestation p) async {
    final open = widget.onOrderAgain;
    if (open == null || _busy) return;
    setState(() => _busy = true);
    try {
      await open(p);
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _openPayment(Payment payment, String title) async {
    final repo = widget.payments;
    if (repo == null) return;
    await Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) =>
          PaymentPage(payments: repo, payment: payment, title: title, countryCode: widget.countryCode, onOpenCommissions: widget.onOpenCommissions),
    ));
    if (mounted) await _load();
  }

  Future<void> _openMessages(Prestation p) async {
    await Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) =>
          ConversationPage(messages: widget.messages!, prestationId: p.id, title: '${p.title} · ${p.reference}', counterpartName: p.counterpartName),
    ));
    if (mounted) await _load();
  }

  Future<void> _addEvidence() async {
    final added = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => EvidenceSheet(orders: widget.orders, prestationId: widget.prestationId, files: widget.files),
    );
    if (added == true && mounted) {
      showDone(context, Strings.t('orders.prestation.done.evidence'));
      await _load();
    }
  }

  Future<void> _sheet(Widget sheet, String done) async {
    final ok = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, showDragHandle: true, builder: (_) => sheet);
    if (ok == true && mounted) {
      showDone(context, Strings.t(done));
      await _load();
    }
  }

  Future<void> _sendQuote(Prestation p) => _sheet(SupplementaryQuoteSheet(orders: widget.orders, prestation: p), 'quote.extra.done.send');

  /// EP-141 to EP-143. Accepting commits the client to pay: asked twice.
  Future<void> _actOnQuote(SupplementaryQuote quote, QuoteAction action) async {
    String? reason;
    if (action == QuoteAction.refuse) {
      reason = await askReason(context, Strings.t('quote.extra.refuseTitle'));
      if (reason == null) return;
    } else if (action == QuoteAction.accept) {
      final yes = await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          content: Text(Strings.t('quote.extra.acceptConfirm', params: {'amount': quote.quote.total.format()})),
          actions: [
            TextButton(onPressed: () => Navigator.pop(context, false), child: Text(Strings.t('common.cancel'))),
            FilledButton(
              key: const Key('quote-accept-confirm'),
              onPressed: () => Navigator.pop(context, true),
              child: Text(Strings.t('quote.extra.accept')),
            ),
          ],
        ),
      );
      if (yes != true) return;
    }
    if (_busy || !mounted) return;
    setState(() => _busy = true);
    try {
      await widget.orders.actOnQuote(widget.prestationId, quote.id, action, reason: reason);
      if (mounted) showDone(context, Strings.t('quote.extra.done.${action.name}'));
    } catch (e) {
      if (mounted) showFailure(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
      await _load();
    }
  }

  Future<void> _page(Widget page, String done) async {
    final ok = await Navigator.of(context).push<bool>(MaterialPageRoute(builder: (_) => page));
    if (ok == true && mounted) {
      showDone(context, Strings.t(done));
      await _load();
    }
  }

  String? _counterpart(Prestation p) => p.counterpartName == null
      ? null
      : Strings.t(p.isProvider ? 'orders.list.client' : 'orders.list.provider', params: {'name': p.counterpartName!});

  Future<void> _contest() {
    final p = _p!;
    final left = p.validationDeadline?.difference(widget.now());
    return _page(
      DisputePage(
        closure: widget.closure!,
        prestationId: widget.prestationId,
        files: widget.files,
        header: ClosureHeader(
          title: p.title,
          subtitle: _counterpart(p),
          badge: left == null || left.isNegative ? null : Strings.t('closure.contest.left', params: {'hours': left.inHours}),
        ),
      ),
      'orders.prestation.done.contest',
    );
  }

  Future<void> _addPiece(String disputeId) =>
      _sheet(DisputePieceSheet(closure: widget.closure!, disputeId: disputeId, files: widget.files), 'orders.prestation.done.piece');

  Future<void> _review(Prestation p) => _page(
        ReviewPage(
          closure: widget.closure!,
          prestationId: p.id,
          counterpartName: p.counterpartName,
          header: ClosureHeader(title: p.title, subtitle: _counterpart(p), badge: orderStatusLabel(p.status), badgeStyle: orderStatusStyle(p.status)),
        ),
        'orders.prestation.done.review',
      );

  bool _canContest(Prestation p) => widget.closure != null && p.canContest(widget.now());

  @override
  Widget build(BuildContext context) {
    final p = _p;
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(title: Text(Strings.t('orders.prestation.title'))),
      body: p != null
          ? RefreshIndicator(onRefresh: _load, child: _body(context, p))
          : _failure != null
              ? Center(
                  child: Padding(
                    padding: const EdgeInsets.all(32),
                    child: Column(mainAxisSize: MainAxisSize.min, children: [
                      Text(Strings.error(_failure!.code), textAlign: TextAlign.center),
                      const SizedBox(height: 16),
                      FilledButton(onPressed: _load, child: Text(Strings.t('common.retry'))),
                    ]),
                  ),
                )
              : const Center(child: CircularProgressIndicator()),
      bottomNavigationBar: p == null ? null : _actions(p),
    );
  }

  bool _acceptsEvidence(Prestation p) => switch (p.status) {
        TransactionStatus.scheduled || TransactionStatus.inProgress || TransactionStatus.completed || TransactionStatus.disputed => true,
        _ => false,
      };

  String? _info(Prestation p) {
    String date(DateTime? d) => d == null ? '' : formatDateTime(d);
    return switch (p.status) {
      TransactionStatus.awaitingTerms => Strings.t(
          p.isClient ? 'orders.prestation.info.awaitingTermsClient' : 'orders.prestation.info.awaitingTermsProvider',
          params: {'date': date(p.termsDeadline)}),
      TransactionStatus.scheduled => p.isProvider
          ? Strings.t('orders.prestation.info.scheduledProvider', params: {
              'deposit': (p.terms.deposit?.amount ?? 0) > 0 ? Strings.t('orders.prestation.info.depositNote') : '',
            })
          : Strings.t('orders.prestation.info.scheduledClient'),
      TransactionStatus.inProgress => p.isProvider
          ? Strings.t('orders.prestation.info.inProgressProvider', params: {'hours': widget.disputeWindowHours})
          : Strings.t('orders.prestation.info.inProgressClient'),
      TransactionStatus.disputed => Strings.t('orders.prestation.info.disputed'),
      TransactionStatus.completed => Strings.t(p.isClient ? 'orders.prestation.info.completedClient' : 'orders.prestation.info.completedProvider',
          params: {'date': date(p.validationDeadline)}),
      TransactionStatus.validated => Strings.t('orders.prestation.info.validated'),
      TransactionStatus.revoked when p.resumeProposedAt != null => Strings.t(
          p.isClient ? 'orders.prestation.info.resumeProposedClient' : 'orders.prestation.info.resumeProposedProvider',
          params: {'date': date(p.resumeProposedAt)}),
      TransactionStatus.revoked when p.canOrderAgain && widget.onOrderAgain != null => Strings.t('orders.prestation.info.revokedClient'),
      TransactionStatus.revoked when p.canProposeResume => Strings.t('orders.prestation.info.revokedProvider'),
      TransactionStatus.revoked => Strings.t('orders.prestation.info.revoked'),
      _ => null,
    };
  }

  Widget _body(BuildContext context, Prestation p) {
    final t = Theme.of(context).textTheme;
    final terms = p.terms;
    final info = _info(p);
    return ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 24), children: [
      OrderCard(children: [
        Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(p.title, style: t.titleLarge?.copyWith(fontWeight: FontWeight.w800)),
              Text(
                [
                  p.reference,
                  if (p.counterpartName != null)
                    Strings.t(p.isProvider ? 'orders.list.client' : 'orders.list.provider', params: {'name': p.counterpartName!}),
                ].join(' · '),
                style: t.bodyMedium?.copyWith(color: AppColors.muted),
              ),
            ]),
          ),
          StatusPill(p.status),
        ]),
        const SizedBox(height: 14),
        _Steps(status: p.status),
      ]),
      if (widget.messages != null)
        OrderCard(children: [
          InkWell(
            key: const Key('prestation-messages'),
            onTap: () => _openMessages(p),
            child: Row(children: [
              const Icon(Icons.forum_outlined, color: AppColors.primary),
              const SizedBox(width: 12),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(Strings.t('messages.title'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
                  Text(Strings.t(p.isProvider ? 'messages.withClient' : 'messages.withProvider'),
                      style: t.bodySmall?.copyWith(color: AppColors.muted)),
                ]),
              ),
              UnreadBadge(p.unreadMessages),
              const Icon(Icons.chevron_right, color: AppColors.muted),
            ]),
          ),
        ]),
      // Mockups D16 and D25: a tip for the provider who must bring a proof,
      // the countdown of the automatic validation for the client.
      if (p.status == TransactionStatus.inProgress && p.isProvider)
        TipBox(title: Strings.t('orders.prestation.tip.proofTitle'), text: info!)
      else if (p.status == TransactionStatus.completed && p.isClient && p.validationDeadline != null)
        _Countdown(deadline: p.validationDeadline!, windowHours: widget.disputeWindowHours, now: widget.now())
      else if (info != null)
        InfoBox(info, warning: p.status == TransactionStatus.awaitingTerms && p.isClient),
      OrderCard(
        title: Strings.t('orders.prestation.terms'),
        trailing: Text(Strings.t('orders.prestation.frozen'), style: const TextStyle(color: AppColors.muted)),
        children: [
          KeyValueRow(Strings.t('orders.prestation.price'), terms.price.format(), strong: true),
          if (terms.deposit != null) KeyValueRow(Strings.t('orders.prestation.deposit'), terms.deposit!.format()),
          // A sale lists its articles in the order: no quote is expected there.
          DepositQuote(quote: terms.quote, hasDeposit: (terms.deposit?.amount ?? 0) > 0 && terms.handover == null, isClient: p.isClient),
          if (terms.delay != null && terms.delay!.isNotEmpty) KeyValueRow(Strings.t('orders.prestation.delay'), terms.delay!),
          if (terms.startsAt != null) KeyValueRow(Strings.t('orders.prestation.startsAt'), formatDateTime(terms.startsAt!)),
          if (terms.place != null && terms.place!.isNotEmpty) KeyValueRow(Strings.t('orders.prestation.place'), terms.place!),
          if (terms.deliveryFee != null) KeyValueRow(Strings.t('orders.prestation.deliveryFee'), terms.deliveryFee!.format()),
          if (p.isProvider && terms.commissionRate != null)
            KeyValueRow(
                Strings.t('orders.prestation.commission'), Strings.t('orders.prestation.commissionValue', params: {'rate': terms.commissionRate!})),
          const SizedBox(height: 6),
          Text(terms.description, style: t.bodyLarge),
          const SizedBox(height: 8),
          Text(Strings.t('orders.prestation.frozenNote'), style: t.bodySmall?.copyWith(color: AppColors.muted)),
        ],
      ),
      if (SupplementaryQuotesCard.shows(p))
        SupplementaryQuotesCard(prestation: p, busy: _busy, onSend: () => _sendQuote(p), onAct: _actOnQuote),
      if (p.deliveredByPlatform && widget.deliveries != null)
        PrestationDeliveryCard(prestation: p, delivery: p.delivery, deliveries: widget.deliveries!, onChanged: _load),
      if (p.dispute != null)
        DisputeCard(
          dispute: p.dispute!,
          onAddPiece: widget.closure == null || p.dispute!.role == 'admin' ? null : () => _addPiece(p.dispute!.id),
        ),
      if (p.status == TransactionStatus.validated && p.reviews != null)
        ReviewCard(
          reviews: p.reviews!,
          counterpartName: p.counterpartName,
          onReview: widget.closure == null ? null : () => _review(p),
        ),
      if (p.status == TransactionStatus.inProgress && _canContest(p))
        OrderCard(children: [
          Text(Strings.t('orders.prestation.info.inProgressContest'), style: t.bodyMedium),
          const SizedBox(height: 8),
          OutlinedButton.icon(
            key: const Key('prestation-contest'),
            style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48), foregroundColor: AppColors.danger),
            onPressed: _busy ? null : _contest,
            icon: const Icon(Icons.report_gmailerrorred_outlined),
            label: Text(Strings.t('closure.contest.open')),
          ),
        ]),
      if (widget.payments != null)
        OrderCard(title: Strings.t('payments.section'), children: [
          if (_payments.isEmpty)
            Text(Strings.t(p.terms.price.amount == 0 ? 'payments.noneFree' : 'payments.noneYet'), style: const TextStyle(color: AppColors.muted)),
          for (final pay in _payments) PaymentTile(payment: pay, onTap: () => _openPayment(pay, p.title)),
          const SizedBox(height: 4),
          Text(Strings.t('payments.sectionNote'), style: t.bodySmall?.copyWith(color: AppColors.muted)),
        ]),
      OrderCard(
        title: Strings.t('orders.prestation.evidence'),
        trailing: Text('${_evidence.length}', style: const TextStyle(color: AppColors.muted)),
        children: [
          if (_evidence.isEmpty) Text(Strings.t('orders.prestation.evidenceEmpty'), style: const TextStyle(color: AppColors.muted)),
          for (final e in _evidence) _EvidenceTile(evidence: e),
          if (_acceptsEvidence(p)) ...[
            const SizedBox(height: 8),
            DashedButton(
              key: const Key('prestation-add-evidence'),
              label: Strings.t('orders.prestation.addEvidence'),
              onPressed: _busy ? null : _addEvidence,
            ),
            const SizedBox(height: 4),
            Center(child: Text(Strings.t('orders.prestation.evidenceTypes'), style: t.bodySmall?.copyWith(color: AppColors.muted))),
          ],
        ],
      ),
      if (p.status == TransactionStatus.completed && p.isClient)
        TipBox(title: Strings.t('orders.prestation.tip.validateTitle'), text: Strings.t('orders.prestation.tip.validateText')),
      OrderCard(title: Strings.t('orders.prestation.history'), children: [
        if (_history.isEmpty) Text(Strings.t('orders.prestation.historyEmpty'), style: const TextStyle(color: AppColors.muted)),
        for (final h in _history.reversed)
          Padding(
            padding: const EdgeInsets.symmetric(vertical: 6),
            child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Padding(
                padding: const EdgeInsets.only(top: 5),
                child: Icon(Icons.circle, size: 10, color: h == _history.last ? AppColors.primary : AppColors.muted),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(_event(h.to), style: t.bodyLarge),
                  Text('${formatDateTime(h.at)} · ${Strings.t('orders.prestation.actor.${h.actor}')}',
                      style: t.bodySmall?.copyWith(color: AppColors.muted)),
                  if (h.reason != null && h.reason!.isNotEmpty) Text('« ${h.reason!} »', style: t.bodySmall),
                ]),
              ),
            ]),
          ),
      ]),
    ]);
  }

  String _event(String status) {
    final key = 'orders.prestation.event.$status';
    final text = Strings.t(key);
    return text == key ? status : text;
  }

  Widget? _actions(Prestation p) {
    Widget primary(String key, PrestationAction a) => FilledButton(
          key: Key('prestation-${a.name}'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
          onPressed: _busy ? null : () => _act(a),
          child: Text(Strings.t(key)),
        );
    Widget secondary(String key, PrestationAction a) => OutlinedButton(
          key: Key('prestation-${a.name}'),
          style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(56), shape: const StadiumBorder()),
          onPressed: _busy ? null : () => _act(a),
          child: Text(Strings.t(key)),
        );
    final client = p.isClient;
    final List<Widget> buttons = switch (p.status) {
      TransactionStatus.awaitingTerms when client => [
          secondary('orders.prestation.refuseTerms', PrestationAction.refuseTerms),
          primary('orders.prestation.acceptTerms', PrestationAction.acceptTerms),
        ],
      TransactionStatus.scheduled when !client => [
          secondary('orders.prestation.revoke', PrestationAction.revoke),
          primary('orders.prestation.start', PrestationAction.start),
        ],
      TransactionStatus.inProgress when !client => [
          secondary('orders.prestation.revoke', PrestationAction.revoke),
          primary('orders.prestation.complete', PrestationAction.complete),
        ],
      TransactionStatus.scheduled || TransactionStatus.inProgress => [
          secondary('orders.prestation.revoke', PrestationAction.revoke),
        ],
      TransactionStatus.completed when client => [
          if (_canContest(p))
            OutlinedButton(
              key: const Key('prestation-contest'),
              style:
                  OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(56), shape: const StadiumBorder(), foregroundColor: AppColors.danger),
              onPressed: _busy ? null : _contest,
              child: Text(Strings.t('orders.prestation.contest')),
            ),
          primary('orders.prestation.validate', PrestationAction.validate),
        ],
      TransactionStatus.revoked when p.canOrderAgain && widget.onOrderAgain != null => [
          FilledButton(
            key: const Key('prestation-orderAgain'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
            onPressed: _busy ? null : () => _orderAgain(p),
            child: Text(Strings.t('orders.prestation.orderAgain')),
          ),
        ],
      TransactionStatus.revoked when p.canProposeResume => [
          primary('orders.prestation.proposeResume', PrestationAction.proposeResume),
        ],
      _ => const [],
    };
    if (buttons.isEmpty) return null;
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
        // Two long labels are stacked, the main action on top (mockups D16,
        // D25); short ones stay side by side (D10).
        child: buttons.length > 1 && p.status != TransactionStatus.awaitingTerms
            ? Column(mainAxisSize: MainAxisSize.min, children: [
                for (final (i, b) in buttons.reversed.indexed) ...[
                  if (i > 0) const SizedBox(height: 10),
                  SizedBox(width: double.infinity, child: b),
                ],
              ])
            : Row(children: [
                for (var i = 0; i < buttons.length; i++) ...[
                  if (i > 0) const SizedBox(width: 12),
                  Expanded(flex: i == buttons.length - 1 && buttons.length > 1 ? 2 : 1, child: buttons[i]),
                ],
              ]),
      ),
    );
  }
}

/// Evidence as a bordered row (mockup D16): icon, name, type and time.
class _EvidenceTile extends StatelessWidget {
  const _EvidenceTile({required this.evidence});
  final Evidence evidence;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final e = evidence;
    final hasText = (e.description ?? '').isNotEmpty;
    return Container(
      margin: const EdgeInsets.only(bottom: 8),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(borderRadius: BorderRadius.circular(12), border: Border.all(color: AppColors.border)),
      child: Row(children: [
        Container(
          width: 40,
          height: 40,
          decoration: BoxDecoration(color: AppColors.iconBubble, borderRadius: BorderRadius.circular(10)),
          child: Icon(e.type == EvidenceType.link ? Icons.link : Icons.insert_drive_file_outlined, color: AppColors.primary, size: 22),
        ),
        const SizedBox(width: 12),
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(hasText ? e.description! : e.url ?? Strings.t('orders.evidence.types.${e.type.name}'),
                style: t.titleSmall?.copyWith(fontWeight: FontWeight.w700), maxLines: 2, overflow: TextOverflow.ellipsis),
            if (e.url != null && hasText) Text(e.url!, style: t.bodySmall, maxLines: 1, overflow: TextOverflow.ellipsis),
            Text(
              [
                Strings.t('orders.evidence.types.${e.type.name}'),
                Strings.t('orders.prestation.actor.${e.author}'),
                formatDateTime(e.createdAt),
              ].join(' · '),
              style: t.bodySmall?.copyWith(color: AppColors.muted),
            ),
          ]),
        ),
      ]),
    );
  }
}

/// Time left before the automatic validation, with a bar (mockup D25).
class _Countdown extends StatelessWidget {
  const _Countdown({required this.deadline, required this.windowHours, required this.now});
  final DateTime deadline;
  final int windowHours;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final left = deadline.difference(now);
    final minutes = left.isNegative ? 0 : left.inMinutes;
    final total = windowHours * 60;
    final elapsed = total <= 0 ? 1.0 : (1 - minutes / total).clamp(0.0, 1.0);
    return OrderCard(children: [
      Text(Strings.t('orders.prestation.autoValidateIn'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
      Text(
        Strings.t('orders.prestation.timeLeft', params: {'h': minutes ~/ 60, 'm': minutes % 60}),
        key: const Key('prestation-countdown'),
        style: t.headlineSmall?.copyWith(color: AppColors.primary, fontWeight: FontWeight.w800),
      ),
      const SizedBox(height: 10),
      ClipRRect(
        borderRadius: BorderRadius.circular(4),
        child: LinearProgressIndicator(value: elapsed, minHeight: 6, backgroundColor: AppColors.border, color: AppColors.primary),
      ),
      const SizedBox(height: 10),
      Text(Strings.t('orders.prestation.autoValidateNote', params: {'date': formatDateTime(deadline)}),
          style: t.bodySmall?.copyWith(color: AppColors.muted)),
    ]);
  }
}

/// Steps of the mockup: À valider, Planifiée, En cours, Terminée, Validée.
class _Steps extends StatelessWidget {
  const _Steps({required this.status});
  final TransactionStatus status;

  static const _order = [
    TransactionStatus.awaitingTerms,
    TransactionStatus.scheduled,
    TransactionStatus.inProgress,
    TransactionStatus.completed,
    TransactionStatus.validated,
  ];

  @override
  Widget build(BuildContext context) {
    final reached = _order.indexOf(status == TransactionStatus.disputed ? TransactionStatus.completed : status);
    final t = Theme.of(context).textTheme;
    Widget line(bool on, bool visible) => Expanded(
          child: Container(height: 2, color: visible ? (on ? AppColors.primary : AppColors.border) : Colors.transparent),
        );
    return Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
      for (var i = 0; i < _order.length; i++)
        Expanded(
          child: Column(children: [
            Row(children: [
              // Line from the previous step, then to the next one (D84).
              line(i <= reached, i > 0),
              CircleAvatar(
                radius: 14,
                backgroundColor: i <= reached ? AppColors.primary : AppColors.iconBubble,
                child: i < reached || (i == reached && status == TransactionStatus.validated)
                    ? const Icon(Icons.check, size: 16, color: Colors.white)
                    : Text('${i + 1}',
                        style: t.labelMedium?.copyWith(color: i <= reached ? Colors.white : AppColors.muted, fontWeight: FontWeight.w600)),
              ),
              line(i < reached, i < _order.length - 1),
            ]),
            const SizedBox(height: 6),
            Text(Strings.t('orders.prestation.steps.${_order[i].name}'),
                textAlign: TextAlign.center,
                style: t.labelSmall
                    ?.copyWith(fontWeight: i == reached ? FontWeight.w700 : FontWeight.w500, color: i <= reached ? AppColors.ink : AppColors.muted)),
          ]),
        ),
    ]);
  }
}

/// Adding an evidence (EP-063): an https link, or a file of the user's own.
class EvidenceSheet extends StatefulWidget {
  const EvidenceSheet({super.key, required this.orders, required this.prestationId, this.files});
  final OrderRepository orders;
  final String prestationId;
  final FileSource? files;

  @override
  State<EvidenceSheet> createState() => _EvidenceSheetState();
}

class _EvidenceSheetState extends State<EvidenceSheet> {
  bool _link = true;
  final _url = TextEditingController();
  final _description = TextEditingController();
  EvidenceType _type = EvidenceType.photo;
  PickedFile? _file;
  String? _error;
  bool _sending = false;

  @override
  void dispose() {
    _url.dispose();
    _description.dispose();
    super.dispose();
  }

  Future<void> _pick() async {
    final f = await widget.files?.pick();
    if (f != null && mounted) setState(() => _file = f);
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
      if (_link) {
        await widget.orders.addLinkEvidence(widget.prestationId, url: _url.text, description: _description.text);
      } else {
        await widget.orders.addFileEvidence(widget.prestationId, type: _type, file: _file!, description: _description.text);
      }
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
          title: Strings.t('orders.evidence.title'),
          help: Strings.t('orders.evidence.help'),
          child: ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(20, 0, 20, 20), children: [
            if (widget.files != null)
              SegmentedButton<bool>(
                segments: [
                  ButtonSegment(value: true, label: Text(Strings.t('orders.evidence.link')), icon: const Icon(Icons.link)),
                  ButtonSegment(value: false, label: Text(Strings.t('orders.evidence.file')), icon: const Icon(Icons.attach_file)),
                ],
                selected: {_link},
                onSelectionChanged: (s) => setState(() => _link = s.first),
              ),
            const SizedBox(height: 12),
            if (_link)
              TextField(
                key: const Key('evidence-url'),
                controller: _url,
                keyboardType: TextInputType.url,
                decoration: InputDecoration(labelText: Strings.t('orders.evidence.url')),
              )
            else ...[
              Wrap(spacing: 8, children: [
                for (final t in const [EvidenceType.photo, EvidenceType.document, EvidenceType.deliverable])
                  ChoiceChip(
                    label: Text(Strings.t('orders.evidence.types.${t.name}')),
                    selected: _type == t,
                    onSelected: (_) => setState(() => _type = t),
                  ),
              ]),
              const SizedBox(height: 8),
              OutlinedButton.icon(
                key: const Key('evidence-pick'),
                onPressed: _pick,
                icon: const Icon(Icons.upload_file),
                label: Text(_file?.name ?? Strings.t('orders.evidence.pickFile')),
              ),
            ],
            const SizedBox(height: 10),
            TextField(
              key: const Key('evidence-description'),
              controller: _description,
              maxLength: 300,
              decoration: InputDecoration(labelText: Strings.t('orders.evidence.description')),
            ),
            if (_error != null) InfoBox(_error!, warning: true),
            FilledButton(
              key: const Key('evidence-send'),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
              onPressed: _sending ? null : _send,
              child: Text(Strings.t('orders.evidence.send')),
            ),
          ]),
        ),
      );
}
