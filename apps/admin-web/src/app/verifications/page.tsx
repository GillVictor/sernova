"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { AdminFrame, Status, formatDate } from "@/components/AdminFrame";
import { TextField } from "@/components/TextField";
import { t, type MessageKey } from "@/i18n";
import type { AdminVerification, ValidationState } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/messages";
import { PROFILES_VERIFY } from "@/lib/permissions";
import { useSession } from "@/lib/session";

const MAX_REASON = 200; // Verification.MaxReasonLength
const TABS: ValidationState[] = ["EnAttente", "Validee", "Rejetee"];

function VerificationCard({ v, onDone }: { v: AdminVerification; onDone: (message: string) => void }) {
  const { client } = useSession();
  const [rejecting, setRejecting] = useState(false);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const type = t(`verifications.type.${v.type}` as MessageKey);

  async function run(action: () => Promise<string>) {
    setBusy(true);
    setError(null);
    try {
      onDone(await action());
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  async function open() {
    setError(null);
    try {
      window.open(await client.fileUrl(v.fileId), "_blank", "noopener"); // EP-025, short signed link
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  function submitReject(event: FormEvent) {
    event.preventDefault();
    const trimmed = reason.trim();
    if (!trimmed) {
      setError(t("verifications.reasonRequired"));
      return;
    }
    void run(async () => {
      await client.rejectVerification(v.id, trimmed); // EP-085
      return t("verifications.rejected", { name: v.businessName });
    });
  }

  return (
    <article className="panel" aria-label={`${v.businessName} — ${type}`}>
      <div className="row">
        <h2>{v.businessName}</h2>
        <span className="pill">{t(`verifications.tab.${v.status}` as MessageKey)}</span>
      </div>
      <p>{t("verifications.line", { type, level: v.level })}</p>
      <p className="muted">
        {t("verifications.requested", { date: formatDate(v.requestedAt) })}
        {v.decidedAt ? ` · ${t("verifications.decided", { date: formatDate(v.decidedAt) })}` : ""}
      </p>
      {v.rejectionReason && <p>{t("verifications.rejection", { reason: v.rejectionReason })}</p>}
      <Status error={error} />
      <div className="actions">
        <button type="button" className="secondary" onClick={() => void open()}>{t("verifications.open")}</button>
        {v.status === "EnAttente" && !rejecting && (
          <>
            <button type="button" className="primary" disabled={busy}
              onClick={() => void run(async () => {
                const done = await client.approveVerification(v.id); // EP-084
                return t("verifications.approved", { name: v.businessName, level: done.level });
              })}>
              {t("verifications.approve")}
            </button>
            <button type="button" className="secondary" disabled={busy} onClick={() => setRejecting(true)}>{t("verifications.reject")}</button>
          </>
        )}
      </div>
      {rejecting && (
        <form onSubmit={submitReject}>
          <TextField form="verifications" name="reason" value={reason} maxLength={MAX_REASON} onChange={(e) => setReason(e.target.value)} />
          <button type="submit" disabled={busy}>{t("verifications.reject")}</button>{" "}
          <button type="button" className="secondary" disabled={busy} onClick={() => setRejecting(false)}>{t("common.cancel")}</button>
        </form>
      )}
    </article>
  );
}

function VerificationsScreen() {
  const { client } = useSession();
  const [tab, setTab] = useState<ValidationState>("EnAttente");
  const [items, setItems] = useState<AdminVerification[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const reload = useCallback(async () => {
    try {
      setItems((await client.listVerifications(tab)).items); // EP-083
      setError(null);
    } catch (e) {
      setError(errorMessage(e));
    }
  }, [client, tab]);

  useEffect(() => {
    setItems(null);
    void reload();
  }, [reload]);

  return (
    <>
      <div className="tabs" role="group">
        {TABS.map((s) => (
          <button key={s} type="button" aria-pressed={tab === s} onClick={() => setTab(s)}>{t(`verifications.tab.${s}` as MessageKey)}</button>
        ))}
      </div>
      <Status error={error} notice={notice} />
      {items === null ? (
        !error && <p>{t("common.loading")}</p>
      ) : items.length === 0 ? (
        <p className="panel">{t("verifications.empty")}</p>
      ) : (
        items.map((v) => (
          <VerificationCard key={v.id} v={v} onDone={(message) => {
            setNotice(message);
            void reload();
          }} />
        ))
      )}
    </>
  );
}

export default function VerificationsPage() {
  return (
    <AdminFrame title={t("verifications.title")} intro={t("verifications.intro")} permission={PROFILES_VERIFY} current="verifications">
      <VerificationsScreen />
    </AdminFrame>
  );
}
