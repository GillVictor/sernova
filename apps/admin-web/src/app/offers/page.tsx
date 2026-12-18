"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useState, type FormEvent } from "react";
import { TextField } from "@/components/TextField";
import { RequirePermission } from "@/components/RequirePermission";
import { t } from "@/i18n";
import type { OfferToReview } from "@/lib/api/client";
import { formatMoney } from "@/lib/money";
import { errorMessage } from "@/lib/api/messages";
import { OFFERS_REVIEW } from "@/lib/permissions";
import { useCurrentUser, useSession } from "@/lib/session";

const MAX_REASON = 500; // Offer.MaxRejectionLength on the server

function OfferCard({ entry, onDone }: { entry: OfferToReview; onDone: (message: string) => void }) {
  const { client } = useSession();
  const { offer, provider } = entry;
  const [rejecting, setRejecting] = useState(false);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function run(action: () => Promise<void>, message: string) {
    setBusy(true);
    setError(null);
    try {
      await action();
      onDone(message);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  function submitReject(event: FormEvent) {
    event.preventDefault();
    const trimmed = reason.trim();
    if (!trimmed) {
      setError(t("review.reasonRequired"));
      return;
    }
    void run(() => client.rejectOffer(offer.id, trimmed), t("review.rejected", { title: offer.title })); // EP-088
  }

  return (
    <article className="panel" aria-label={offer.title}>
      <h2>{offer.title}</h2>
      <p className="muted">
        {t(`review.type.${offer.type}`)} · {t(`review.modality.${offer.modality}`)}
        {offer.categoryName ? ` · ${t("review.category", { name: offer.categoryName })}` : ""}
      </p>
      <p>{offer.description}</p>
      <p>
        {offer.price ? t("review.price", { price: formatMoney(offer.price) }) : t("review.quote")}
        {offer.type === "Bien" ? ` · ${t("review.items", { count: offer.items.length })}` : ""}
      </p>
      <p className="muted">
        {t("review.provider", { name: provider.businessName, level: provider.level })}
        {provider.city ? ` · ${t("review.place", { city: provider.city })}` : ""}
      </p>
      {error && <p className="field__error" role="alert">{error}</p>}
      {rejecting ? (
        <form onSubmit={submitReject}>
          <TextField form="review" name="reason" value={reason} maxLength={MAX_REASON}
            onChange={(e) => setReason(e.target.value)} />
          <button type="submit" disabled={busy}>{busy ? t("review.rejecting") : t("review.reject")}</button>{" "}
          <button type="button" className="secondary" disabled={busy} onClick={() => setRejecting(false)}>{t("review.cancel")}</button>
        </form>
      ) : (
        <p>
          <button type="button" className="primary" disabled={busy}
            onClick={() => void run(() => client.approveOffer(offer.id), t("review.approved", { title: offer.title }))}>
            {t("review.approve")}
          </button>{" "}
          <button type="button" className="secondary" disabled={busy} onClick={() => setRejecting(true)}>{t("review.reject")}</button>
        </p>
      )}
    </article>
  );
}

function ReviewScreen() {
  const { client } = useSession();
  const [entries, setEntries] = useState<OfferToReview[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const reload = useCallback(async () => {
    try {
      setEntries((await client.listOffersToReview()).items); // EP-086
      setError(null);
    } catch (e) {
      setError(errorMessage(e));
    }
  }, [client]);

  useEffect(() => {
    void reload();
  }, [reload]);

  return (
    <>
      <p className="muted">{t("review.intro")}</p>
      {error && <p className="field__error" role="alert">{error}</p>}
      {notice && <p className="notice" role="status">{notice}</p>}
      {entries === null ? (
        !error && <p>{t("common.loading")}</p>
      ) : entries.length === 0 ? (
        <p className="panel">{t("review.empty")}</p>
      ) : (
        entries.map((entry) => (
          <OfferCard key={entry.offer.id} entry={entry} onDone={(message) => {
            setNotice(message);
            void reload();
          }} />
        ))
      )}
    </>
  );
}

export default function OffersReviewPage() {
  const { authenticated } = useSession();
  const router = useRouter();
  const { me, error } = useCurrentUser();

  useEffect(() => {
    if (!authenticated) router.replace("/login");
  }, [authenticated, router]);

  if (!authenticated) return null;

  return (
    <main className="page">
      <p><Link href="/">{t("review.back")}</Link></p>
      <h1>{t("review.title")}</h1>
      {error && <p className="field__error" role="alert">{error}</p>}
      {!error && (
        <RequirePermission permissions={me ? me.permissions : null} code={OFFERS_REVIEW}>
          <ReviewScreen />
        </RequirePermission>
      )}
    </main>
  );
}
