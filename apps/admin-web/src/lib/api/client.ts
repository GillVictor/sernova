import { ApiError, ConfigError, NetworkError, type Problem } from "./errors";
import { routes, type Route } from "./routes";

export interface TokenPair {
  accessToken: string;
  refreshToken: string;
}

export interface CurrentUser {
  user: { displayName?: string } & Record<string, unknown>;
  capacities?: unknown;
  providerStatus?: unknown;
  /** EP-009 (D33): codes of the caller's admin permissions; empty for a non-admin. */
  permissions: string[];
}

/**
 * Shapes below follow the contract's indicative field names (sheet "Endpoints");
 * see OP-17 in docs/open-points.md.
 */
export type Family = "Numerique" | "Domicile" | "Travaux" | "Vente";
export type VerificationLevel = "N0" | "N1" | "N2" | "N3";
export type ValueType = "Texte" | "Nombre" | "Booleen" | "Liste";

export interface Category {
  id: string;
  name: string;
  order: number;
  active: boolean;
  family: Family;
  minVerificationLevel: VerificationLevel;
  children?: Category[];
}

export interface AttributeDefinition {
  id: string;
  name: string;
  valueType: ValueType;
  required: boolean;
  options?: string;
}

export interface CreateCategoryInput {
  parentId?: string;
  name: string;
  order: number;
  family?: Family;
  /** Optional since D34: the server defaults to N0. */
  minVerificationLevel?: VerificationLevel;
}

export interface UpdateCategoryInput {
  name?: string;
  order?: number;
  active?: boolean;
  minVerificationLevel?: VerificationLevel;
}

export interface AddAttributeInput {
  name: string;
  valueType: ValueType;
  required: boolean;
  options?: string;
}

export interface Money {
  amount: number;
  currency: string;
}

/** EP-086 element: the offer as its owner sees it, and its provider (no contact detail). */
export interface OfferToReview {
  offer: {
    id: string;
    title: string;
    description: string;
    categoryName?: string | null;
    type: "Service" | "Bien";
    modality: "ADistance" | "ADomicile" | "EnLocal";
    pricingMode: "Fixe" | "Horaire" | "SurDevis";
    price?: Money | null;
    items: unknown[];
  };
  provider: { id: string; businessName: string; level: VerificationLevel; city?: string | null };
}

export type AccountStatus = "Actif" | "Suspendu";

/** EP-079 element (schema adminUser). Phone and e-mail are shown to users.manage only. */
export interface AdminUser {
  user: { id: string; phone: string; email?: string | null; displayName: string; createdAt: string };
  status: AccountStatus;
  lastLoginAt?: string | null;
  capacities?: string[];
  permissions?: string[];
}

export type ValidationState = "EnAttente" | "Validee" | "Rejetee";

/** EP-083 element (schema adminVerification). */
export interface AdminVerification {
  id: string;
  providerId: string;
  businessName: string;
  level: VerificationLevel;
  type: "Telephone" | "Identite" | "Activite" | "Autre";
  status: ValidationState;
  fileId: string;
  rejectionReason?: string | null;
  requestedAt: string;
  decidedAt?: string | null;
}

export type DisputeStatus = "Ouvert" | "EnTraitement" | "Resolu";
export type DisputeDecision = "ClasseSansSuite" | "Avertissement" | "CorrectionAvis" | "Suspension" | "RevocationPrestation";

/** Schema dispute (EP-072, EP-074); names are given to the administrator only. */
export interface Dispute {
  id: string;
  prestationId: string;
  prestationReference: string;
  prestationTitle: string;
  reason: "NonConforme" | "Incomplet" | "Retard" | "Autre";
  description: string;
  status: DisputeStatus;
  openedBy: string;
  clientName?: string | null;
  providerName?: string | null;
  handledByMe: boolean;
  decision?: DisputeDecision | null;
  decisionReason?: string | null;
  openedAt: string;
  decidedAt?: string | null;
  evidence: {
    id: string;
    author: string;
    fileName?: string | null;
    fileUrl?: string | null;
    link?: string | null;
    description?: string | null;
    createdAt: string;
  }[];
}

/** Schema conversation (EP-129), newest message first. */
export interface Conversation {
  messages: { id: string; author: string; text: string; sentAt: string }[];
  nextCursor?: string | null;
}

export type PrestationStatus =
  | "EnAttenteDeValidation" | "Planifiee" | "EnCours" | "Terminee" | "Validee" | "Contestee" | "Revoquee";

/** EP-126 element (schema adminPrestation). */
export interface AdminPrestation {
  id: string;
  reference: string;
  origin: string;
  title: string;
  status: PrestationStatus;
  clientName?: string | null;
  providerName?: string | null;
  total?: Money | null;
  deliveryStatus?: string | null;
  createdAt: string;
  updatedAt: string;
}

/** EP-066, the fields the supervisor reads. */
export interface PrestationDetail {
  id: string;
  reference: string;
  title: string;
  status: PrestationStatus;
  terms: { description: string; price: Money; deposit?: Money | null; startsAt?: string | null; place?: string | null; handoverMode?: string | null; deliveryFee?: Money | null; quote?: Quote | null };
  delivery?: { status: string; courierName?: string | null; pickupPoint: string; dropoffPoint?: string | null } | null;
  supplementaryQuotes?: SupplementaryQuote[];
}

/** Schema quote (D91): the tools and materials that the price includes. */
export interface Quote {
  lines: { designation: string; quantity: number; unitPrice: Money; total: Money }[];
  total: Money;
}

/** Schema supplementaryQuote (D91). */
export interface SupplementaryQuote extends Quote {
  id: string;
  reason: string;
  status: string;
}

/** EP-067 line. */
export interface HistoryLine {
  from?: string | null;
  to: string;
  actor: string;
  reason?: string | null;
  at: string;
}

/** EP-055 element, the fields the supervisor reads. */
export interface PaymentLine {
  id: string;
  nature: string;
  amount: Money;
  status: string;
  mode?: string | null;
  declaredAt?: string | null;
  confirmedAt?: string | null;
}

/** EP-093 element (schema journalLine). */
export interface JournalLine {
  id: string;
  actorId?: string | null;
  actorName?: string | null;
  action: string;
  objectType: string;
  objectId: string;
  occurredAt: string;
  details?: unknown;
}

export interface JournalFilters {
  action?: string;
  objectType?: string;
  objectId?: string;
  from?: string;
  to?: string;
}

/** EP-094 element. */
export interface Parameter {
  key: string;
  value: string;
  unit: string;
  description: string;
  modifiedAt: string;
}

/** EP-123 element. */
export interface AdminCommission {
  id: string;
  prestationReference: string;
  base: Money;
  rate: number;
  amount: Money;
  status: "Exoneree" | "Due" | "Reglee";
  rank: number;
  dueAt?: string | null;
  settledAt?: string | null;
  lastCollection?: { attempt: number; status: string; cause?: string | null; at: string } | null;
  beneficiaryName?: string | null;
  createdAt: string;
}

export interface Page<T> {
  items: T[];
  nextCursor?: string | null;
}

type Fetch = typeof fetch;

export interface ApiClientOptions {
  baseUrl: string;
  /**
   * Refuse to send anything over a non-HTTPS URL (the contract says HTTPS only).
   * Defaults to true in production builds: https, or http on this machine only (isSafeOrigin).
   */
  requireHttps?: boolean;
  fetchImpl?: Fetch;
  /** Called when a refresh fails: the session is over. */
  onSessionLost?: () => void;
}

/**
 * https, or http on this machine only (localhost, 127.0.0.1, ::1): the requests never leave it. Same rule as
 * the API's allowed origins (Cors:AllowedOrigins); it lets the whole platform run locally (docker-compose.yml).
 */
export function isSafeOrigin(baseUrl: string): boolean {
  try {
    const url = new URL(baseUrl);
    return url.protocol === "https:" || (url.protocol === "http:" && ["localhost", "127.0.0.1", "[::1]"].includes(url.hostname));
  } catch {
    return false;
  }
}

export class ApiClient {
  private tokens: TokenPair | null = null;
  private refreshing: Promise<boolean> | null = null;
  private readonly baseUrl: string;
  private readonly requireHttps: boolean;
  private readonly fetchImpl: Fetch;
  private readonly onSessionLost?: () => void;

  constructor(options: ApiClientOptions) {
    this.baseUrl = options.baseUrl.replace(/\/$/, "");
    this.requireHttps = options.requireHttps ?? process.env.NODE_ENV === "production";
    this.fetchImpl = options.fetchImpl ?? ((...args) => fetch(...args));
    this.onSessionLost = options.onSessionLost;
  }

  get isAuthenticated(): boolean {
    return this.tokens !== null;
  }

  // EP-004
  async login(phone: string, password: string): Promise<void> {
    this.tokens = await this.send<TokenPair>(routes.login, { body: { phone, password } });
  }

  // EP-006 (best effort: the local session is cleared in all cases)
  async logout(): Promise<void> {
    const refreshToken = this.tokens?.refreshToken;
    try {
      if (refreshToken) await this.send<void>(routes.logout, { body: { refreshToken }, auth: true, retry: false });
    } finally {
      this.tokens = null;
    }
  }

  // EP-009
  async me(): Promise<CurrentUser> {
    const body = await this.send<Omit<CurrentUser, "permissions"> & { permissions?: unknown }>(routes.me, { auth: true });
    // Tolerate an absent or malformed list: nothing is granted by default.
    const permissions = Array.isArray(body.permissions) ? body.permissions.filter((p): p is string => typeof p === "string") : [];
    return { ...body, permissions };
  }

  // EP-021
  listCategories(): Promise<Category[]> {
    return this.send<Category[]>(routes.categories);
  }

  // EP-115 (D35): admin tree with inactive categories; EP-021 stays public and active-only
  listAllCategories(): Promise<Category[]> {
    return this.send<Category[]>(routes.allCategories, { auth: true });
  }

  // EP-022
  categoryAttributes(categoryId: string): Promise<AttributeDefinition[]> {
    return this.send<AttributeDefinition[]>(routes.categoryAttributes, { params: { id: categoryId } });
  }

  // EP-089
  createCategory(input: CreateCategoryInput): Promise<Category> {
    return this.send<Category>(routes.createCategory, { body: input, auth: true });
  }

  // EP-090
  updateCategory(id: string, input: UpdateCategoryInput): Promise<Category> {
    return this.send<Category>(routes.updateCategory, { body: input, auth: true, params: { id } });
  }

  // EP-091
  addAttribute(categoryId: string, input: AddAttributeInput): Promise<AttributeDefinition> {
    return this.send<AttributeDefinition>(routes.addAttribute, {
      body: input,
      auth: true,
      params: { id: categoryId },
    });
  }

  // EP-086
  listOffersToReview(): Promise<Page<OfferToReview>> {
    return this.send<Page<OfferToReview>>(routes.offersToReview, { auth: true });
  }

  // EP-087
  approveOffer(id: string): Promise<void> {
    return this.send<void>(routes.approveOffer, { auth: true, params: { id } });
  }

  // EP-088
  rejectOffer(id: string, reason: string): Promise<void> {
    return this.send<void>(routes.rejectOffer, { body: { reason }, auth: true, params: { id } });
  }

  // EP-079
  listUsers(filters: { q?: string; status?: AccountStatus; cursor?: string } = {}): Promise<Page<AdminUser>> {
    return this.send<Page<AdminUser>>(routes.users, { auth: true, query: { ...filters, limit: "50" } });
  }

  // EP-080
  suspendUser(id: string, reason: string): Promise<AdminUser> {
    return this.send<AdminUser>(routes.suspendUser, { auth: true, params: { id }, body: { reason } });
  }

  // EP-081
  reactivateUser(id: string): Promise<AdminUser> {
    return this.send<AdminUser>(routes.reactivateUser, { auth: true, params: { id } });
  }

  // EP-082
  async setPermissions(id: string, codes: string[]): Promise<string[]> {
    return (await this.send<{ codes: string[] }>(routes.setPermissions, { auth: true, params: { id }, body: { codes } })).codes;
  }

  // EP-083
  listVerifications(status: ValidationState = "EnAttente", cursor?: string): Promise<Page<AdminVerification>> {
    return this.send<Page<AdminVerification>>(routes.verifications, { auth: true, query: { status, cursor, limit: "50" } });
  }

  // EP-084
  approveVerification(id: string): Promise<AdminVerification> {
    return this.send<AdminVerification>(routes.approveVerification, { auth: true, params: { id } });
  }

  // EP-085
  rejectVerification(id: string, reason: string): Promise<AdminVerification> {
    return this.send<AdminVerification>(routes.rejectVerification, { auth: true, params: { id }, body: { reason } });
  }

  /** EP-025: a short signed link, absolute, to open in a new tab. */
  async fileUrl(fileId: string): Promise<string> {
    const link = await this.send<{ url: string }>(routes.fileUrl, { auth: true, params: { id: fileId } });
    return this.absolute(link.url);
  }

  /** A server path such as /api/v1/files/content/... made absolute on the API host. */
  absolute(path: string): string {
    if (/^https?:\/\//.test(path)) return path;
    const origin = new URL(this.baseUrl).origin;
    return `${origin}${path.startsWith("/") ? "" : "/"}${path}`;
  }

  // EP-074
  listDisputes(status?: DisputeStatus, cursor?: string): Promise<Page<Dispute>> {
    return this.send<Page<Dispute>>(routes.disputes, { auth: true, query: { status, cursor, limit: "50" } });
  }

  /** EP-129: the parties' messages, for the administrator who examines their dispute. */
  getMessages(prestationId: string, cursor?: string): Promise<Conversation> {
    return this.send<Conversation>(routes.prestationMessages, { auth: true, params: { id: prestationId }, query: { cursor, limit: "50" } });
  }

  // EP-072
  getDispute(id: string): Promise<Dispute> {
    return this.send<Dispute>(routes.dispute, { auth: true, params: { id } });
  }

  // EP-075
  takeDispute(id: string): Promise<Dispute> {
    return this.send<Dispute>(routes.takeDispute, { auth: true, params: { id } });
  }

  // EP-077
  decideDispute(id: string, decision: DisputeDecision, reason: string): Promise<Dispute> {
    return this.send<Dispute>(routes.decideDispute, { auth: true, params: { id }, body: { decision, reason } });
  }

  // EP-126
  listPrestations(filters: { status?: PrestationStatus; q?: string; cursor?: string } = {}): Promise<Page<AdminPrestation>> {
    return this.send<Page<AdminPrestation>>(routes.prestations, { auth: true, query: { ...filters, limit: "50" } });
  }

  // EP-066
  getPrestation(id: string): Promise<PrestationDetail> {
    return this.send<PrestationDetail>(routes.prestation, { auth: true, params: { id } });
  }

  // EP-067
  prestationHistory(id: string): Promise<HistoryLine[]> {
    return this.send<HistoryLine[]>(routes.prestationHistory, { auth: true, params: { id } });
  }

  // EP-055
  prestationPayments(id: string): Promise<PaymentLine[]> {
    return this.send<PaymentLine[]>(routes.prestationPayments, { auth: true, params: { id } });
  }

  // EP-093
  journal(filters: JournalFilters = {}, cursor?: string): Promise<Page<JournalLine>> {
    return this.send<Page<JournalLine>>(routes.journal, { auth: true, query: { ...filters, cursor, limit: "50" } });
  }

  // EP-094
  listParameters(): Promise<Parameter[]> {
    return this.send<Parameter[]>(routes.parameters, { auth: true });
  }

  // EP-095
  updateParameter(key: string, value: string): Promise<Parameter> {
    return this.send<Parameter>(routes.updateParameter, { auth: true, params: { key }, body: { value } });
  }

  // EP-123
  listCommissions(status?: AdminCommission["status"], cursor?: string): Promise<Page<AdminCommission>> {
    return this.send<Page<AdminCommission>>(routes.commissions, { auth: true, query: { status, cursor, limit: "50" } });
  }

  private async send<T>(
    route: Route,
    opts: { body?: unknown; auth?: boolean; retry?: boolean; params?: Record<string, string>; query?: Record<string, string | undefined> } = {},
  ): Promise<T> {
    const { body, auth = false, retry = true, params = {}, query = {} } = opts;
    // Fail closed: never send credentials or tokens over plain HTTP or to an unset URL.
    if (!this.baseUrl || (this.requireHttps && !isSafeOrigin(this.baseUrl))) {
      throw new ConfigError();
    }
    if (auth && !this.tokens) throw new ApiError(401, "UNAUTHENTICATED");
    const search = new URLSearchParams();
    for (const [k, v] of Object.entries(query)) if (v !== undefined && v !== "") search.set(k, v);
    const path =
      route.path.replace(/\{(\w+)\}/g, (_, k: string) => encodeURIComponent(params[k] ?? "")) +
      (search.size > 0 ? `?${search.toString()}` : "");
    const headers: Record<string, string> = { "Accept-Language": "fr" };
    if (body !== undefined) headers["Content-Type"] = "application/json";
    if (auth && this.tokens) headers.Authorization = `Bearer ${this.tokens.accessToken}`;

    let response: Response;
    try {
      response = await this.fetchImpl(`${this.baseUrl}${path}`, {
        method: route.method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
      });
    } catch {
      throw new NetworkError();
    }

    if (response.ok) {
      if (response.status === 204) return undefined as T;
      return (await response.json()) as T;
    }

    const problem = (await response.json().catch(() => ({}))) as Problem;
    const code = problem.code ?? "UNKNOWN";

    if (auth && response.status === 401) {
      if (retry && code === "TOKEN_EXPIRED" && (await this.refresh())) {
        return this.send<T>(route, { ...opts, retry: false });
      }
      // Expired and not renewable, revoked, unknown token, or still 401 after a renewal:
      // the session is over. Drop the tokens so the UI goes back to the login screen.
      this.tokens = null;
      this.onSessionLost?.();
    }

    const retryAfter = Number(response.headers.get("Retry-After"));
    throw new ApiError(
      response.status,
      code,
      problem.errors ?? [],
      Number.isFinite(retryAfter) && retryAfter > 0 ? retryAfter : undefined,
      problem.traceId,
    );
  }

  /** EP-005: rotation of the refresh token. Concurrent callers share one request. */
  private refresh(): Promise<boolean> {
    if (!this.tokens) return Promise.resolve(false);
    this.refreshing ??= this.send<TokenPair>(routes.refresh, {
      body: { refreshToken: this.tokens.refreshToken },
      retry: false,
    })
      .then((pair) => {
        this.tokens = pair;
        return true;
      })
      .catch(() => {
        this.tokens = null;
        return false;
      })
      .finally(() => {
        this.refreshing = null;
      });
    return this.refreshing;
  }
}

/**
 * In development the mock server is the default. In production there is no default:
 * an unset URL makes every request fail closed (ConfigError) instead of falling back to http.
 */
export const apiBaseUrl =
  process.env.NEXT_PUBLIC_API_BASE_URL ??
  (process.env.NODE_ENV === "production" ? "" : "http://localhost:4010/api/v1");
