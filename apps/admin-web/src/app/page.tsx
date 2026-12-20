"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { AdminFrame } from "@/components/AdminFrame";
import { Icon } from "@/components/Icon";
import { t, type MessageKey } from "@/i18n";
import type { ApiClient } from "@/lib/api/client";
import { DISPUTES_RESOLVE, OFFERS_REVIEW, PRESTATIONS_SUPERVISE, PROFILES_VERIFY, SECTIONS, hasPermission } from "@/lib/permissions";
import { useCurrentUser, useSession } from "@/lib/session";

type Counted = "verifications" | "offers" | "disputes" | "prestations";

/** What waits for an administrator, counted from the first page of each list (50 at most). */
const COUNTERS: { key: Counted; permission: string; load: (c: ApiClient) => Promise<{ items: unknown[]; nextCursor?: string | null }> }[] = [
  { key: "verifications", permission: PROFILES_VERIFY, load: (c) => c.listVerifications("EnAttente") },
  { key: "offers", permission: OFFERS_REVIEW, load: (c) => c.listOffersToReview() },
  { key: "disputes", permission: DISPUTES_RESOLVE, load: (c) => c.listDisputes("Ouvert") },
  { key: "prestations", permission: PRESTATIONS_SUPERVISE, load: (c) => c.listPrestations({ status: "Contestee" }) },
];

export default function HomePage() {
  const { client } = useSession();
  const { me } = useCurrentUser();
  const [counts, setCounts] = useState<Partial<Record<Counted, string>>>({});

  useEffect(() => {
    if (!me) return;
    for (const counter of COUNTERS) {
      if (!hasPermission(me.permissions, counter.permission)) continue;
      counter
        .load(client)
        .then((page) => {
          const n = page.items.length;
          const text = page.nextCursor ? t("home.counts.more", { count: n }) : String(n);
          setCounts((c) => ({ ...c, [counter.key]: text }));
        })
        .catch(() => undefined); // the section itself shows the error
    }
  }, [client, me]);

  const sections = SECTIONS.filter((s) => hasPermission(me?.permissions, s.permission));
  return (
    <AdminFrame title={t("home.title")} intro={t("home.intro")} current="home">
      {me && <p className="muted">{t("home.welcome", { name: me.user.displayName ?? "" })}</p>}
      {me && sections.length === 0 && <p className="panel">{t("home.nothing")}</p>}
      <div className="grid">
        {sections.map((s) => {
          const count = counts[s.key as Counted];
          return (
            <Link key={s.href} href={s.href} className="panel">
              <strong>
                <span className="tile__icon"><Icon name={s.key} /></span>
                {t(`nav.${s.key}` as MessageKey)}
              </strong>
              {count !== undefined && (
                <>
                  <p className="count">{count}</p>
                  <p className="muted">{t(`home.counts.${s.key}` as MessageKey, { count })}</p>
                </>
              )}
            </Link>
          );
        })}
      </div>
    </AdminFrame>
  );
}
