/// Paths under /api/v1, copied from docs/reference/api-contract.xlsx.
/// Never add a path that is not in the contract (see AGENTS.md).
class ApiRoutes {
  ApiRoutes._();
  static const register = '/auth/register'; // EP-001
  static const verifyPhone = '/auth/verify-phone'; // EP-002
  static const resendCode = '/auth/resend-code'; // EP-003
  static const forgotPassword = '/auth/password/forgot'; // EP-007
  static const resetPassword = '/auth/password/reset'; // EP-008
  static const login = '/auth/login'; // EP-004
  static const refresh = '/auth/refresh'; // EP-005
  static const logout = '/auth/logout'; // EP-006
  static const categories = '/categories'; // EP-021
  static const locations = '/locations'; // EP-023
  static const offers = '/offers'; // EP-035
  static const me = '/users/me'; // EP-009
  static const activateProvider = '/users/me/provider'; // EP-011
  static const myProvider = '/providers/me'; // EP-014 (read), EP-015 (update)
  static const myDomains = '/providers/me/domains'; // EP-016
  static const myVerifications = '/providers/me/verifications'; // EP-018
  static const files = '/files'; // EP-024
  static const myOffers = '/offers/mine'; // EP-030
  static String offerItems(String id) => '${offer(id)}/items'; // EP-031
  static String offerItem(String id, String itemId) =>
      '${offerItems(id)}/${Uri.encodeComponent(itemId)}'; // EP-032
  static String offerPublish(String id) => '${offer(id)}/publish'; // EP-028
  static String offerDeactivate(String id) => '${offer(id)}/deactivate'; // EP-029
  static const myTransactions = '/transactions'; // EP-065
  static const requestFeed = '/requests/feed'; // EP-043
  static const notifications = '/notifications'; // EP-109
  static const notificationsUnreadCount = '/notifications/unread-count'; // EP-110
  static const notificationsReadAll = '/notifications/read-all'; // EP-112
  static String notificationRead(String id) =>
      '/notifications/${Uri.encodeComponent(id)}/read'; // EP-111
  static String categoryAttributes(String id) =>
      '${categories}/${Uri.encodeComponent(id)}/attributes'; // EP-022
  static String offer(String id) => '/offers/${Uri.encodeComponent(id)}'; // EP-037
  static String provider(String id) => '/providers/${Uri.encodeComponent(id)}'; // EP-019
  static String providerReviews(String id) => '${provider(id)}/reviews'; // EP-020
  // EP-036 GET /offers/map comes with the map task.
}
