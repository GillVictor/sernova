/**
 * Admin permission codes (api-contract.xlsx, sheet "Conventions", row
 * "Permissions admin"). D33: the list comes from EP-009 `permissions[]` and
 * only drives what the screens show; the server stays the authority (403).
 */
export const CATEGORIES_MANAGE = "categories.manage";
export const OFFERS_REVIEW = "offers.review";
export const USERS_MANAGE = "users.manage";
export const PERMISSIONS_MANAGE = "permissions.manage";
export const PROFILES_VERIFY = "profiles.verify";
export const DISPUTES_RESOLVE = "disputes.resolve";
export const PAYMENTS_SUPERVISE = "payments.supervise";
export const PRESTATIONS_SUPERVISE = "prestations.supervise";
export const JOURNAL_READ = "journal.read";
export const SETTINGS_MANAGE = "settings.manage";

/** The eleven codes of seed/permissions.csv (D66), in the order the screens list them. */
export const ALL_PERMISSIONS = [
  USERS_MANAGE,
  PERMISSIONS_MANAGE,
  PROFILES_VERIFY,
  OFFERS_REVIEW,
  CATEGORIES_MANAGE,
  "locations.manage",
  DISPUTES_RESOLVE,
  PAYMENTS_SUPERVISE,
  PRESTATIONS_SUPERVISE,
  JOURNAL_READ,
  SETTINGS_MANAGE,
] as const;

/** The sections of the menu: each is shown only with its permission (D33). */
export const SECTIONS = [
  { href: "/verifications", key: "verifications", permission: PROFILES_VERIFY },
  { href: "/offers", key: "offers", permission: OFFERS_REVIEW },
  { href: "/disputes", key: "disputes", permission: DISPUTES_RESOLVE },
  { href: "/prestations", key: "prestations", permission: PRESTATIONS_SUPERVISE },
  { href: "/users", key: "users", permission: USERS_MANAGE },
  { href: "/commissions", key: "commissions", permission: PAYMENTS_SUPERVISE },
  { href: "/categories", key: "categories", permission: CATEGORIES_MANAGE },
  { href: "/parameters", key: "parameters", permission: SETTINGS_MANAGE },
  { href: "/journal", key: "journal", permission: JOURNAL_READ },
] as const;

/** Fail closed: a missing, empty or not-yet-loaded list grants nothing. */
export function hasPermission(permissions: readonly string[] | null | undefined, code: string): boolean {
  return Array.isArray(permissions) && permissions.includes(code);
}
