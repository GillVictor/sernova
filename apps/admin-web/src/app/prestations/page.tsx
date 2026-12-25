"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { AdminFrame, Status, formatDate } from "@/components/AdminFrame";
import { SelectField } from "@/components/SelectField";
import { TextField } from "@/components/TextField";
import { label, t } from "@/i18n";
import type { AdminPrestation, HistoryLine, PaymentLine, PrestationDetail, PrestationStatus, Quote } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/messages";
import { formatMoney } from "@/lib/money";
import { PRESTATIONS_SUPERVISE } from "@/lib/permissions";
import { useSession } from "@/lib/session";

const STATUSES: PrestationStatus[] = ["EnAttenteDeValidation", "Planifiee", "EnCours", "Terminee", "Validee", "Contestee", "Revoquee"];
// The history mixes the order (Commande) and the prestation statuses.
const ORDER = new Set(["EnAttente", "Acceptee", "Annulee", "Expiree"]);
const statusLabel = (s: string | null | undefined) => (s && ORDER.has(s) ? label("prestations.orderStatus", s) : label("prestations.status", s));

interface Details {
  detail: PrestationDetail;
  history: HistoryLine[];
  payments: PaymentLine[];
}

function QuoteLines({ quote }: { quote: Quote }) {
  return (
    <ul>
      {quote.lines.map((l, i) => (
        <li key={i}>{t("prestations.quoteLine", { designation: l.designation, quantity: l.quantity, price: formatMoney(l.unitPrice) })}</li>
      ))}
    </ul>
  );
}

function PrestationCard({ p }: { p: AdminPrestation }) {
  const { client } = useSession();
  const [details, setDetails] = useState<Details | null>(null);
  const [open, setOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function toggle() {
    if (open) {
      setOpen(false);
      return;
    }
    try {
      // EP-066, EP-067 and EP-055, read with prestations.supervise.
      const [detail, history, payments] = await Promise.all([client.getPrestation(p.id), client.prestationHistory(p.id), client.prestationPayments(p.id)]);
      setDetails({ detail, history, payments });
      setOpen(true);
      setError(null);
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  const terms = details?.detail.terms;
  const delivery = details?.detail.delivery;
  return (
    <article className="panel" aria-label={`${p.reference} — ${p.title}`}>
      <div className="row">
        <div>
          <h2>{p.title}</h2>
          <p className="muted">{p.reference} · {formatDate(p.createdAt)}</p>
        </div>
        <span className={p.status === "Contestee" || p.status === "Revoquee" ? "pill pill--bad" : "pill"}>{statusLabel(p.status)}</span>
      </div>
      <p>
        {t("prestations.parties", { client: p.clientName ?? "?", provider: p.providerName ?? "?" })}
        {p.total ? ` · ${formatMoney(p.total)}` : ""}
      </p>
      {p.deliveryStatus && <p className="muted">{t("prestations.delivery", { status: p.deliveryStatus })}</p>}
      <Status error={error} />
      <button type="button" className="secondary" onClick={() => void toggle()}>{open ? t("prestations.hide") : t("prestations.show")}</button>
      {open && details && terms && (
        <div className="grid">
          <section>
            <h3>{t("prestations.terms")}</h3>
            <p>{terms.description}</p>
            <p>{t("prestations.price", { price: formatMoney(terms.price) })}</p>
            {terms.deposit && <p>{t("prestations.deposit", { amount: formatMoney(terms.deposit) })}</p>}
            {terms.quote && (
              <>
                <p>{t("prestations.quote", { amount: formatMoney(terms.quote.total) })}</p>
                <QuoteLines quote={terms.quote} />
              </>
            )}
            {terms.place && <p>{t("prestations.place", { place: terms.place })}</p>}
            {terms.deliveryFee && <p>{t("prestations.deliveryFee", { amount: formatMoney(terms.deliveryFee) })}</p>}
            {delivery?.courierName && <p>{t("prestations.courier", { name: delivery.courierName })}</p>}
          </section>
          {(details.detail.supplementaryQuotes ?? []).length > 0 && (
            <section>
              <h3>{t("prestations.supplementaryQuotes")}</h3>
              {details.detail.supplementaryQuotes!.map((q) => (
                <div key={q.id}>
                  <p>{t("prestations.supplementaryQuote", { amount: formatMoney(q.total), status: label("prestations.quoteStatus", q.status), reason: q.reason })}</p>
                  <QuoteLines quote={q} />
                </div>
              ))}
            </section>
          )}
          <section>
            <h3>{t("prestations.payments")}</h3>
            {details.payments.length === 0 ? (
              <p className="muted">{t("prestations.noPayments")}</p>
            ) : (
              <ul>
                {details.payments.map((x) => (
                  <li key={x.id}>{t("prestations.paymentLine", { nature: label("prestations.nature", x.nature), amount: formatMoney(x.amount), status: label("prestations.paymentStatus", x.status) })}</li>
                ))}
              </ul>
            )}
          </section>
          <section>
            <h3>{t("prestations.history")}</h3>
            <ol>
              {details.history.map((h, i) => (
                <li key={i}>
                  {t("prestations.historyLine", { from: statusLabel(h.from), to: statusLabel(h.to), actor: label("prestations.actor", h.actor) })}{" "}
                  <span className="muted">{formatDate(h.at)}</span>
                  {h.reason ? ` — ${h.reason}` : ""}
                </li>
              ))}
            </ol>
          </section>
        </div>
      )}
    </article>
  );
}

function PrestationsScreen() {
  const { client } = useSession();
  const [q, setQ] = useState("");
  const [status, setStatus] = useState<"" | PrestationStatus>("");
  const [filters, setFilters] = useState<{ q?: string; status?: PrestationStatus }>({});
  const [items, setItems] = useState<AdminPrestation[] | null>(null);
  const [next, setNext] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(
    async (cursor?: string) => {
      try {
        const page = await client.listPrestations({ ...filters, cursor }); // EP-126
        setItems((list) => (cursor ? [...(list ?? []), ...page.items] : page.items));
        setNext(page.nextCursor ?? null);
        setError(null);
      } catch (e) {
        setError(errorMessage(e));
      }
    },
    [client, filters],
  );

  useEffect(() => {
    void load();
  }, [load]);

  function search(event: FormEvent) {
    event.preventDefault();
    setFilters({ q: q.trim() || undefined, status: status || undefined });
  }

  return (
    <>
      <form className="filters" onSubmit={search} role="search">
        <TextField form="prestations" name="q" value={q} onChange={(e) => setQ(e.target.value)} />
        <SelectField form="prestations" name="status" value={status} onChange={(e) => setStatus(e.target.value as "" | PrestationStatus)}
          options={[{ value: "", label: t("prestations.all") }, ...STATUSES.map((s) => ({ value: s, label: statusLabel(s) }))]} />
        <div className="field"><button type="submit">{t("journal.filter")}</button></div>
      </form>
      <Status error={error} />
      {items === null ? (
        !error && <p>{t("common.loading")}</p>
      ) : items.length === 0 ? (
        <p className="panel">{t("prestations.empty")}</p>
      ) : (
        items.map((p) => <PrestationCard key={p.id} p={p} />)
      )}
      {next && <button type="button" className="secondary" onClick={() => void load(next)}>{t("common.more")}</button>}
    </>
  );
}

export default function PrestationsPage() {
  return (
    <AdminFrame title={t("prestations.title")} intro={t("prestations.intro")} permission={PRESTATIONS_SUPERVISE} current="prestations">
      <PrestationsScreen />
    </AdminFrame>
  );
}
