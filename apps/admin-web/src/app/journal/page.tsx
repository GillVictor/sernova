"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { AdminFrame, Status, formatDate } from "@/components/AdminFrame";
import { TextField } from "@/components/TextField";
import { t } from "@/i18n";
import type { JournalFilters, JournalLine } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/messages";
import { JOURNAL_READ } from "@/lib/permissions";
import { useSession } from "@/lib/session";

/** "2026-12-20" from a date input, read as the start of that day in UTC. */
const day = (value: string) => (value ? `${value}T00:00:00Z` : undefined);

function JournalScreen() {
  const { client } = useSession();
  const [form, setForm] = useState({ action: "", objectType: "", from: "", to: "" });
  const [filters, setFilters] = useState<JournalFilters>({});
  const [items, setItems] = useState<JournalLine[] | null>(null);
  const [next, setNext] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(
    async (cursor?: string) => {
      try {
        const page = await client.journal(filters, cursor); // EP-093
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

  function submit(event: FormEvent) {
    event.preventDefault();
    setFilters({
      action: form.action.trim() || undefined,
      objectType: form.objectType.trim() || undefined,
      from: day(form.from),
      to: day(form.to),
    });
  }

  const set = (key: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) => setForm((f) => ({ ...f, [key]: e.target.value }));
  return (
    <>
      <form className="filters" onSubmit={submit} role="search">
        <TextField form="journal" name="action" value={form.action} onChange={set("action")} />
        <TextField form="journal" name="objectType" value={form.objectType} onChange={set("objectType")} />
        <TextField form="journal" name="from" type="date" value={form.from} onChange={set("from")} />
        <TextField form="journal" name="to" type="date" value={form.to} onChange={set("to")} />
        <div className="field"><button type="submit">{t("journal.filter")}</button></div>
      </form>
      <Status error={error} />
      {items === null ? (
        !error && <p>{t("common.loading")}</p>
      ) : items.length === 0 ? (
        <p className="panel">{t("journal.empty")}</p>
      ) : (
        <table className="lines">
          <thead>
            <tr>
              <th>{t("journal.columns.at")}</th>
              <th>{t("journal.columns.actor")}</th>
              <th>{t("journal.columns.action")}</th>
              <th>{t("journal.columns.object")}</th>
              <th>{t("journal.columns.details")}</th>
            </tr>
          </thead>
          <tbody>
            {items.map((line) => (
              <tr key={line.id}>
                <td>{formatDate(line.occurredAt)}</td>
                <td>{line.actorName ?? (line.actorId ? line.actorId : t("journal.system"))}</td>
                <td><code>{line.action}</code></td>
                <td>{line.objectType} <span className="muted">{line.objectId.slice(0, 8)}</span></td>
                <td><code>{line.details == null ? "" : JSON.stringify(line.details)}</code></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {next && <button type="button" className="secondary" onClick={() => void load(next)}>{t("common.more")}</button>}
    </>
  );
}

export default function JournalPage() {
  return (
    <AdminFrame title={t("journal.title")} intro={t("journal.intro")} permission={JOURNAL_READ} current="journal">
      <JournalScreen />
    </AdminFrame>
  );
}
