import 'package:flutter/material.dart';

import '../../../core/format/date_time.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../orders/presentation/order_widgets.dart';
import '../../orders/presentation/status_ui.dart';
import '../domain/request_models.dart';

const _amber = OrderStatusStyle(AppColors.warning, AppColors.warningBg, AppColors.warningBorder);
const _green = OrderStatusStyle(AppColors.success, AppColors.successBg, AppColors.successBorder);

/// The badge of a feed request the provider already answered.
const proposedStyle = _green;
const _grey = OrderStatusStyle(AppColors.neutral, AppColors.neutralBg, AppColors.neutralBorder);

/// Status of a request, as a pill (amber open as in mockup D13, green
/// assigned, grey ended).
class RequestStatusPill extends StatelessWidget {
  const RequestStatusPill(this.status, {super.key});
  final RequestStatus status;

  @override
  Widget build(BuildContext context) => Pill(
        Strings.t('requests.status.${status.name}'),
        switch (status) {
          RequestStatus.open => _amber,
          RequestStatus.assigned => _green,
          RequestStatus.expired || RequestStatus.closed => _grey,
        },
      );
}

/// Status of a proposal (amber waits for the client, green selected, grey otherwise).
class ProposalStatusPill extends StatelessWidget {
  const ProposalStatusPill(this.status, {super.key});
  final ProposalStatus status;

  @override
  Widget build(BuildContext context) => Pill(
        Strings.t('requests.proposalStatus.${status.name}'),
        switch (status) {
          ProposalStatus.active => _amber,
          ProposalStatus.selected => _green,
          ProposalStatus.notSelected || ProposalStatus.withdrawn => _grey,
        },
      );
}

class Pill extends StatelessWidget {
  const Pill(this.label, this.style, {super.key});
  final String label;
  final OrderStatusStyle style;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
        decoration: BoxDecoration(
          color: style.background,
          borderRadius: BorderRadius.circular(20),
          border: Border.all(color: style.border),
        ),
        child: Text(label, style: Theme.of(context).textTheme.labelLarge?.copyWith(color: style.foreground, fontWeight: FontWeight.w700)),
      );
}

/// The facts of a request shared by both sides: service, place, deadline, budget, expiry.
List<Widget> requestFacts(ServiceRequest r) => [
      if (r.categoryName != null) KeyValueRow(Strings.t('requests.service'), r.categoryName!),
      KeyValueRow(Strings.t('requests.location'), r.location ?? Strings.t('requests.anyPlace')),
      if (r.place != null) KeyValueRow(Strings.t('requests.place.label'), Strings.t('requests.place.${r.place!.wire}')),
      if (r.deadline != null) KeyValueRow(Strings.t('requests.deadline'), formatDate(r.deadline!)),
      if (r.budget != null) KeyValueRow(Strings.t('requests.budget'), r.budget!.format()),
    ];

/// One request in a list (client's requests or provider's feed).
class RequestTile extends StatelessWidget {
  const RequestTile({super.key, required this.request, required this.onTap, this.badge});
  final ServiceRequest request;
  final VoidCallback onTap;
  final Widget? badge;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final r = request;
    final sub = [
      r.categoryName,
      r.location ?? Strings.t('requests.anyPlace'),
      if (r.place != null) Strings.t('requests.place.${r.place!.wire}'),
    ].whereType<String>().join(' · ');
    final strong = t.bodyMedium?.copyWith(color: AppColors.ink, fontWeight: FontWeight.w700);
    final soft = t.bodyMedium?.copyWith(color: AppColors.muted);
    // Mockup D13: title and status, then "service · place", a rule, then the
    // budget and the deadline the client gave.
    return Material(
      color: AppColors.surface,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16), side: const BorderSide(color: AppColors.border)),
      child: InkWell(
        key: Key('request-${r.id}'),
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 14, 16, 14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Expanded(child: Text(r.title, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700))),
              const SizedBox(width: 8),
              badge ?? RequestStatusPill(r.status),
            ]),
            const SizedBox(height: 2),
            Text(sub, style: soft),
            const Padding(padding: EdgeInsets.symmetric(vertical: 10), child: Divider(height: 1)),
            Wrap(spacing: 16, runSpacing: 4, alignment: WrapAlignment.spaceBetween, children: [
              Text.rich(TextSpan(style: soft, children: [
                TextSpan(text: '${Strings.t('requests.tile.budget')} '),
                TextSpan(text: r.budget?.format() ?? Strings.t('requests.tile.none'), style: strong),
              ])),
              Text.rich(TextSpan(style: soft, children: [
                TextSpan(text: '${Strings.t('requests.tile.deadline')} '),
                TextSpan(text: r.deadline == null ? Strings.t('requests.tile.none') : formatDate(r.deadline!.toLocal()), style: strong),
              ])),
            ]),
            const SizedBox(height: 6),
            Text(
              r.status == RequestStatus.open
                  ? '${Strings.t('requests.count', params: {'count': r.proposalCount, 'max': r.maxProposals})} · '
                      '${Strings.t('requests.expires', params: {'date': formatDateTime(r.expiresAt.toLocal())})}'
                  : Strings.t('requests.count', params: {'count': r.proposalCount, 'max': r.maxProposals}),
              style: t.bodySmall?.copyWith(color: AppColors.primary),
            ),
          ]),
        ),
      ),
    );
  }
}

/// Centered message of an empty or failed list, with an optional action.
class RequestsMessage extends StatelessWidget {
  const RequestsMessage({super.key, required this.icon, required this.text, this.action});
  final IconData icon;
  final String text;
  final Widget? action;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.all(32),
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          const SizedBox(height: 40),
          Icon(icon, size: 52, color: AppColors.muted),
          const SizedBox(height: 14),
          Text(text, textAlign: TextAlign.center, style: const TextStyle(color: AppColors.muted)),
          if (action != null) ...[const SizedBox(height: 16), action!],
        ]),
      );
}

/// Asks a yes/no question; true when confirmed.
Future<bool> confirmAction(BuildContext context, {required String text, required String yes, required String no, Key? yesKey}) async =>
    await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        content: Text(text),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: Text(no)),
          FilledButton(key: yesKey, onPressed: () => Navigator.pop(context, true), child: Text(yes)),
        ],
      ),
    ) ==
    true;
