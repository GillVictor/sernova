import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../domain/order_models.dart';

/// Label of an order or prestation status (`orders.status.*`).
String orderStatusLabel(TransactionStatus s) => Strings.t('orders.status.${s.name}');

class OrderStatusStyle {
  const OrderStatusStyle(this.foreground, this.background, this.border);
  final Color foreground;
  final Color background;
  final Color border;
}

/// Colors of the status pill (mockups: amber waits for someone, blue is under
/// way, green went well, red ended badly, grey is closed).
OrderStatusStyle orderStatusStyle(TransactionStatus s) {
  const amber = OrderStatusStyle(Color(0xFFB45309), Color(0xFFFFF7E0), Color(0xFFF6D77A));
  const blue = OrderStatusStyle(AppColors.primary, AppColors.tint, Color(0xFFB9CCF4));
  const green = OrderStatusStyle(AppColors.success, AppColors.successBg, Color(0xFF9ADBC0));
  const grey = OrderStatusStyle(Color(0xFF475569), Color(0xFFF1F5F9), Color(0xFFCBD5E1));
  const red = OrderStatusStyle(AppColors.danger, Color(0xFFFDECEF), Color(0xFFF5B5C1));
  return switch (s) {
    TransactionStatus.pending || TransactionStatus.awaitingTerms || TransactionStatus.completed => amber,
    TransactionStatus.scheduled || TransactionStatus.inProgress => blue,
    TransactionStatus.accepted || TransactionStatus.validated => green,
    TransactionStatus.cancelled || TransactionStatus.revoked || TransactionStatus.disputed => red,
    TransactionStatus.expired || TransactionStatus.unknown => grey,
  };
}

/// The rounded status pill of the lists and detail screens.
class StatusPill extends StatelessWidget {
  const StatusPill(this.status, {super.key});
  final TransactionStatus status;

  @override
  Widget build(BuildContext context) {
    final style = orderStatusStyle(status);
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
      decoration: BoxDecoration(
        color: style.background,
        borderRadius: BorderRadius.circular(20),
        border: Border.all(color: style.border),
      ),
      child: Text(orderStatusLabel(status),
          style: Theme.of(context).textTheme.labelLarge?.copyWith(color: style.foreground, fontWeight: FontWeight.w700)),
    );
  }
}
