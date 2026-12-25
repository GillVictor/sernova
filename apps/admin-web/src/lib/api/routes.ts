/**
 * Routes consumed by the admin web app. Each entry maps to a line of
 * docs/reference/api-contract.xlsx (sheet "Endpoints"). Do not add a route
 * that is not in the contract: propose it in docs/open-points.md first.
 */
export const routes = {
  /** EP-004 POST /auth/login (Public) */
  login: { id: "EP-004", method: "POST", path: "/auth/login" },
  /** EP-005 POST /auth/refresh (Public) */
  refresh: { id: "EP-005", method: "POST", path: "/auth/refresh" },
  /** EP-006 POST /auth/logout (Authentifié) */
  logout: { id: "EP-006", method: "POST", path: "/auth/logout" },
  /** EP-009 GET /users/me (Authentifié) */
  me: { id: "EP-009", method: "GET", path: "/users/me" },
  /** EP-021 GET /categories (Public) */
  categories: { id: "EP-021", method: "GET", path: "/categories" },
  /** EP-022 GET /categories/{id}/attributes (Public) */
  categoryAttributes: { id: "EP-022", method: "GET", path: "/categories/{id}/attributes" },
  /** EP-115 GET /admin/categories (Admin : categories.manage), whole tree with `active` (D35) */
  allCategories: { id: "EP-115", method: "GET", path: "/admin/categories" },
  /** EP-089 POST /admin/categories (Admin : categories.manage) */
  createCategory: { id: "EP-089", method: "POST", path: "/admin/categories" },
  /** EP-090 PATCH /admin/categories/{id} (Admin : categories.manage) */
  updateCategory: { id: "EP-090", method: "PATCH", path: "/admin/categories/{id}" },
  /** EP-091 POST /admin/categories/{id}/attributes (Admin : categories.manage) */
  addAttribute: { id: "EP-091", method: "POST", path: "/admin/categories/{id}/attributes" },
  /** EP-086 GET /admin/offers (Admin : offers.review), offers EnVerification by default (D58) */
  offersToReview: { id: "EP-086", method: "GET", path: "/admin/offers" },
  /** EP-087 POST /admin/offers/{id}/approve (Admin : offers.review) */
  approveOffer: { id: "EP-087", method: "POST", path: "/admin/offers/{id}/approve" },
  /** EP-088 POST /admin/offers/{id}/reject (Admin : offers.review) */
  rejectOffer: { id: "EP-088", method: "POST", path: "/admin/offers/{id}/reject" },
  /** EP-079 GET /admin/users (Admin : users.manage) */
  users: { id: "EP-079", method: "GET", path: "/admin/users" },
  /** EP-080 POST /admin/users/{id}/suspend (Admin : users.manage) */
  suspendUser: { id: "EP-080", method: "POST", path: "/admin/users/{id}/suspend" },
  /** EP-081 POST /admin/users/{id}/reactivate (Admin : users.manage) */
  reactivateUser: { id: "EP-081", method: "POST", path: "/admin/users/{id}/reactivate" },
  /** EP-082 PUT /admin/users/{id}/permissions (Admin : permissions.manage) */
  setPermissions: { id: "EP-082", method: "PUT", path: "/admin/users/{id}/permissions" },
  /** EP-083 GET /admin/verifications (Admin : profiles.verify) */
  verifications: { id: "EP-083", method: "GET", path: "/admin/verifications" },
  /** EP-084 POST /admin/verifications/{id}/approve (Admin : profiles.verify) */
  approveVerification: { id: "EP-084", method: "POST", path: "/admin/verifications/{id}/approve" },
  /** EP-085 POST /admin/verifications/{id}/reject (Admin : profiles.verify) */
  rejectVerification: { id: "EP-085", method: "POST", path: "/admin/verifications/{id}/reject" },
  /** EP-025 GET /files/{id}/url (Authentifié), short signed link */
  fileUrl: { id: "EP-025", method: "GET", path: "/files/{id}/url" },
  /** EP-074 GET /admin/disputes (Admin : disputes.resolve) */
  disputes: { id: "EP-074", method: "GET", path: "/admin/disputes" },
  /** EP-072 GET /disputes/{id} (party or disputes.resolve), with its evidence */
  dispute: { id: "EP-072", method: "GET", path: "/disputes/{id}" },
  /** EP-129 GET /prestations/{id}/messages (disputes.resolve while contested; each reading is logged) */
  prestationMessages: { id: "EP-129", method: "GET", path: "/prestations/{id}/messages" },
  /** EP-075 POST /admin/disputes/{id}/take (Admin : disputes.resolve) */
  takeDispute: { id: "EP-075", method: "POST", path: "/admin/disputes/{id}/take" },
  /** EP-077 POST /admin/disputes/{id}/decide (Admin : disputes.resolve) */
  decideDispute: { id: "EP-077", method: "POST", path: "/admin/disputes/{id}/decide" },
  /** EP-126 GET /admin/prestations (Admin : prestations.supervise) */
  prestations: { id: "EP-126", method: "GET", path: "/admin/prestations" },
  /** EP-066 GET /prestations/{id} (party or prestations.supervise) */
  prestation: { id: "EP-066", method: "GET", path: "/prestations/{id}" },
  /** EP-067 GET /prestations/{id}/history (party or prestations.supervise) */
  prestationHistory: { id: "EP-067", method: "GET", path: "/prestations/{id}/history" },
  /** EP-055 GET /prestations/{id}/payments (party or a supervisor) */
  prestationPayments: { id: "EP-055", method: "GET", path: "/prestations/{id}/payments" },
  /** EP-093 GET /admin/journal (Admin : journal.read) */
  journal: { id: "EP-093", method: "GET", path: "/admin/journal" },
  /** EP-094 GET /admin/parameters (Admin : settings.manage) */
  parameters: { id: "EP-094", method: "GET", path: "/admin/parameters" },
  /** EP-095 PATCH /admin/parameters/{key} (Admin : settings.manage) */
  updateParameter: { id: "EP-095", method: "PATCH", path: "/admin/parameters/{key}" },
  /** EP-123 GET /admin/commissions (Admin : payments.supervise) */
  commissions: { id: "EP-123", method: "GET", path: "/admin/commissions" },
} as const;

export type Route = (typeof routes)[keyof typeof routes];
