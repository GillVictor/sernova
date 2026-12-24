import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../data/payment_repository.dart';
import '../domain/payment_models.dart';

/// Dashboard card: the launch exemptions and the mandate, or the blocking
/// when a commission is unpaid (D54). Hidden while loading or on failure, so
/// that it never shows an error in the middle of the dashboard.
class CommissionsSummaryCard extends StatefulWidget {
  const CommissionsSummaryCard({super.key, required this.payments, this.onOpen});
  final PaymentRepository payments;
  final VoidCallback? onOpen;

  @override
  State<CommissionsSummaryCard> createState() => _CommissionsSummaryCardState();
}

class _CommissionsSummaryCardState extends State<CommissionsSummaryCard> {
  CommissionsOverview? _o;

  @override
  void initState() {
    super.initState();
    widget.payments.commissions().then((o) {
      if (mounted) setState(() => _o = o);
    }, onError: (_) {});
  }

  @override
  Widget build(BuildContext context) {
    final o = _o;
    if (o == null) return const SizedBox.shrink();
    final t = Theme.of(context).textTheme;
    final blocked = o.blocked;
    final subtitle = blocked
        ? Strings.t('payments.summary.blocked', params: {'amount': o.totalDue.format()})
        : Strings.t('payments.summary.line', params: {
            'used': o.exemptionsUsed.clamp(0, o.exemptionsTotal),
            'total': o.exemptionsTotal,
            'mandate': Strings.t('payments.mandate.status.${o.mandate.status.name}'),
          });
    return Material(
      color: blocked ? const Color(0xFFFFF7E0) : AppColors.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: BorderSide(color: blocked ? const Color(0xFFF6D77A) : AppColors.border),
      ),
      child: ListTile(
        key: const Key('dashboard-commissions'),
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
        onTap: widget.onOpen,
        leading: CircleAvatar(
          backgroundColor: blocked ? const Color(0xFFFFE8A8) : AppColors.iconBubble,
          child: Icon(blocked ? Icons.warning_amber_rounded : Icons.percent, color: blocked ? const Color(0xFF8A4B08) : AppColors.primary),
        ),
        title: Text(Strings.t('payments.summary.title'), style: t.titleMedium?.copyWith(fontWeight: FontWeight.w800)),
        subtitle: Text(subtitle),
        trailing: widget.onOpen == null ? null : const Icon(Icons.chevron_right),
      ),
    );
  }
}
