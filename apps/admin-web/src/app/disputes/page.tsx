"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { AdminFrame, Status, formatDate } from "@/components/AdminFrame";
import { SelectField } from "@/components/SelectField";
import { TextField } from "@/components/TextField";
import { t, type MessageKey } from "@/i18n";
import type { Conversation, Dispute, DisputeDecision, DisputeStatus } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/messages";
import { DISPUTES_RESOLVE } from "@/lib/permissions";
import { useSession } from "@/lib/session";

const MAX_REASON = 1000; // Dispute.MaxDecisionReasonLength
const DECISIONS: DisputeDecision[] = ["ClasseSansSuite", "Avertissement", "CorrectionAvis", "Suspension", "RevocationPrestation"];
const FILTERS: (DisputeStatus | "")[] = ["Ouvert", "EnTraitement", "Resolu", ""];

const who = (role: string) => t(`disputes.who.${role === "provider" || role === "admin" ? role : "client"}` as MessageKey);

/** The parties' conversation (EP-129, D89), read only on request since every reading is logged. */
function DisputeMessages({ prestationId }: { prestationId: string }) {
  const { client } = useSession();
  const [conversation, setConversation] = useState<Conversation | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setBusy(true);
    setError(null);
    try {
      const page = await client.getMessages(prestationId, conversation?.nextCursor ?? undefined);
      setConversation({ messages: [...(conversation?.messages ?? []), ...page.messages], nextCursor: page.nextCursor });
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section>
      <h3>{t("disputes.messages")}</h3>
      <Status error={error} />
      {conversation === null ? (
        <p>
          <button type="button" className="secondary" disabled={busy} onClick={() => void load()}>{t("disputes.messagesShow")}</button>{" "}
          <span className="muted">{t("disputes.messagesNote")}</span>
        </p>
      ) : conversation.messages.length === 0 ? (
        <p className="muted">{t("disputes.noMessages")}</p>
      ) : (
        <>
          {conversation.nextCursor && (
            <button type="button" className="secondary" disabled={busy} onClick={() => void load()}>{t("disputes.messagesOlder")}</button>
          )}
          <ul>
            {[...conversation.messages].reverse().map((m) => (
              <li key={m.id}>
                <span style={{ whiteSpace: "pre-wrap" }}>{m.text}</span>{" "}
                <span className="muted">({t("disputes.by", { who: who(m.author) })}, {formatDate(m.sentAt)})</span>
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}

function DisputeCard({ summary, onDone }: { summary: Dispute; onDone: (message: string) => void }) {
  const { client } = useSession();
  const [d, setD] = useState(summary);
  const [open, setOpen] = useState(false);
  const [decision, setDecision] = useState<DisputeDecision>("ClasseSansSuite");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    try {
      setD(await client.getDispute(summary.id)); // EP-072, with the evidence
      setOpen(true);
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  async function run(action: () => Promise<Dispute>, message: (x: Dispute) => string) {
    setBusy(true);
    setError(null);
    try {
      const updated = await action();
      setD({ ...updated, evidence: updated.evidence.length > 0 ? updated.evidence : d.evidence });
      onDone(message(updated));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  function submitDecision(event: FormEvent) {
    event.preventDefault();
    const trimmed = reason.trim();
    if (!trimmed) {
      setError(t("disputes.reasonRequired"));
      return;
    }
    void run(() => client.decideDispute(d.id, decision, trimmed), () =>
      t("disputes.decided", { decision: t(`disputes.decision.${decision}` as MessageKey) })); // EP-077
  }

  return (
    <article className="panel" aria-label={`${d.prestationReference} — ${d.prestationTitle}`}>
      <div className="row">
        <h2>{d.prestationTitle}</h2>
        <span className={d.status === "Resolu" ? "pill pill--ok" : "pill pill--warn"}>{t(`disputes.status.${d.status}` as MessageKey)}</span>
      </div>
      <p className="muted">
        {d.prestationReference} · {t(`disputes.reason.${d.reason}` as MessageKey)} ·{" "}
        {t("disputes.openedBy", { who: who(d.openedBy), date: formatDate(d.openedAt) })}
      </p>
      <p>{t("disputes.parties", { client: d.clientName ?? "?", provider: d.providerName ?? "?" })}</p>
      <p>{d.description}</p>
      {d.decision && <p><strong>{t("disputes.decisionLine", { decision: t(`disputes.decision.${d.decision}` as MessageKey), reason: d.decisionReason ?? "" })}</strong></p>}
      {d.status === "EnTraitement" && <p className="muted">{d.handledByMe ? t("disputes.mine") : t("disputes.other")}</p>}
      <Status error={error} />
      <div className="actions">
        <button type="button" className="secondary" onClick={() => (open ? setOpen(false) : void load())}>
          {open ? t("disputes.hide") : t("disputes.show")}
        </button>
        {d.status === "Ouvert" && (
          <button type="button" className="primary" disabled={busy} onClick={() => void run(() => client.takeDispute(d.id), () => t("disputes.taken"))}>
            {t("disputes.take")}
          </button>
        )}
      </div>
      {open && (
        <section>
          <h3>{t("disputes.evidence", { count: d.evidence.length })}</h3>
          {d.evidence.length === 0 ? (
            <p className="muted">{t("disputes.noEvidence")}</p>
          ) : (
            <ul>
              {d.evidence.map((e) => (
                <li key={e.id}>
                  {e.description ?? ""} <span className="muted">({t("disputes.by", { who: who(e.author) })}, {formatDate(e.createdAt)})</span>{" "}
                  {e.fileUrl && (
                    <a href={client.absolute(e.fileUrl)} target="_blank" rel="noopener noreferrer">{t("disputes.openFile", { name: e.fileName ?? "" })}</a>
                  )}
                  {e.link && <a href={e.link} target="_blank" rel="noopener noreferrer">{t("disputes.openLink")}</a>}
                </li>
              ))}
            </ul>
          )}
        </section>
      )}
      {open && d.status !== "Resolu" && <DisputeMessages prestationId={d.prestationId} />}
      {d.status === "EnTraitement" && d.handledByMe && (
        <form onSubmit={submitDecision}>
          <h3>{t("disputes.decide")}</h3>
          <SelectField form="disputes" name="decision" value={decision} onChange={(e) => setDecision(e.target.value as DisputeDecision)}
            options={DECISIONS.map((x) => ({ value: x, label: t(`disputes.decision.${x}` as MessageKey) }))} />
          <TextField form="disputes" name="reason" value={reason} maxLength={MAX_REASON} onChange={(e) => setReason(e.target.value)} />
          <button type="submit" disabled={busy}>{busy ? t("common.saving") : t("disputes.decide")}</button>
        </form>
      )}
    </article>
  );
}

function DisputesScreen() {
  const { client } = useSession();
  const [filter, setFilter] = useState<DisputeStatus | "">("Ouvert");
  const [items, setItems] = useState<Dispute[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const reload = useCallback(async () => {
    try {
      setItems((await client.listDisputes(filter || undefined)).items); // EP-074
      setError(null);
    } catch (e) {
      setError(errorMessage(e));
    }
  }, [client, filter]);

  useEffect(() => {
    setItems(null);
    void reload();
  }, [reload]);

  return (
    <>
      <div className="tabs" role="group">
        {FILTERS.map((s) => (
          <button key={s || "all"} type="button" aria-pressed={filter === s} onClick={() => setFilter(s)}>
            {s ? t(`disputes.status.${s}` as MessageKey) : t("disputes.all")}
          </button>
        ))}
      </div>
      <Status error={error} notice={notice} />
      {items === null ? (
        !error && <p>{t("common.loading")}</p>
      ) : items.length === 0 ? (
        <p className="panel">{t("disputes.empty")}</p>
      ) : (
        items.map((d) => <DisputeCard key={d.id} summary={d} onDone={setNotice} />)
      )}
    </>
  );
}

export default function DisputesPage() {
  return (
    <AdminFrame title={t("disputes.title")} intro={t("disputes.intro")} permission={DISPUTES_RESOLVE} current="disputes">
      <DisputesScreen />
    </AdminFrame>
  );
}
