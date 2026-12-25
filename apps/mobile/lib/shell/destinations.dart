import 'package:flutter/material.dart';

import '../app_dependencies.dart';
import '../core/api/api_exception.dart';
import '../core/l10n/strings.dart';
import '../features/account/presentation/client_account_page.dart';
import '../features/catalog/domain/offer_models.dart';
import '../features/catalog/presentation/offer_detail_page.dart';
import '../features/catalog/presentation/provider_map_page.dart';
import '../features/catalog/presentation/public_profile_page.dart';
import '../features/catalog/presentation/search_results_page.dart';
import '../features/deliveries/domain/delivery_models.dart';
import '../features/deliveries/presentation/courier_deliveries_page.dart';
import '../features/deliveries/presentation/delivery_detail_page.dart';
import '../features/offers/domain/offer_draft.dart';
import '../features/offers/presentation/my_offers_page.dart';
import '../features/offers/presentation/offer_form_page.dart';
import '../features/offers/presentation/offer_items_page.dart';
import '../features/orders/domain/order_models.dart';
import '../features/orders/presentation/order_detail_page.dart';
import '../features/orders/presentation/order_form_controller.dart';
import '../features/orders/presentation/order_form_page.dart';
import '../features/orders/presentation/orders_page.dart';
import '../features/orders/presentation/prestation_page.dart';
import '../features/payments/presentation/commissions_page.dart';
import '../features/provider/presentation/dashboard_page.dart';
import '../features/provider/presentation/profile_page.dart';
import '../features/requests/presentation/client_requests_page.dart';
import '../features/requests/presentation/provider_requests_page.dart';
import 'app_role.dart';
import 'widgets/coming_soon_page.dart';

/// What a page needs from the shell.
class ShellContext {
  const ShellContext({
    required this.deps,
    required this.countryCode,
    required this.goToTab,
    required this.place,
    this.reloadAccount,
  });

  final AppDependencies deps;
  final String countryCode;

  /// The place chosen in the search, kept for the map, an order or a request.
  final ValueNotifier<LocationSuggestion?> place;

  /// Selects another tab of the current role by its [NavDestination.id].
  final void Function(String id) goToTab;

  /// Reloads the account (EP-009) after something changed it, e.g. the
  /// provider capacity was turned on. Null in tests that do not need it.
  final VoidCallback? reloadAccount;
}

typedef PageBuilder = Widget Function(BuildContext context, ShellContext shell);

/// One entry of a role's menu.
///
/// HOW TO ADD A PAGE: add (or complete) an entry in [_client] or [_provider]
/// below and give it a [builder]. An entry without builder shows the
/// "Bientôt disponible" placeholder, so the menu can be laid out ahead of the
/// screens. Labels live in `assets/i18n/fr.json` (`nav.*`).
class NavDestination {
  const NavDestination({
    required this.id,
    required this.icon,
    required this.selectedIcon,
    required this.labelKey,
    this.builder,
  });

  final String id;
  final IconData icon;
  final IconData selectedIcon;
  final String labelKey;
  final PageBuilder? builder;
}

/// Offer detail, from which the provider's public profile opens (EP-019);
/// an offer of that profile opens the offer detail again. "Commander" opens
/// the order form (EP-051), then the order sent.
void _openOffer(BuildContext context, ShellContext shell, String offerId) => Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) => OfferDetailPage(
        repository: shell.deps.catalog,
        offerId: offerId,
        onOpenProvider: (provider) => Navigator.of(context).push(MaterialPageRoute<void>(
          builder: (_) => PublicProviderPage(
            repository: shell.deps.catalog,
            provider: provider,
            onOpenOffer: (o) => _openOffer(context, shell, o.id),
          ),
        )),
        onOrder: (detail) async {
          final navigator = Navigator.of(context);
          final messenger = ScaffoldMessenger.of(context);
          final order = await navigator.push<Order>(MaterialPageRoute<Order>(
            builder: (_) => OrderFormPage(
              offer: detail,
              orders: shell.deps.orders,
              catalog: shell.deps.catalog,
              countryCode: shell.countryCode,
              initialLocation: shell.place.value,
            ),
          ));
          if (order == null) return;
          messenger.showSnackBar(SnackBar(
            content: Text(Strings.t('orders.form.sent',
                params: {'hours': (order.expiresAt.difference(order.createdAt ?? order.expiresAt).inMinutes / 60).round()})),
          ));
          if (context.mounted) await _openOrder(context, shell, order.id);
        },
      ),
    ));

/// An order (EP-117); its prestation opens from there.
Future<void> _openOrder(BuildContext context, ShellContext shell, String orderId) => Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (pageContext) => OrderDetailPage(
        orders: shell.deps.orders,
        orderId: orderId,
        onOpenPrestation: (id, {bool replace = false}) {
          final route = MaterialPageRoute<void>(
            builder: (_) => _prestationPage(context, shell, id),
          );
          final navigator = Navigator.of(pageContext);
          replace ? navigator.pushReplacement(route) : navigator.push(route);
        },
      ),
    ));

Widget _prestationPage(BuildContext context, ShellContext shell, String id) => PrestationPage(
      orders: shell.deps.orders,
      prestationId: id,
      countryCode: shell.countryCode,
      files: shell.deps.files,
      payments: shell.deps.payments,
      closure: shell.deps.closure,
      deliveries: shell.deps.deliveries,
      messages: shell.deps.messages,
      onOpenCommissions: shell.deps.payments == null ? null : () => _openCommissions(context, shell),
      onOrderAgain: (p) => _orderAgain(context, shell, p),
    );

/// D75: the client orders again after a revocation. The form starts from the
/// revoked order; the provider accepts the new order as usual.
Future<void> _orderAgain(BuildContext context, ShellContext shell, Prestation p) async {
  final navigator = Navigator.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final previous = await shell.deps.orders.getOrder(p.orderId!);
  final OfferDetail offer;
  try {
    offer = await shell.deps.catalog.fetchOffer(previous.offerId);
  } on ApiException catch (e) {
    if (e.code != 'NOT_FOUND') rethrow;
    messenger.showSnackBar(SnackBar(content: Text(Strings.t('orders.prestation.offerGone'))));
    return;
  }
  final order = await navigator.push<Order>(MaterialPageRoute<Order>(
    builder: (_) => OrderFormPage(
      offer: offer,
      orders: shell.deps.orders,
      catalog: shell.deps.catalog,
      countryCode: shell.countryCode,
      resume: ResumeOrder(prestationId: p.id, prestationReference: p.reference, previous: previous),
    ),
  ));
  if (order == null) return;
  messenger.showSnackBar(SnackBar(content: Text(Strings.t('orders.prestation.orderAgainSent'))));
  if (context.mounted) await _openOrder(context, shell, order.id);
}

/// Opens a prestation from a request or a proposal (voie B, lot 6).
Future<void> _openPrestationFrom(BuildContext pageContext, ShellContext shell, String id) =>
    Navigator.of(pageContext).push(MaterialPageRoute<void>(builder: (_) => _prestationPage(pageContext, shell, id)));

/// "Mes commissions" (EP-059; mockup D23).
Future<void> _openCommissions(BuildContext context, ShellContext shell) {
  final repo = shell.deps.payments;
  if (repo == null) return Future.value();
  return Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => CommissionsPage(payments: repo, countryCode: shell.countryCode)));
}

Future<void> _openRow(BuildContext context, ShellContext shell, OrderSummary row) => row.kind == RowKind.order
    ? _openOrder(context, shell, row.id)
    : Navigator.of(context).push(MaterialPageRoute<void>(
        builder: (_) => _prestationPage(context, shell, row.id),
      ));

List<NavDestination> destinationsFor(AppRole role) => switch (role) {
      AppRole.client => _client,
      AppRole.provider => _provider,
      AppRole.courier => _courier,
    };

/// A delivery seen by the courier (EP-100 to EP-103), with the fee's payment.
Future<void> _openDelivery(BuildContext context, ShellContext shell, Delivery d) => Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) => DeliveryDetailPage(
        deliveries: shell.deps.deliveries!,
        delivery: d,
        sharing: shell.deps.sharing,
        countryCode: shell.countryCode,
        payments: shell.deps.payments,
        onOpenCommissions: shell.deps.payments == null ? null : () => _openCommissions(context, shell),
      ),
    ));

Widget _clientAccount(ShellContext shell) => ClientAccountPage(
      account: shell.deps.account,
      provider: shell.deps.provider,
      catalog: shell.deps.catalog,
      deliveries: shell.deps.deliveries,
      countryCode: shell.countryCode,
      onProviderActivated: shell.reloadAccount,
    );

// ---------------------------------------------------------------- client
// Menu of the client mockups: Accueil, Demandes, Commandes, Compte.
final List<NavDestination> _client = [
  NavDestination(
    id: 'home',
    icon: Icons.home_outlined,
    selectedIcon: Icons.home,
    labelKey: 'nav.home',
    // Temporary: the search screen stands in until the client home is built.
    builder: (context, shell) => SearchResultsPage(
      repository: shell.deps.catalog,
      countryCode: shell.countryCode,
      onOpenOffer: (item) => _openOffer(context, shell, item.offer.id),
      onLocationChanged: (place) => shell.place.value = place,
      onOpenMap: (category, place) => Navigator.of(context).push(MaterialPageRoute<void>(
        builder: (_) => ProviderMapPage(
          repository: shell.deps.catalog,
          category: category,
          place: place,
          countryCode: shell.countryCode,
          onOpenProvider: (provider) => Navigator.of(context).push(MaterialPageRoute<void>(
            builder: (_) => PublicProviderPage(
              repository: shell.deps.catalog,
              provider: provider,
              onOpenOffer: (o) => _openOffer(context, shell, o.id),
            ),
          )),
        ),
      )),
    ),
  ),
  NavDestination(
    id: 'requests',
    icon: Icons.assignment_outlined,
    selectedIcon: Icons.assignment,
    labelKey: 'nav.requests',
    builder: (context, shell) {
      final repo = shell.deps.voieB;
      return repo == null
          ? ComingSoonPage(title: Strings.t('nav.requests'))
          : ClientRequestsPage(
              requests: repo,
              catalog: shell.deps.catalog,
              countryCode: shell.countryCode,
              currency: defaultCurrencyFor(shell.countryCode),
              place: shell.place,
              onOpenPrestation: (pageContext, id) => _openPrestationFrom(pageContext, shell, id),
            );
    },
  ),
  NavDestination(
    id: 'orders',
    icon: Icons.shopping_cart_outlined,
    selectedIcon: Icons.shopping_cart,
    labelKey: 'nav.orders',
    builder: (context, shell) => OrdersPage(
      orders: shell.deps.orders,
      role: 'client',
      onOpen: (row) => _openRow(context, shell, row),
    ),
  ),
  NavDestination(
    id: 'account',
    icon: Icons.person_outline,
    selectedIcon: Icons.person,
    labelKey: 'nav.account',
    builder: (context, shell) => _clientAccount(shell),
  ),
];

// -------------------------------------------------------------- provider
// Menu of the provider mockups: Accueil, Mes offres, Demandes, Commandes, Compte.
final List<NavDestination> _provider = [
  NavDestination(
    id: 'home',
    icon: Icons.home_outlined,
    selectedIcon: Icons.home,
    labelKey: 'nav.home',
    builder: (context, shell) => ProviderDashboardPage(
      provider: shell.deps.provider,
      account: shell.deps.account,
      orders: shell.deps.orders,
      requests: shell.deps.requests,
      notifications: shell.deps.notifications,
      onOpenOrders: () => shell.goToTab('orders'),
      onOpenOrder: (row) => _openRow(context, shell, row),
      onOpenProfile: () => shell.goToTab('account'),
      payments: shell.deps.payments,
      onOpenCommissions: () => _openCommissions(context, shell),
    ),
  ),
  NavDestination(
    id: 'offers',
    icon: Icons.inventory_2_outlined,
    selectedIcon: Icons.inventory_2,
    labelKey: 'nav.offers',
    builder: (context, shell) {
      final repo = shell.deps.myOffers;
      return repo == null
          ? ComingSoonPage(title: Strings.t('nav.offers'))
          : MyOffersPage(
              repository: repo,
              onOpenItems: (offer) => Navigator.of(context).push(MaterialPageRoute<void>(
                builder: (_) => OfferItemsPage(repository: repo, offer: offer, files: shell.deps.files),
              )),
              onCreate: () async {
                final messenger = ScaffoldMessenger.of(context);
                final created = await Navigator.of(context).push<bool>(MaterialPageRoute<bool>(
                  builder: (_) => OfferFormPage(
                    offers: repo,
                    catalog: shell.deps.catalog,
                    currency: defaultCurrencyFor(shell.countryCode),
                  ),
                ));
                if (created == true) {
                  messenger.showSnackBar(SnackBar(content: Text(Strings.t('offers.form.created'))));
                }
                return created;
              },
            );
    },
  ),
  NavDestination(
    id: 'requests',
    icon: Icons.search,
    selectedIcon: Icons.search,
    labelKey: 'nav.requests',
    builder: (context, shell) {
      final repo = shell.deps.voieB;
      return repo == null
          ? ComingSoonPage(title: Strings.t('nav.requests'))
          : ProviderRequestsPage(
              requests: repo,
              onOpenPrestation: (pageContext, id) => _openPrestationFrom(pageContext, shell, id),
            );
    },
  ),
  NavDestination(
    id: 'orders',
    icon: Icons.assignment_outlined,
    selectedIcon: Icons.assignment,
    labelKey: 'nav.orders',
    builder: (context, shell) => OrdersPage(
      orders: shell.deps.orders,
      role: 'provider',
      onOpen: (row) => _openRow(context, shell, row),
    ),
  ),
  NavDestination(
    id: 'account',
    icon: Icons.person_outline,
    selectedIcon: Icons.person,
    labelKey: 'nav.account',
    // The "Compte" tab of the provider mockup shows the professional profile.
    builder: (context, shell) => ProviderProfilePage(
      provider: shell.deps.provider,
      account: shell.deps.account,
      catalog: shell.deps.catalog,
      countryCode: shell.countryCode,
      fileSource: shell.deps.files,
    ),
  ),
];

// --------------------------------------------------------------- courier
// Courier space (lot 7, D78): deliveries to take, my deliveries, account.
final List<NavDestination> _courier = [
  NavDestination(
    id: 'available',
    icon: Icons.delivery_dining_outlined,
    selectedIcon: Icons.delivery_dining,
    labelKey: 'nav.availableDeliveries',
    builder: (context, shell) {
      final repo = shell.deps.deliveries;
      return repo == null
          ? ComingSoonPage(title: Strings.t('nav.availableDeliveries'))
          : CourierDeliveriesPage(deliveries: repo, list: CourierList.available, onOpen: (ctx, d) => _openDelivery(ctx, shell, d));
    },
  ),
  NavDestination(
    id: 'mine',
    icon: Icons.route_outlined,
    selectedIcon: Icons.route,
    labelKey: 'nav.myDeliveries',
    builder: (context, shell) {
      final repo = shell.deps.deliveries;
      return repo == null
          ? ComingSoonPage(title: Strings.t('nav.myDeliveries'))
          : CourierDeliveriesPage(deliveries: repo, list: CourierList.mine, onOpen: (ctx, d) => _openDelivery(ctx, shell, d));
    },
  ),
  NavDestination(
    id: 'account',
    icon: Icons.person_outline,
    selectedIcon: Icons.person,
    labelKey: 'nav.account',
    builder: (context, shell) => _clientAccount(shell),
  ),
];
