import 'package:flutter/material.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/l10n/strings.dart';
import '../../../core/theme/app_colors.dart';
import '../../../shared/widgets/form_section.dart';
import '../data/delivery_repository.dart';
import '../domain/delivery_models.dart';
import 'delivery_widgets.dart';

/// Which list of the courier: the deliveries to take (EP-099) or theirs (EP-128).
enum CourierList { available, mine }

/// A courier tab. Opening a delivery shows its detail; the list reloads on return.
class CourierDeliveriesPage extends StatefulWidget {
  const CourierDeliveriesPage({super.key, required this.deliveries, required this.list, required this.onOpen});

  final DeliveryRepository deliveries;
  final CourierList list;

  /// Opens the detail; completes when the courier comes back.
  final Future<void> Function(BuildContext context, Delivery delivery) onOpen;

  @override
  State<CourierDeliveriesPage> createState() => _CourierDeliveriesPageState();
}

class _CourierDeliveriesPageState extends State<CourierDeliveriesPage> {
  List<Delivery>? _items;
  ApiFailure? _failure;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _failure = null);
    try {
      final items = widget.list == CourierList.available ? await widget.deliveries.available() : await widget.deliveries.mine();
      if (mounted) setState(() => _items = items);
    } catch (e) {
      if (mounted) setState(() => _failure = ApiFailure.from(e));
    }
  }

  Future<void> _open(Delivery d) async {
    await widget.onOpen(context, d);
    if (mounted) await _load();
  }

  @override
  Widget build(BuildContext context) {
    final t = Theme.of(context).textTheme;
    final key = widget.list.name;
    final items = _items;
    Widget body;
    if (_failure != null) {
      body = Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Text(Strings.error(_failure!.code, retryAfterSeconds: _failure!.retryAfterSeconds), textAlign: TextAlign.center),
            const SizedBox(height: 12),
            OutlinedButton(onPressed: _load, child: Text(Strings.t('common.retry'))),
          ]),
        ),
      );
    } else if (items == null) {
      body = Center(child: Semantics(label: Strings.t('common.loading'), child: const CircularProgressIndicator()));
    } else {
      body = RefreshIndicator(
        onRefresh: _load,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          Text(Strings.t('deliveries.$key.intro'), style: t.bodyMedium?.copyWith(color: AppColors.muted)),
          const SizedBox(height: 12),
          if (items.isEmpty)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 32),
              child: Column(children: [
                const Icon(Icons.delivery_dining_outlined, size: 48, color: AppColors.muted),
                const SizedBox(height: 8),
                Text(Strings.t('deliveries.$key.empty'), textAlign: TextAlign.center, style: t.bodyLarge),
              ]),
            ),
          for (final d in items) DeliveryTile(delivery: d, onTap: () => _open(d)),
          if (widget.list == CourierList.available && items.isNotEmpty)
            TipBox(title: Strings.t('deliveries.available.tipTitle'), text: Strings.t('deliveries.available.tipText')),
        ]),
      );
    }
    return Scaffold(
      backgroundColor: AppColors.background,
      appBar: AppBar(
        title: Text(Strings.t('deliveries.$key.title')),
        actions: [IconButton(tooltip: Strings.t('common.refresh'), onPressed: _load, icon: const Icon(Icons.refresh))],
      ),
      body: body,
    );
  }
}
