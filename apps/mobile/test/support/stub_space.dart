import 'package:servnova_mobile/core/domain/count.dart';
import 'package:servnova_mobile/core/files/picked_file.dart';
import 'package:servnova_mobile/features/account/data/account_repository.dart';
import 'package:servnova_mobile/features/account/domain/account_summary.dart';
import 'package:servnova_mobile/features/catalog/domain/enums.dart';
import 'package:servnova_mobile/features/catalog/domain/offer_models.dart';
import 'package:servnova_mobile/features/notifications/data/notification_repository.dart';
import 'package:servnova_mobile/features/notifications/domain/notification_models.dart';
import 'package:servnova_mobile/features/orders/data/order_repository.dart';
import 'package:servnova_mobile/features/orders/domain/order_models.dart';
import 'package:servnova_mobile/features/provider/data/provider_repository.dart';
import 'package:servnova_mobile/features/provider/domain/provider_activation.dart';
import 'package:servnova_mobile/features/provider/domain/provider_models.dart';
import 'package:servnova_mobile/features/requests/data/request_feed_repository.dart';

ProviderProfile sampleProfile({
  String name = 'Jean M. – Plomberie',
  String description = 'Plombier.',
  VerificationLevel level = VerificationLevel.n1,
  String? portfolio,
  String? video,
}) =>
    ProviderProfile(
      businessName: name,
      description: description,
      level: level,
      status: ProviderStatus.active,
      portfolioUrl: portfolio,
      videoUrl: video,
      workLocation: const LocationSuggestion(id: 'l1', city: 'Brazzaville', district: 'Poto-Poto'),
      completionRate: 96,
      rating: 4.7,
      reviewCount: 52,
    );

const sampleOrders = [
  OrderSummary(id: 't1', reference: '#1024', title: 'Création de site vitrine',
      status: TransactionStatus.pending, counterpartName: 'Marie L.'),
  OrderSummary(id: 't2', reference: '#1021', title: "Réparation de fuite d'eau",
      status: TransactionStatus.pending, counterpartName: 'Paul T.'),
  OrderSummary(id: 't3', reference: '#1018', title: 'Cours de soutien en maths',
      status: TransactionStatus.pending, counterpartName: 'Awa N.'),
  OrderSummary(id: 't4', reference: '#1015', title: 'Dépannage informatique',
      status: TransactionStatus.pending, counterpartName: 'Luc B.'),
];

/// Scriptable implementation of every provider-space repository.
/// Set a `*Error` field to make that call fail.
class StubSpace
    implements
        ProviderRepository,
        AccountRepository,
        OrderRepository,
        RequestFeedRepository,
        NotificationRepository {
  ProviderProfile profile = sampleProfile();
  List<VerificationRecord> verifications = [];
  AccountSummary account =
      const AccountSummary(displayName: 'Jean M.', providerStatus: ProviderStatus.active);
  List<AppNotification> notifications = [];
  Count available = const Count(12);
  int inProgressCount = 3;
  String? ordersNextCursor;

  Object? accountError;
  Object? updateAccountError;
  final List<AccountChanges> accountUpdates = [];
  Object? profileError;
  Object? updateError;
  Object? activateError;
  Object? servicesError;
  final List<List<String>> serviceCalls = [];
  Object? verificationsError;
  Object? verificationError;
  final List<({VerificationType type, PickedFile file})> verificationRequests = [];
  Object? ordersError;
  Object? requestsError;
  Object? notificationsError;
  Object? markError;

  final List<ProfileChanges> updates = [];
  final List<ProviderActivation> activations = [];
  final List<({String role, TransactionStatus? status, int limit})> orderCalls = [];
  int markAllReadCalls = 0;
  final List<String> markedRead = [];

  // ProviderRepository
  @override
  Future<void> setServices(List<String> serviceIds) async {
    serviceCalls.add(serviceIds);
    if (servicesError != null) throw servicesError!;
  }

  @override
  Future<void> activate(ProviderActivation activation) async {
    activations.add(activation);
    if (activateError != null) throw activateError!;
  }

  @override
  Future<ProviderProfile> fetchProfile() async {
    if (profileError != null) throw profileError!;
    return profile;
  }

  @override
  Future<ProviderProfile> updateProfile(ProfileChanges changes) async {
    updates.add(changes);
    if (updateError != null) throw updateError!;
    return profile;
  }

  @override
  Future<List<VerificationRecord>> fetchVerifications() async {
    if (verificationsError != null) throw verificationsError!;
    return verifications;
  }

  @override
  Future<void> requestVerification({required VerificationType type, required PickedFile file}) async {
    if (verificationError != null) throw verificationError!;
    verificationRequests.add((type: type, file: file));
    verifications = [
      ...verifications,
      VerificationRecord(id: 'v${verifications.length + 1}', type: type, state: ValidationState.pending),
    ];
  }

  // AccountRepository
  @override
  Future<AccountSummary> fetchMe() async {
    if (accountError != null) throw accountError!;
    return account;
  }

  @override
  Future<void> updateMe(AccountChanges changes) async {
    accountUpdates.add(changes);
    if (updateAccountError != null) throw updateAccountError!;
  }

  // OrderRepository
  @override
  Future<OrderPage> listMine({
    required String role,
    TransactionStatus? status,
    int limit = 20,
  }) async {
    orderCalls.add((role: role, status: status, limit: limit));
    if (ordersError != null) throw ordersError!;
    if (status == TransactionStatus.inProgress) {
      return OrderPage(
        items: [
          for (var i = 0; i < inProgressCount; i++)
            OrderSummary(
                id: 'ip$i', reference: '#$i', title: 't', status: TransactionStatus.inProgress),
        ],
        nextCursor: ordersNextCursor,
      );
    }
    return OrderPage(items: sampleOrders.take(limit).toList());
  }

  @override
  Future<OrderPage> listOrders({required String role, TransactionStatus? status, int limit = 20}) async {
    orderCalls.add((role: role, status: status, limit: limit));
    if (ordersError != null) throw ordersError!;
    return OrderPage(items: [
      for (final o in sampleOrders.take(limit))
        OrderSummary(id: o.id, reference: o.reference, title: o.title, status: o.status,
            counterpartName: o.counterpartName, kind: RowKind.order),
    ]);
  }

  /// The other order and prestation calls are not used by the provider-space tests.
  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);

  // RequestFeedRepository
  @override
  Future<Count> countOpenRequests() async {
    if (requestsError != null) throw requestsError!;
    return available;
  }

  // NotificationRepository
  @override
  Future<List<AppNotification>> list({bool? unreadOnly, int limit = 20}) async {
    if (notificationsError != null) throw notificationsError!;
    return notifications.take(limit).toList();
  }

  @override
  Future<int> unreadCount() async => notifications.where((n) => !n.read).length;

  @override
  Future<void> markRead(String id) async {
    if (markError != null) throw markError!;
    markedRead.add(id);
  }

  @override
  Future<void> markAllRead() async {
    if (markError != null) throw markError!;
    markAllReadCalls++;
  }
}
