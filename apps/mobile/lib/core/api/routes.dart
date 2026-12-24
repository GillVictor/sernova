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
  static const myServices = '/providers/me/services'; // EP-016
  static const myVerifications = '/providers/me/verifications'; // EP-018
  static const files = '/files'; // EP-024
  static const myOffers = '/offers/mine'; // EP-030
  static String offerItems(String id) => '${offer(id)}/items'; // EP-031
  static String offerItem(String id, String itemId) =>
      '${offerItems(id)}/${Uri.encodeComponent(itemId)}'; // EP-032
  static String offerPublish(String id) => '${offer(id)}/publish'; // EP-028
  static String offerDeactivate(String id) => '${offer(id)}/deactivate'; // EP-029
  static const myPrestations = '/prestations'; // EP-065
  static const orders = '/orders'; // EP-116
  static String order(String id) => '$orders/${Uri.encodeComponent(id)}'; // EP-117
  static String orderAction(String id, String action) => '${order(id)}/$action'; // EP-052 to EP-054
  static String offerOrders(String offerId) => '${offer(offerId)}/orders'; // EP-051
  static String prestation(String id) => '$myPrestations/${Uri.encodeComponent(id)}'; // EP-066
  static String prestationHistory(String id) => '${prestation(id)}/history'; // EP-067
  static String prestationEvidence(String id) => '${prestation(id)}/evidence'; // EP-063, EP-068
  static String prestationAction(String id, String action) =>
      '${prestation(id)}/$action'; // EP-062, EP-064, EP-069, EP-118 to EP-120
  static String prestationPayments(String id) => '${prestation(id)}/payments'; // EP-055
  static String prestationDisputes(String id) => '${prestation(id)}/disputes'; // EP-070
  static String prestationReviews(String id) => '${prestation(id)}/reviews'; // EP-073
  static String dispute(String id) => '/disputes/${Uri.encodeComponent(id)}'; // EP-072
  static String disputeEvidence(String id) => '${dispute(id)}/evidence'; // EP-071
  static String paymentAction(String id, String action) =>
      '/payments/${Uri.encodeComponent(id)}/$action'; // EP-056, EP-057, EP-121
  static const myCommissions = '/me/commissions'; // EP-059
  static const myMandate = '/me/mandate'; // EP-060, EP-122
  static String fileLink(String fileId) => '$files/${Uri.encodeComponent(fileId)}/url'; // EP-025
  static const requests = '/requests'; // EP-038
  static const myRequests = '/requests/mine'; // EP-039
  static String request(String id) => '/requests/${Uri.encodeComponent(id)}'; // EP-040
  static String requestAction(String id, String action) => '${request(id)}/$action'; // EP-041, EP-042
  static String requestProposals(String id) => '${request(id)}/proposals'; // EP-044, EP-048
  static const requestFeed = '/requests/feed'; // EP-043
  static const myProposals = '/proposals/mine'; // EP-047
  static String proposal(String id) => '/proposals/${Uri.encodeComponent(id)}'; // EP-045
  static String proposalAction(String id, String action) => '${proposal(id)}/$action'; // EP-046, EP-049, EP-050
  static const notifications = '/notifications'; // EP-109
  static const notificationsUnreadCount = '/notifications/unread-count'; // EP-110
  static const notificationsReadAll = '/notifications/read-all'; // EP-112
  static String notificationRead(String id) =>
      '/notifications/${Uri.encodeComponent(id)}/read'; // EP-111
  static String categoryAttributes(String id) =>
      '$categories/${Uri.encodeComponent(id)}/attributes'; // EP-022
  static String offer(String id) => '/offers/${Uri.encodeComponent(id)}'; // EP-037
  static String provider(String id) => '/providers/${Uri.encodeComponent(id)}'; // EP-019
  static String providerReviews(String id) => '${provider(id)}/reviews'; // EP-020
  // EP-036 GET /offers/map comes with the map task.
}
