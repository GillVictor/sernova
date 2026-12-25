import 'package:flutter/foundation.dart';

import '../../../core/api/api_failure.dart';
import '../../../core/format/money.dart';
import '../../catalog/domain/enums.dart';
import '../../catalog/domain/offer_models.dart';
import '../data/order_repository.dart';
import '../domain/order_models.dart';

/// D75: ordering again after a revocation. The form starts from the revoked
/// order (articles still available, handover, address, payment, details);
/// the date is chosen again.
class ResumeOrder {
  const ResumeOrder({required this.prestationId, required this.prestationReference, required this.previous});
  final String prestationId;
  final String prestationReference;
  final Order previous;
}

/// State of the order form (EP-051, mockup D09).
class OrderFormController extends ChangeNotifier {
  OrderFormController(
      {required this.offer, required OrderRepository orders, String? idempotencyKey, this.resume, LocationSuggestion? initialLocation})
      : _orders = orders,
        // One key per form: a retry after a lost answer replays the same order.
        idempotencyKey = idempotencyKey ?? newIdempotencyKey() {
    location = initialLocation;
    final offered = [for (final w in offer.handoverModes) Handover.parse(w)].whereType<Handover>().toList();
    handover = offered.contains(Handover.pickup) ? Handover.pickup : (offered.isEmpty ? null : offered.first);
    final previous = resume?.previous;
    if (previous != null) {
      final available = {
        for (final i in offer.items)
          if (i.available) i.id
      };
      for (final l in previous.lines) {
        if (available.contains(l.itemId)) quantities[l.itemId] = l.quantity.clamp(0, 99);
      }
      if (previous.handover != null && offered.contains(previous.handover)) handover = previous.handover;
      address = previous.address ?? '';
      if (previous.locationId != null) {
        location = LocationSuggestion(id: previous.locationId!, city: previous.locationName ?? '');
      }
      if (previous.plannedPaymentMode != null) paymentMode = previous.plannedPaymentMode!;
      details = previous.details ?? '';
    }
  }

  /// Set when the client orders again after a revocation (D75).
  final ResumeOrder? resume;

  final OfferDetail offer;
  final OrderRepository _orders;
  final String idempotencyKey;

  final Map<String, int> quantities = {};
  Handover? handover;
  LocationSuggestion? location;
  DateTime? desiredStart;
  PaymentMode paymentMode = PaymentMode.cash;
  String address = '';
  String details = '';

  bool submitting = false;
  ApiFailure? failure;

  /// Local message shown before sending (nothing chosen yet).
  String? localErrorKey;

  bool _disposed = false;

  List<Handover> get offeredHandovers => [for (final w in offer.handoverModes) Handover.parse(w)].whereType<Handover>().toList();

  /// Same rule as the server (ADDRESS_REQUIRED): a service at home, or goods brought to the client.
  bool get needsAddress => offer.isGood ? (handover?.needsAddress ?? false) : offer.offer.modality == Modality.atHome;

  String get currency => offer.offer.price?.currency ?? offer.deliveryFee?.currency ?? 'XAF';

  Money? get itemsTotal {
    if (!offer.isGood) return null;
    var total = 0;
    for (final item in offer.items) {
      final q = quantities[item.id] ?? 0;
      if (q > 0 && item.price != null) total += item.price!.amount * q;
    }
    return Money(amount: total, currency: currency);
  }

  Money? get deliveryFee => switch (handover) {
        Handover.sellerDelivery => offer.deliveryFee,
        Handover.platformDelivery => offer.platformDeliveryFee,
        _ => null,
      };

  Money? get total {
    final items = itemsTotal;
    if (items == null) return offer.offer.price;
    return Money(amount: items.amount + (deliveryFee?.amount ?? 0), currency: currency);
  }

  void setQuantity(String itemId, int quantity) {
    quantities[itemId] = quantity.clamp(0, 99);
    localErrorKey = null;
    _notify();
  }

  void choose({Handover? handover, LocationSuggestion? location, PaymentMode? payment}) {
    if (handover != null) this.handover = handover;
    if (location != null) this.location = location;
    if (payment != null) paymentMode = payment;
    localErrorKey = null;
    _notify();
  }

  void setDesiredStart(DateTime? value) {
    desiredStart = value;
    _notify();
  }

  /// Sends the order; returns it, or null (see [failure] / [localErrorKey]).
  Future<Order?> submit() async {
    if (submitting) return null;
    if (offer.isGood && !quantities.values.any((q) => q > 0)) {
      localErrorKey = 'orders.form.chooseItem';
      _notify();
      return null;
    }
    if (offer.isGood && handover == null) {
      localErrorKey = 'orders.form.chooseHandover';
      _notify();
      return null;
    }
    if (needsAddress && (address.trim().isEmpty || location == null)) {
      localErrorKey = 'errors.ADDRESS_REQUIRED';
      _notify();
      return null;
    }
    submitting = true;
    failure = null;
    localErrorKey = null;
    _notify();
    try {
      return await _orders.createOrder(
        offer.offer.id,
        OrderInput(
          paymentMode: paymentMode,
          quantities: offer.isGood
              ? {
                  for (final e in quantities.entries)
                    if (e.value > 0) e.key: e.value
                }
              : const {},
          handover: offer.isGood ? handover : null,
          address: needsAddress ? address : null,
          locationId: needsAddress ? location?.id : null,
          desiredStart: offer.isGood ? null : desiredStart,
          details: details,
          resumesPrestationId: resume?.prestationId,
        ),
        idempotencyKey: idempotencyKey,
      );
    } catch (e) {
      failure = ApiFailure.from(e);
      return null;
    } finally {
      submitting = false;
      _notify();
    }
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
