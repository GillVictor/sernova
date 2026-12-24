"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { AdminFrame, Status, formatDate } from "@/components/AdminFrame";
import { TextField } from "@/components/TextField";
import { t } from "@/i18n";
import type { Parameter } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/messages";
import { SETTINGS_MANAGE } from "@/lib/permissions";
import { useSession } from "@/lib/session";

function ParameterRow({ p, onSaved }: { p: Parameter; onSaved: (updated: Parameter) => void }) {
  const { client } = useSession();
  const [editing, setEditing] = useState(false);
  const [value, setValue] = useState(p.value);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      onSaved(await client.updateParameter(p.key, value.trim())); // EP-095
      setEditing(false);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <article className="panel" aria-label={p.key}>
      <div className="row">
        <div>
          <h2><code>{p.key}</code></h2>
          <p>{p.description}</p>
        </div>
        <strong className="count">{p.value} {p.unit}</strong>
      </div>
      <p className="muted">{t("parameters.modified", { date: formatDate(p.modifiedAt) })}</p>
      <Status error={error} />
      {editing ? (
        <form onSubmit={submit}>
          <TextField form="parameters" name="value" value={value} onChange={(e) => setValue(e.target.value)} required />
          <button type="submit" disabled={busy}>{busy ? t("common.saving") : t("common.save")}</button>{" "}
          <button type="button" className="secondary" disabled={busy} onClick={() => { setEditing(false); setValue(p.value); }}>{t("common.cancel")}</button>
        </form>
      ) : (
        <button type="button" className="secondary" onClick={() => setEditing(true)}>{t("parameters.edit")}</button>
      )}
    </article>
  );
}

function ParametersScreen() {
  const { client } = useSession();
  const [items, setItems] = useState<Parameter[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setItems(await client.listParameters()); // EP-094
    } catch (e) {
      setError(errorMessage(e));
    }
  }, [client]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <>
      <Status error={error} notice={notice} />
      {items === null
        ? !error && <p>{t("common.loading")}</p>
        : items.map((p) => (
            <ParameterRow key={p.key} p={p} onSaved={(u) => {
              setNotice(t("parameters.saved", { key: u.key, value: `${u.value} ${u.unit}` }));
              setItems((list) => (list ?? []).map((x) => (x.key === u.key ? u : x)));
            }} />
          ))}
    </>
  );
}

export default function ParametersPage() {
  return (
    <AdminFrame title={t("parameters.title")} intro={t("parameters.intro")} permission={SETTINGS_MANAGE} current="parameters">
      <ParametersScreen />
    </AdminFrame>
  );
}
