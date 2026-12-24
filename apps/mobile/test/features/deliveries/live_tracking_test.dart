import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:servnova_mobile/core/api/api_exception.dart';
import 'package:servnova_mobile/core/l10n/strings.dart';
import 'package:servnova_mobile/core/location/position_source.dart';
import 'package:servnova_mobile/features/deliveries/data/delivery_repository.dart';
import 'package:servnova_mobile/features/deliveries/domain/delivery_models.dart';
import 'package:servnova_mobile/features/deliveries/domain/tracking_models.dart';
import 'package:servnova_mobile/features/deliveries/presentation/delivery_detail_page.dart';
import 'package:servnova_mobile/features/deliveries/presentation/live_tracking_page.dart';
import 'package:servnova_mobile/features/deliveries/presentation/position_sharing.dart';

import '../../support/snap.dart';
import '../orders/order_screens_test.dart' show pump;
import '../provider/http_repositories_test.dart' show apiWith, json;

class StubSource implements PositionSource {
  PositionAccess access = PositionAccess.granted;
  GeoFix? now = const GeoFix(lat: -4.27, lng: 15.26, accuracy: 9);
  final stream = StreamController<GeoFix>.broadcast();
  int asked = 0;

  @override
  Future<PositionAccess> requestAccess() async => access;

  @override
  Stream<GeoFix> watch({required Duration interval, required String notificationTitle, required String notificationText}) => stream.stream;

  @override
  Future<GeoFix?> current() async {
    asked++;
    return now;
  }
}

/// A repository whose sending or reading can fail.
class FlakyDeliveries extends FakeDeliveryRepository {
  Object? failure;

  @override
  Future<Duration> sharePosition(String id, GeoFix fix) async {
    if (failure != null) throw failure!;
    return super.sharePosition(id, fix);
  }

  int reads = 0;

  @override
  Future<CourierTracking> track(String prestationId) async {
    reads++;
    if (failure != null) throw failure!;
    return super.track(prestationId);
  }
}

void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    await Strings.load();
  });

  test('the HTTP repository calls EP-132 to EP-134', () async {
    final log = <http.Request>[];
    final repo = HttpDeliveryRepository(apiWith((r) async {
      if (r.method == 'DELETE') return http.Response('', 204);
      if (r.method == 'PUT') return json({'refreshSeconds': 15});
      return json({
        'deliveryId': 'd1',
        'status': 'Ramassee',
        'visible': true,
        'courierName': 'Paul L.',
        'position': {'lat': -4.27, 'lng': 15, 'accuracy': null, 'recordedAt': '2026-12-24T10:00:00Z', 'ageSeconds': 7},
        'pickup': null,
        'dropoff': {'label': 'Bacongo, Brazzaville', 'lat': -4.28, 'lng': 15.25},
        'refreshSeconds': 0,
      });
    }, log));
    expect(await repo.sharePosition('d1', const GeoFix(lat: -4.27, lng: 15.26, accuracy: 9.5)), const Duration(seconds: 15));
    await repo.stopSharing('d1');
    final t = await repo.track('p1');
    expect([for (final r in log) '${r.method} ${r.url.path}'],
        ['PUT /api/v1/deliveries/d1/position', 'DELETE /api/v1/deliveries/d1/position', 'GET /api/v1/prestations/p1/delivery/position']);
    expect(log.first.body, '{"lat":-4.27,"lng":15.26,"accuracy":9.5}');
    expect((t.status, t.position!.lng, t.position!.ageSeconds, t.pickup), (DeliveryStatus.pickedUp, 15.0, 7, null));
    expect(t.refresh, const Duration(seconds: 3)); // never a tight loop, whatever is configured
  });

  testWidgets('positions go out at the interval, a still phone is asked again, a stop erases', (tester) async {
    final repo = FlakyDeliveries();
    final source = StubSource();
    final sharing = PositionSharing(deliveries: repo, source: source);
    expect(await sharing.start('d1'), PositionAccess.granted);
    await tester.pump();
    expect((repo.shared.length, source.asked), (1, 1));

    source.stream.add(const GeoFix(lat: -4.28, lng: 15.27));
    await tester.pump(const Duration(seconds: 5));
    expect(repo.shared, hasLength(1)); // not before the interval
    await tester.pump(const Duration(seconds: 5));
    expect((repo.shared.last.lat, source.asked), (-4.28, 1));
    await tester.pump(const Duration(seconds: 10));
    expect((repo.shared.length, source.asked), (3, 2));

    // The network fails, then comes back.
    repo.failure = const NetworkException();
    await tester.pump(const Duration(seconds: 10));
    expect((sharing.interrupted, sharing.isSharing('d1')), (true, true));
    repo.failure = null;
    await tester.pump(const Duration(seconds: 10));
    expect((sharing.interrupted, repo.shared.length), (false, 4));

    await sharing.stopAll();
    expect((sharing.isSharing('d1'), repo.stops, source.stream.hasListener), (false, 1, false));
    await tester.pump(const Duration(minutes: 1));
    expect(repo.shared, hasLength(4));
  });

  testWidgets('a refusal of the server ends the sharing', (tester) async {
    final repo = FlakyDeliveries()..failure = const ApiException(status: 409, code: 'INVALID_TRANSITION');
    final sharing = PositionSharing(deliveries: repo, source: StubSource());
    await sharing.start('d1');
    await tester.pump();
    expect((sharing.isSharing('d1'), repo.stops), (false, 0));
  });

  testWidgets('the courier shares by choice, and the arrival ends it', (tester) async {
    final repo = FakeDeliveryRepository();
    final source = StubSource()..access = PositionAccess.denied;
    final sharing = PositionSharing(deliveries: repo, source: source);
    await pump(tester, DeliveryDetailPage(deliveries: repo, delivery: (await repo.available()).single, sharing: sharing));
    expect(find.byKey(const Key('sharing-card')), findsNothing);
    await tester.tap(find.byKey(const Key('delivery-action-awaitingCourier')));
    await tester.pumpAndSettle();
    expect(repo.shared, isEmpty); // taking the delivery shares nothing

    await tester.tap(find.byKey(const Key('sharing-start')));
    await tester.pumpAndSettle();
    expect(find.text(Strings.t('deliveries.sharing.denied')), findsOneWidget);
    expect(repo.shared, isEmpty);

    source.access = PositionAccess.granted;
    await tester.tap(find.byKey(const Key('sharing-start')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('sharing-stop')), findsOneWidget);
    expect(repo.shared, hasLength(1));
    await snap(tester, 'livreur-partage-position');

    for (final step in ['claimed', 'pickedUp']) {
      await tester.ensureVisible(find.byKey(Key('delivery-action-$step')));
      await tester.tap(find.byKey(Key('delivery-action-$step')));
      await tester.pumpAndSettle();
    }
    expect(sharing.isSharing('d1'), isFalse);
    expect(find.byKey(const Key('sharing-card')), findsNothing);
  });

  Future<void> open(WidgetTester tester, FakeDeliveryRepository repo, {bool asSeller = false}) async {
    await tester.pumpWidget(MaterialApp(home: LiveTrackingPage(deliveries: repo, prestationId: 'p1', asSeller: asSeller, showTiles: false)));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 100));
  }

  String text(WidgetTester tester, String key) => tester.widget<Text>(find.byKey(Key(key))).data!;

  testWidgets('the client sees the courier move, the age of the position, then the arrival', (tester) async {
    final repo = FlakyDeliveries();
    await open(tester, repo);
    expect(find.byKey(const Key('tracking-courier')), findsOneWidget);
    expect(text(tester, 'tracking-title'), Strings.t('deliveries.tracking.toClient'));
    expect(find.textContaining('Bacongo'), findsOneWidget);
    await snap(tester, 'client-suivi-livreur');

    final reads = repo.reads;
    await tester.pump(const Duration(seconds: 10));
    expect(repo.reads, reads + 1);

    // The connection drops: the last position stays, and the page says so.
    repo.failure = const NetworkException();
    await tester.pump(const Duration(seconds: 10));
    await tester.pump();
    expect(text(tester, 'tracking-detail'), Strings.t('deliveries.tracking.offline'));
    expect(find.byKey(const Key('tracking-courier')), findsOneWidget);
    repo.failure = null;

    repo.tracking = const CourierTracking(status: DeliveryStatus.delivered, visible: false, courierName: 'Paul L.');
    await tester.pump(const Duration(seconds: 10));
    await tester.pump();
    expect(text(tester, 'tracking-title'), Strings.t('deliveries.tracking.arrived'));
    expect(find.byKey(const Key('tracking-courier')), findsNothing);
    final last = repo.reads;
    await tester.pump(const Duration(minutes: 1));
    expect(repo.reads, last); // over: no more reading
  });

  testWidgets('nothing shared and an old position are said plainly', (tester) async {
    final repo = FlakyDeliveries()..tracking = const CourierTracking(status: DeliveryStatus.claimed, visible: true);
    await open(tester, repo);
    expect(text(tester, 'tracking-title'), Strings.t('deliveries.tracking.waiting'));
    repo.tracking = const CourierTracking(
        status: DeliveryStatus.claimed, visible: true, position: TrackedPosition(lat: -4.27, lng: 15.26, ageSeconds: 240));
    await tester.pump(const Duration(seconds: 10));
    await tester.pump();
    expect(text(tester, 'tracking-detail'), contains('il y a 4 min'));
    expect(text(tester, 'tracking-detail'), startsWith('Dernière position connue'));
  });

  testWidgets('for the seller the tracking ends at the pickup', (tester) async {
    final repo = FlakyDeliveries()..tracking = const CourierTracking(status: DeliveryStatus.pickedUp, visible: false);
    await open(tester, repo, asSeller: true);
    expect(text(tester, 'tracking-title'), Strings.t('deliveries.tracking.sellerEnded'));
  });
}
