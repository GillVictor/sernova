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
  const amber = OrderStatusStyle(AppColors.warning, AppColors.warningBg, AppColors.warningBorder);
  const blue = OrderStatusStyle(AppColors.primary, AppColors.tint, AppColors.tintBorder);
  const green = OrderStatusStyle(AppColors.success, AppColors.successBg, AppColors.successBorder);
  const grey = OrderStatusStyle(AppColors.neutral, AppColors.neutralBg, AppColors.neutralBorder);
  const red = OrderStatusStyle(AppColors.danger, AppColors.dangerBg, AppColors.dangerBorder);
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
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 5),
      decoration: BoxDecoration(
        color: style.background,
        borderRadius: BorderRadius.circular(20),
      ),
      child: Text(orderStatusLabel(status),
          style: Theme.of(context).textTheme.labelLarge?.copyWith(color: style.foreground, fontWeight: FontWeight.w600)),
    );
  }
}
