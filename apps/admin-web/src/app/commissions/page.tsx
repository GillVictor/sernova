"use client";

import { useCallback, useEffect, useState } from "react";
import { AdminFrame, Status, formatDate } from "@/components/AdminFrame";
import { t, type MessageKey } from "@/i18n";
import type { AdminCommission } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/messages";
import { formatMoney } from "@/lib/money";
import { PAYMENTS_SUPERVISE } from "@/lib/permissions";
import { useSession } from "@/lib/session";

type Filter = AdminCommission["status"] | "";
const FILTERS: Filter[] = ["Due", "Reglee", "Exoneree", ""];

function CommissionsScreen() {
  const { client } = useSession();
  const [filter, setFilter] = useState<Filter>("Due");
  const [items, setItems] = useState<AdminCommission[] | null>(null);
  const [next, setNext] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(
    async (cursor?: string) => {
      try {
        const page = await client.listCommissions(filter || undefined, cursor); // EP-123
        setItems((list) => (cursor ? [...(list ?? []), ...page.items] : page.items));
        setNext(page.nextCursor ?? null);
        setError(null);
      } catch (e) {
        setError(errorMessage(e));
      }
    },
    [client, filter],
  );

  useEffect(() => {
    setItems(null);
    void load();
  }, [load]);

  return (
    <>
      <div className="tabs" role="group">
        {FILTERS.map((s) => (
          <button key={s || "all"} type="button" aria-pressed={filter === s} onClick={() => setFilter(s)}>
            {s ? t(`commissions.status.${s}` as MessageKey) : t("commissions.all")}
          </button>
        ))}
      </div>
      <Status error={error} />
      {items === null ? (
        !error && <p>{t("common.loading")}</p>
      ) : items.length === 0 ? (
        <p className="panel">{t("commissions.empty")}</p>
      ) : (
        items.map((c) => (
          <article key={c.id} className="panel" aria-label={c.prestationReference}>
            <div className="row">
              <h2>{c.prestationReference}</h2>
              <span className={c.status === "Due" ? "pill pill--warn" : "pill pill--ok"}>{t(`commissions.status.${c.status}` as MessageKey)}</span>
            </div>
            <p>{t("commissions.line", { amount: formatMoney(c.amount), base: formatMoney(c.base), rate: c.rate, rank: c.rank })}</p>
            {c.beneficiaryName && <p>{t("commissions.beneficiary", { name: c.beneficiaryName })}</p>}
            {c.dueAt && c.status === "Due" && <p className="muted">{t("commissions.due", { date: formatDate(c.dueAt) })}</p>}
            {c.lastCollection && (
              <p className="muted">{t("commissions.collection", { attempt: c.lastCollection.attempt, status: c.lastCollection.status })}</p>
            )}
          </article>
        ))
      )}
      {next && <button type="button" className="secondary" onClick={() => void load(next)}>{t("common.more")}</button>}
    </>
  );
}

export default function CommissionsPage() {
  return (
    <AdminFrame title={t("commissions.title")} intro={t("commissions.intro")} permission={PAYMENTS_SUPERVISE} current="commissions">
      <CommissionsScreen />
    </AdminFrame>
  );
}
