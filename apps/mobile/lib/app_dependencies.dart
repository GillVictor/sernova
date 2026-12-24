import 'core/api/api_client.dart';
import 'core/files/picked_file.dart';
import 'core/files/platform_file_source.dart';
import 'core/location/geolocator_position_source.dart';
import 'features/account/data/account_repository.dart';
import 'features/catalog/data/catalog_repository.dart';
import 'features/catalog/data/fake_catalog_repository.dart';
import 'features/catalog/data/http_catalog_repository.dart';
import 'features/closure/data/closure_repository.dart';
import 'features/deliveries/data/delivery_repository.dart';
import 'features/messages/data/message_repository.dart';
import 'features/deliveries/presentation/position_sharing.dart';
import 'features/notifications/data/notification_repository.dart';
import 'features/offers/data/fake_my_offers_repository.dart';
import 'features/offers/data/my_offers_repository.dart';
import 'features/orders/data/fake_order_repository.dart';
import 'features/orders/data/order_repository.dart';
import 'features/payments/data/fake_payment_repository.dart';
import 'features/payments/data/payment_repository.dart';
import 'features/provider/data/fake_provider_space.dart';
import 'features/provider/data/provider_repository.dart';
import 'features/requests/data/request_feed_repository.dart';
import 'features/requests/data/request_repository.dart';

/// Repositories shared by the screens (plain constructor injection).
class AppDependencies {
  const AppDependencies({
    required this.catalog,
    required this.provider,
    required this.account,
    required this.orders,
    required this.requests,
    required this.notifications,
    this.files,
    this.myOffers,
    this.payments,
    this.closure,
    this.voieB,
    this.deliveries,
    this.messages,
    this.sharing,
  });

  factory AppDependencies.http(ApiClient api) {
    final voieB = HttpRequestRepository(api);
    final deliveries = HttpDeliveryRepository(api);
    return AppDependencies(
      catalog: HttpCatalogRepository(api),
      provider: HttpProviderRepository(api),
      account: HttpAccountRepository(api),
      orders: HttpOrderRepository(api),
      requests: voieB,
      voieB: voieB,
      notifications: HttpNotificationRepository(api),
      files: const PlatformFileSource(),
      myOffers: HttpMyOffersRepository(api),
      payments: HttpPaymentRepository(api),
      closure: HttpClosureRepository(api),
      messages: HttpMessageRepository(api),
      deliveries: deliveries,
      sharing: PositionSharing(deliveries: deliveries, source: const GeolocatorPositionSource()),
    );
  }

  factory AppDependencies.fake({bool providerActive = true}) {
    final space = FakeProviderSpace(providerActive: providerActive);
    final deliveries = FakeDeliveryRepository();
    return AppDependencies(
      catalog: FakeCatalogRepository(),
      provider: space,
      account: space,
      orders: FakeOrderRepository(),
      requests: space,
      notifications: space,
      files: const PlatformFileSource(),
      myOffers: FakeMyOffersRepository(),
      payments: FakePaymentRepository(),
      closure: FakeClosureRepository(),
      voieB: FakeRequestRepository(),
      messages: FakeMessageRepository(),
      deliveries: deliveries,
      sharing: PositionSharing(deliveries: deliveries, source: const GeolocatorPositionSource()),
    );
  }

  final CatalogRepository catalog;
  final ProviderRepository provider;
  final AccountRepository account;
  final OrderRepository orders;
  final RequestFeedRepository requests;
  final NotificationRepository notifications;

  /// File chooser (D36). Null in tests: the request buttons are then hidden.
  final FileSource? files;

  /// The provider's own offers. Null in tests: the tab shows "Bientôt disponible".
  final MyOffersRepository? myOffers;

  /// Direct settlement and commissions (lot 4). Null in tests: the payments
  /// section of a prestation is hidden.
  final PaymentRepository? payments;

  /// Disputes and reviews (lot 5). Null in tests: contest and review are hidden.
  final ClosureRepository? closure;

  /// Requests and private proposals (lot 6, voie B). Null in tests: the tab shows "Bientôt disponible".
  final RequestRepository? voieB;

  /// Delivery by ServNova and the courier space (lot 7). Null in tests: the
  /// delivery card and "Devenir livreur" are hidden.
  final DeliveryRepository? deliveries;

  /// Conversation of a prestation (D89). Null in tests: the "Discussion" card is hidden.
  final MessageRepository? messages;

  /// The courier's live position (D90). One for the whole application: it
  /// goes on while the courier moves between pages. Null hides the sharing.
  final PositionSharing? sharing;
}
