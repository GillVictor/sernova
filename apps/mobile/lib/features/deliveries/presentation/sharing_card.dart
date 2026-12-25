import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/l10n/strings.dart';
import '../../../core/location/position_source.dart';
import '../../../core/theme/app_colors.dart';
import '../../orders/presentation/order_widgets.dart';
import 'position_sharing.dart';

/// "il y a 12 s", "il y a 3 min": the age of a position.
String positionAge(Duration age) {
  final s = age.inSeconds;
  if (s < 5) return Strings.t('deliveries.age.now');
  if (s < 60) return Strings.t('deliveries.age.seconds', params: {'count': s});
  return Strings.t('deliveries.age.minutes', params: {'count': age.inMinutes});
}

/// The courier decides whether the client sees them on a map (D90).
class SharingCard extends StatefulWidget {
  const SharingCard({super.key, required this.sharing, required this.deliveryId});
  final PositionSharing sharing;
  final String deliveryId;

  @override
  State<SharingCard> createState() => _SharingCardState();
}

class _SharingCardState extends State<SharingCard> {
  bool _busy = false;
  String? _problem;

  Future<void> _start() async {
    setState(() {
      _busy = true;
      _problem = null;
    });
    try {
      final access = await widget.sharing.start(widget.deliveryId);
      if (mounted && access != PositionAccess.granted) setState(() => _problem = 'deliveries.sharing.${access.name}');
    } catch (_) {
      if (mounted) setState(() => _problem = 'deliveries.sharing.failed');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _stop() async {
    unawaited(widget.sharing.stop(widget.deliveryId));
    showDone(context, Strings.t('deliveries.sharing.stopped'));
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
        listenable: widget.sharing,
        builder: (context, _) {
          final t = Theme.of(context).textTheme;
          final s = widget.sharing;
          final on = s.isSharing(widget.deliveryId);
          final muted = t.bodyMedium?.copyWith(color: AppColors.muted);
          return OrderCard(
            key: const Key('sharing-card'),
            title: Strings.t('deliveries.sharing.title'),
            trailing: Icon(on ? Icons.my_location : Icons.location_disabled_outlined, color: on ? AppColors.success : AppColors.subtle),
            children: [
              if (!on)
                Text(Strings.t('deliveries.sharing.off'), style: muted)
              else if (s.interrupted)
                Text(Strings.t('deliveries.sharing.interrupted'), style: t.bodyMedium?.copyWith(color: AppColors.warning))
              else if (s.lastSentAt == null)
                Text(Strings.t('deliveries.sharing.starting'), style: muted)
              else
                _Ticking(
                  builder: (_) => Text(
                    Strings.t('deliveries.sharing.sent', params: {'age': positionAge(DateTime.now().difference(s.lastSentAt!))}),
                    style: t.bodyMedium?.copyWith(color: AppColors.success, fontWeight: FontWeight.w600),
                  ),
                ),
              const SizedBox(height: 4),
              Text(Strings.t('deliveries.sharing.privacy'), style: t.bodySmall?.copyWith(color: AppColors.muted)),
              if (_problem != null && !on) ...[
                const SizedBox(height: 8),
                Text(Strings.t(_problem!), key: const Key('sharing-problem'), style: t.bodyMedium?.copyWith(color: AppColors.danger)),
              ],
              const SizedBox(height: 10),
              OutlinedButton.icon(
                key: Key(on ? 'sharing-stop' : 'sharing-start'),
                style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
                onPressed: _busy ? null : (on ? _stop : _start),
                icon: Icon(on ? Icons.stop_circle_outlined : Icons.share_location_outlined),
                label: Text(Strings.t(on ? 'deliveries.sharing.stop' : 'deliveries.sharing.start')),
              ),
            ],
          );
        },
      );
}

/// Rebuilds every second, for an age that grows on the screen.
class _Ticking extends StatefulWidget {
  const _Ticking({required this.builder});
  final WidgetBuilder builder;

  @override
  State<_Ticking> createState() => _TickingState();
}

class _TickingState extends State<_Ticking> {
  late final Timer _timer = Timer.periodic(const Duration(seconds: 1), (_) => setState(() {}));

  @override
  void initState() {
    super.initState();
    _timer; // started now, not at the first read
  }

  @override
  void dispose() {
    _timer.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => widget.builder(context);
}
