// Load test of the performance criterion (mémoire, Tableau 14): search (EP-035) and offer page (EP-037),
// at most 2 s for 95 % of the requests, with 50 simulated users. No dependency: Node 22 and fetch.
//
//   node backend/tests/Load/search-load.mjs [--base http://localhost:5080/api/v1] [--users 50] [--seconds 60]
//                                           [--offers 150] [--out result.json]
//
// Preparation: with the demonstration provider (D74), publishes --offers offers if the catalogue has fewer,
// so that the search reads a realistic volume. Each user then loops: a search (text, category, city, sort,
// drawn at random), then the page of one of the offers found, with a pause of 0.5 to 1.5 s (a person reading).
import { writeFileSync } from "node:fs";

const args = Object.fromEntries(process.argv.slice(2).reduce((acc, a, i, all) => (a.startsWith("--") ? [...acc, [a.slice(2), all[i + 1]]] : acc), []));
const BASE = args.base ?? "http://localhost:5080/api/v1";
const USERS = Number(args.users ?? 50);
const SECONDS = Number(args.seconds ?? 60);
const OFFERS = Number(args.offers ?? 150);
const PROVIDER = { phone: "+242060000001", password: "Marly-Demo-2026!" };

async function call(method, path, body, token) {
  for (;;) {
    const r = await send(method, path, body, token);
    if (r.status !== 429) return r.parsed;
    // Creations are rate-limited (contract, "Limitation de débit"): wait as the server asks.
    await new Promise((done) => setTimeout(done, 1000 * Number(r.retryAfter ?? 10)));
  }
}

async function send(method, path, body, token) {
  const r = await fetch(BASE + path, {
    method,
    headers: { "content-type": "application/json", ...(token ? { authorization: `Bearer ${token}` } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  const text = await r.text();
  if (r.status === 429) return { status: 429, retryAfter: r.headers.get("retry-after") };
  if (r.status >= 400) throw new Error(`${method} ${path} ${r.status} ${text.slice(0, 200)}`);
  return { status: r.status, parsed: text ? JSON.parse(text) : null };
}

const WORDS = ["réparation", "installation", "dépannage", "entretien", "rapide", "pose", "service", "travaux", "fuite", "prise"];
const pick = (list) => list[Math.floor(Math.random() * list.length)];

async function countOffers() {
  let count = 0;
  let cursor = null;
  do {
    const page = await call("GET", `/offers?limit=100${cursor ? `&cursor=${encodeURIComponent(cursor)}` : ""}`);
    count += page.items.length;
    cursor = page.nextCursor;
  } while (cursor);
  return count;
}

async function prepare() {
  const categories = await call("GET", "/categories");
  const leaves = [];
  const walk = (nodes) => nodes.forEach((n) => (n.children?.length ? walk(n.children) : leaves.push(n.id)));
  walk(categories);
  let count = await countOffers();
  if (count >= OFFERS) return { leaves };
  const { accessToken } = await call("POST", "/auth/login", PROVIDER);
  const me = await call("GET", "/providers/me", null, accessToken);
  const services = me.services.filter((s) => !s.path.startsWith("Vente")).map((s) => s.id); // service offers only
  for (; count < OFFERS; count++) {
    const created = await call("POST", "/offers", {
      categoryId: services[count % services.length], title: `${pick(WORDS)} ${pick(WORDS)} ${count}`,
      description: `Offre de charge ${count} : ${pick(WORDS)}, ${pick(WORDS)}.`, type: "Service", modality: "ADomicile",
      pricingMode: "Fixe", price: { amount: 5000 + (count % 40) * 500, currency: "XAF" },
    }, accessToken);
    await call("POST", `/offers/${created.id}/publish`, null, accessToken);
  }
  return { leaves };
}

const samples = { search: [], detail: [] };
let errors = 0;
const statuses = {};

async function timed(kind, path) {
  const start = performance.now();
  try {
    const r = await fetch(BASE + path);
    const body = await r.json();
    statuses[r.status] = (statuses[r.status] ?? 0) + 1;
    if (r.status >= 400) errors++;
    return body;
  } catch {
    errors++;
    return null;
  } finally {
    samples[kind].push(performance.now() - start);
  }
}

async function user(end, context) {
  while (Date.now() < end) {
    const query = new URLSearchParams();
    if (Math.random() < 0.6) query.set("q", pick(WORDS));
    if (Math.random() < 0.3) query.set("categoryId", pick(context.leaves));
    if (Math.random() < 0.7) query.set("locationId", context.city);
    if (Math.random() < 0.3) query.set("sort", pick(["price", "rating", "distance"]));
    const page = await timed("search", `/offers?${query}`);
    const items = page?.items ?? [];
    if (items.length > 0) await timed("detail", `/offers/${pick(items).offer.id}`);
    await new Promise((r) => setTimeout(r, 500 + Math.random() * 1000));
  }
}

const percentile = (values, p) => {
  if (values.length === 0) return 0;
  const sorted = [...values].sort((a, b) => a - b);
  return sorted[Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1)];
};
const summary = (values) => ({
  count: values.length,
  p50: Math.round(percentile(values, 50)),
  p95: Math.round(percentile(values, 95)),
  p99: Math.round(percentile(values, 99)),
  max: Math.round(Math.max(0, ...values)),
});

const context = await prepare();
const locations = await call("GET", "/locations?countryCode=CG&q=Brazzaville");
context.city = (locations.items ?? locations)[0].id;
const catalogue = await countOffers();
console.log(`${USERS} utilisateurs pendant ${SECONDS} s sur ${BASE} (catalogue : ${catalogue} offres)`);
const end = Date.now() + SECONDS * 1000;
await Promise.all(Array.from({ length: USERS }, () => user(end, context)));

const all = [...samples.search, ...samples.detail];
const result = {
  date: new Date().toISOString(), base: BASE, users: USERS, seconds: SECONDS, catalogue,
  requests: all.length, perSecond: Math.round((all.length / SECONDS) * 10) / 10, errors, statuses,
  search: summary(samples.search), detail: summary(samples.detail), all: summary(all),
  criterion: { thresholdMs: 2000, p95Ms: Math.round(percentile(all, 95)), met: percentile(all, 95) <= 2000 && errors === 0 },
};
console.log(JSON.stringify(result, null, 2));
if (args.out) writeFileSync(args.out, JSON.stringify(result, null, 2));
process.exit(result.criterion.met ? 0 : 1);
