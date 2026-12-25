import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/api/parse.dart';
import '../../../core/api/routes.dart';
import '../../../core/format/money.dart';
import '../../../core/location/position_source.dart';
import '../domain/delivery_models.dart';
import '../domain/tracking_models.dart';

/// Delivery by ServNova (lot 7, D78): the courier's side (EP-099 to EP-103,
/// EP-128, EP-124) and the parties' side (EP-097, EP-098).
abstract class DeliveryRepository {
  Future<void> activateCourier(CourierActivation activation); // EP-124

  Future<List<Delivery>> available(); // EP-099

  Future<List<Delivery>> mine(); // EP-128

  Future<Delivery> claim(String id); // EP-100

  Future<Delivery> pickUp(String id); // EP-101

  Future<Delivery> deliver(String id); // EP-102

  /// EP-103: INVALID_CODE (attempts left go down), CODE_LOCKED.
  Future<Delivery> confirm(String id, String code);

  /// EP-097: the handover code, for the client only.
  Future<String> code(String prestationId);

  /// EP-098: the seller says the article is ready to be collected.
  Future<Delivery> ready(String prestationId, {String? pickupNote});

  /// EP-132: sends the courier's position (D90); returns when to send the next.
  Future<Duration> sharePosition(String id, GeoFix fix);

  /// EP-133: stops sharing; the server erases the last position.
  Future<void> stopSharing(String id);

  /// EP-134: where the courier is, for the client (and the seller until the pickup).
  Future<CourierTracking> track(String prestationId);
}

class HttpDeliveryRepository implements DeliveryRepository {
  HttpDeliveryRepository(this._api);
  final ApiClient _api;

  Delivery _delivery(Object? body) => parseBody(() => Delivery.fromJson(body as Map<String, dynamic>));

  @override
  Future<void> activateCourier(CourierActivation activation) async {
    await _api.postJson(ApiRoutes.activateCourier, body: activation.toJson());
  }

  @override
  Future<List<Delivery>> available() async =>
      parseItems(await _api.getJson(ApiRoutes.availableDeliveries, query: const {'limit': '50'}), Delivery.fromJson);

  @override
  Future<List<Delivery>> mine() async => parseItems(await _api.getJson(ApiRoutes.myDeliveries, query: const {'limit': '50'}), Delivery.fromJson);

  @override
  Future<Delivery> claim(String id) async => _delivery(await _api.postJson(ApiRoutes.deliveryAction(id, 'claim')));

  @override
  Future<Delivery> pickUp(String id) async => _delivery(await _api.postJson(ApiRoutes.deliveryAction(id, 'pickup')));

  @override
  Future<Delivery> deliver(String id) async => _delivery(await _api.postJson(ApiRoutes.deliveryAction(id, 'deliver')));

  @override
  Future<Delivery> confirm(String id, String code) async =>
      _delivery(await _api.postJson(ApiRoutes.deliveryAction(id, 'confirm'), body: {'code': code}));

  @override
  Future<String> code(String prestationId) async {
    final body = await _api.getJson(ApiRoutes.deliveryCode(prestationId));
    return parseBody(() => (body as Map<String, dynamic>)['code'] as String);
  }

  @override
  Future<Delivery> ready(String prestationId, {String? pickupNote}) async => _delivery(await _api.postJson(ApiRoutes.prestationReady(prestationId),
      body: {if (pickupNote != null && pickupNote.trim().isNotEmpty) 'pickupNote': pickupNote.trim()}));

  @override
  Future<Duration> sharePosition(String id, GeoFix fix) async {
    final body = await _api.putJson(ApiRoutes.deliveryPosition(id), body: fix.toJson());
    return parseBody(() => refreshDelay((body as Map<String, dynamic>)['refreshSeconds']));
  }

  @override
  Future<void> stopSharing(String id) async {
    await _api.delete(ApiRoutes.deliveryPosition(id));
  }

  @override
  Future<CourierTracking> track(String prestationId) async {
    final body = await _api.getJson(ApiRoutes.deliveryTracking(prestationId));
    return parseBody(() => CourierTracking.fromJson(body as Map<String, dynamic>));
  }
}

/// In-memory deliveries for the fake mode and the widget tests.
class FakeDeliveryRepository implements DeliveryRepository {
  FakeDeliveryRepository({List<Delivery>? deliveries}) : _all = deliveries ?? [_sample()];

  static const handoverCode = '482913';
  final List<Delivery> _all;
  bool courierActive = false;
  CourierActivation? lastActivation;

  static Delivery _sample() => Delivery(
        id: 'd1',
        prestationId: 'p-sale',
        reference: 'PR-2026-000042',
        title: 'Assiettes en céramique',
        status: DeliveryStatus.awaitingCourier,
        role: 'courier',
        pickupPoint: 'Boutique, avenue de la Paix',
        pickupLocation: 'Poto-Poto, Brazzaville',
        dropoffLocation: 'Bacongo, Brazzaville',
        fee: const Money(amount: 1500, currency: 'XAF'),
        expiresAt: DateTime.now().toUtc().add(const Duration(hours: 2)),
        sellerName: 'Démo Plomberie',
        version: 1,
      );

  Delivery _replace(String id, Delivery Function(Delivery d) change) {
    final i = _all.indexWhere((d) => d.id == id);
    if (i < 0) throw const ApiException(status: 404, code: 'NOT_FOUND');
    return _all[i] = change(_all[i]);
  }

  Delivery _with(Delivery d, DeliveryStatus status, {String? dropoff, int? attempts}) => Delivery(
        id: d.id,
        prestationId: d.prestationId,
        reference: d.reference,
        title: d.title,
        status: status,
        role: d.role,
        pickupPoint: d.pickupPoint,
        pickupLocation: d.pickupLocation,
        dropoffPoint: dropoff ?? d.dropoffPoint,
        dropoffLocation: d.dropoffLocation,
        fee: d.fee,
        expiresAt: d.expiresAt,
        sellerName: d.sellerName,
        courierName: d.courierName,
        codeAttemptsLeft: attempts ?? d.codeAttemptsLeft,
        version: d.version + 1,
      );

  @override
  Future<void> activateCourier(CourierActivation activation) async {
    lastActivation = activation;
    courierActive = true;
  }

  @override
  Future<List<Delivery>> available() async => [
        for (final d in _all)
          if (d.status == DeliveryStatus.awaitingCourier) d
      ];

  @override
  Future<List<Delivery>> mine() async => [
        for (final d in _all)
          if (d.status != DeliveryStatus.awaitingCourier) d
      ];

  @override
  Future<Delivery> claim(String id) async => _replace(id, (d) {
        if (d.status != DeliveryStatus.awaitingCourier) throw const ApiException(status: 409, code: 'ALREADY_CLAIMED');
        return _with(d, DeliveryStatus.claimed, dropoff: '12 rue Mbochi', attempts: 5);
      });

  @override
  Future<Delivery> pickUp(String id) async => _replace(id, (d) => _with(d, DeliveryStatus.pickedUp));

  @override
  Future<Delivery> deliver(String id) async => _replace(id, (d) => _with(d, DeliveryStatus.delivered));

  @override
  Future<Delivery> confirm(String id, String code) async {
    final d = _all.firstWhere((d) => d.id == id);
    if (code.replaceAll(RegExp(r'\D'), '') != handoverCode) {
      _replace(id, (d) => _with(d, d.status, attempts: (d.codeAttemptsLeft ?? 5) - 1));
      throw const ApiException(status: 422, code: 'INVALID_CODE');
    }
    return _replace(d.id, (d) => _with(d, DeliveryStatus.confirmed));
  }

  @override
  Future<String> code(String prestationId) async => handoverCode;

  @override
  Future<Delivery> ready(String prestationId, {String? pickupNote}) async {
    final d = _with(_sample(), DeliveryStatus.awaitingCourier);
    _all.add(d);
    return d;
  }

  /// Positions received from the courier, oldest first.
  final List<GeoFix> shared = [];
  int stops = 0;

  /// What [track] answers; null builds an answer from the last shared position.
  CourierTracking? tracking;

  @override
  Future<Duration> sharePosition(String id, GeoFix fix) async {
    shared.add(fix);
    return const Duration(seconds: 10);
  }

  @override
  Future<void> stopSharing(String id) async => stops++;

  @override
  Future<CourierTracking> track(String prestationId) async =>
      tracking ??
      CourierTracking(
        status: DeliveryStatus.pickedUp,
        visible: true,
        courierName: 'Livreur Démo',
        position: shared.isEmpty
            ? TrackedPosition(lat: -4.2700, lng: 15.2600, ageSeconds: 4)
            : TrackedPosition(lat: shared.last.lat, lng: shared.last.lng, ageSeconds: 4),
        pickup: const TrackedPlace(label: 'Poto-Poto, Brazzaville', lat: -4.2610, lng: 15.2840),
        dropoff: const TrackedPlace(label: 'Bacongo, Brazzaville', lat: -4.2860, lng: 15.2560),
      );
}
