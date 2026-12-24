import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/api/load_state.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../messages/presentation/conversation_page.dart';
import '../data/order_repository.dart';
import '../domain/order_models.dart';
import 'status_ui.dart';

/// "Commandes" tab of both roles: the orders (EP-116) and the prestations
/// (EP-065) where the user plays [role] (`client` or `provider`).
class OrdersPage extends StatefulWidget {
  const OrdersPage({super.key, required this.orders, required this.role, required this.onOpen});

  final OrderRepository orders;
  final String role;

  /// Opens an order (EP-117) or a prestation (EP-066); returns when the user comes back.
  final Future<void> Function(OrderSummary row) onOpen;

  @override
  State<OrdersPage> createState() => _OrdersPageState();
}

class _OrdersPageState extends State<OrdersPage> {
  LoadState<List<OrderSummary>> _orders = const LoadState.loading();
  LoadState<List<OrderSummary>> _prestations = const LoadState.loading();
  int _generation = 0;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final gen = ++_generation;
    setState(() {
      _orders = const LoadState.loading();
      _prestations = const LoadState.loading();
    });
    await Future.wait([
      _run(() async => (await widget.orders.listOrders(role: widget.role, limit: 50)).items, (s) => _orders = s, gen),
      _run(() async => (await widget.orders.listMine(role: widget.role, limit: 50)).items, (s) => _prestations = s, gen),
    ]);
  }

  Future<void> _run(Future<List<OrderSummary>> Function() load, void Function(LoadState<List<OrderSummary>>) set, int gen) async {
    LoadState<List<OrderSummary>> state;
    try {
      state = LoadState.data(await load());
    } catch (e) {
      state = LoadState.failed(ApiFailure.from(e));
    }
    if (mounted && gen == _generation) setState(() => set(state));
  }

  Future<void> _open(OrderSummary row) async {
    await widget.onOpen(row);
    if (mounted) await _load();
  }

  @override
  Widget build(BuildContext context) {
    final provider = widget.role == 'provider';
    return DefaultTabController(
      length: 2,
      child: Scaffold(
        backgroundColor: AppColors.background,
        appBar: AppBar(
          title: Text(Strings.t('orders.list.title')),
          bottom: TabBar(tabs: [
            Tab(key: const Key('orders-tab-orders'), text: Strings.t('orders.list.ordersTab')),
            Tab(key: const Key('orders-tab-prestations'), text: Strings.t('orders.list.prestationsTab')),
          ]),
        ),
        body: TabBarView(children: [
          _List(
            state: _orders,
            empty: Strings.t(provider ? 'orders.list.emptyProviderOrders' : 'orders.list.emptyClientOrders'),
            provider: provider,
            onRefresh: _load,
            onOpen: _open,
          ),
          _List(
            state: _prestations,
            empty: Strings.t('orders.list.emptyPrestations'),
            provider: provider,
            onRefresh: _load,
            onOpen: _open,
          ),
        ]),
      ),
    );
  }
}

class _List extends StatelessWidget {
  const _List({required this.state, required this.empty, required this.provider, required this.onRefresh, required this.onOpen});
  final LoadState<List<OrderSummary>> state;
  final String empty;
  final bool provider;
  final Future<void> Function() onRefresh;
  final void Function(OrderSummary row) onOpen;

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    if (state.isLoading) return const Center(child: CircularProgressIndicator());
    if (state.hasFailed) {
      final f = state.failure!;
      return _Message(
        icon: Icons.cloud_off,
        text: '${Strings.t('orders.list.error')} ${Strings.error(f.code, retryAfterSeconds: f.retryAfterSeconds)}',
        action: FilledButton(onPressed: onRefresh, child: Text(Strings.t('common.retry'))),
      );
    }
    final rows = state.data!;
    return RefreshIndicator(
      onRefresh: onRefresh,
      child: rows.isEmpty
          ? ListView(children: [_Message(icon: Icons.inbox_outlined, text: empty)])
          : ListView.separated(
              padding: const EdgeInsets.all(16),
              itemCount: rows.length,
              separatorBuilder: (_, __) => const SizedBox(height: 10),
              itemBuilder: (context, i) {
                final r = rows[i];
                final who = r.counterpartName;
                return Material(
                  color: AppColors.surface,
                  shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.circular(14),
                    side: const BorderSide(color: AppColors.border),
                  ),
                  child: InkWell(
                    key: Key('row-${r.id}'),
                    borderRadius: BorderRadius.circular(14),
                    onTap: () => onOpen(r),
                    child: Padding(
                      padding: const EdgeInsets.all(14),
                      child: Row(children: [
                        Expanded(
                          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                            Text(r.title, style: t.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
                            const SizedBox(height: 2),
                            Text(r.reference, style: t.bodySmall?.copyWith(color: AppColors.primary)),
                            if (who != null && who.isNotEmpty)
                              Text(Strings.t(provider ? 'orders.list.client' : 'orders.list.provider', params: {'name': who}),
                                  style: t.bodyMedium?.copyWith(color: AppColors.muted)),
                            if (r.total != null && r.total!.amount > 0)
                              Text(r.total!.format(), style: t.bodyMedium?.copyWith(fontWeight: FontWeight.w600)),
                          ]),
                        ),
                        Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
                          StatusPill(r.status),
                          if (r.unreadMessages > 0) ...[const SizedBox(height: 8), UnreadBadge(r.unreadMessages)],
                        ]),
                      ]),
                    ),
                  ),
                );
              },
            ),
    );
  }
}

class _Message extends StatelessWidget {
  const _Message({required this.icon, required this.text, this.action});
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
