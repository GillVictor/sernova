"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { AdminFrame, Status, formatDate } from "@/components/AdminFrame";
import { CheckboxField } from "@/components/CheckboxField";
import type { FieldName } from "@/components/fieldTexts";
import { SelectField } from "@/components/SelectField";
import { TextField } from "@/components/TextField";
import { t, type MessageKey } from "@/i18n";
import type { AccountStatus, AdminUser } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/messages";
import { ALL_PERMISSIONS, PERMISSIONS_MANAGE, USERS_MANAGE, hasPermission } from "@/lib/permissions";
import { useCurrentUser, useSession } from "@/lib/session";

const MAX_REASON = 500; // SuspendValidator

function UserCard({ entry, canGrant, onDone }: { entry: AdminUser; canGrant: boolean; onDone: (message: string) => void }) {
  const { client } = useSession();
  const { user } = entry;
  const [mode, setMode] = useState<"idle" | "suspend" | "permissions">("idle");
  const [reason, setReason] = useState("");
  const [codes, setCodes] = useState<string[]>(entry.permissions ?? []);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function run(action: () => Promise<string>) {
    setBusy(true);
    setError(null);
    try {
      onDone(await action());
      setMode("idle");
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  function submitSuspend(event: FormEvent) {
    event.preventDefault();
    const trimmed = reason.trim();
    if (!trimmed) {
      setError(t("users.reasonRequired"));
      return;
    }
    void run(async () => {
      await client.suspendUser(user.id, trimmed); // EP-080
      return t("users.suspended", { name: user.displayName });
    });
  }

  function submitPermissions(event: FormEvent) {
    event.preventDefault();
    void run(async () => {
      await client.setPermissions(user.id, codes); // EP-082
      return t("users.permissionsSaved", { name: user.displayName });
    });
  }

  const held = entry.permissions ?? [];
  return (
    <article className="panel" aria-label={user.displayName}>
      <div className="row">
        <div>
          <h2>{user.displayName}</h2>
          <p className="muted">
            {user.phone}
            {user.email ? ` · ${user.email}` : ""}
          </p>
        </div>
        <span className={entry.status === "Suspendu" ? "pill pill--bad" : "pill pill--ok"}>{t(`users.status.${entry.status}` as MessageKey)}</span>
      </div>
      <p>{(entry.capacities ?? []).map((c) => t(`users.capacity.${c}` as MessageKey)).join(" · ")}</p>
      <p className="muted">
        {t("users.since", { date: formatDate(user.createdAt) })} ·{" "}
        {entry.lastLoginAt ? t("users.lastLogin", { date: formatDate(entry.lastLoginAt) }) : t("users.neverLogged")}
      </p>
      <p className="muted">
        {t("users.permissions")} :{" "}
        {held.length === 0 ? t("users.noPermission") : held.map((c) => t(`permissionNames.${c}` as MessageKey)).join(", ")}
      </p>
      <Status error={error} />
      {mode === "idle" && (
        <div className="actions">
          {entry.status === "Actif" ? (
            <button type="button" className="secondary" disabled={busy} onClick={() => setMode("suspend")}>{t("users.suspend")}</button>
          ) : (
            <button type="button" className="primary" disabled={busy}
              onClick={() => void run(async () => {
                await client.reactivateUser(user.id); // EP-081
                return t("users.reactivated", { name: user.displayName });
              })}>
              {t("users.reactivate")}
            </button>
          )}
          {canGrant && (
            <button type="button" className="secondary" disabled={busy} onClick={() => setMode("permissions")}>{t("users.editPermissions")}</button>
          )}
        </div>
      )}
      {mode === "suspend" && (
        <form onSubmit={submitSuspend}>
          <TextField form="users" name="reason" value={reason} maxLength={MAX_REASON} onChange={(e) => setReason(e.target.value)} />
          <button type="submit" disabled={busy}>{t("users.suspend")}</button>{" "}
          <button type="button" className="secondary" disabled={busy} onClick={() => setMode("idle")}>{t("common.cancel")}</button>
        </form>
      )}
      {mode === "permissions" && (
        <form onSubmit={submitPermissions}>
          <fieldset>
            <legend>{t("users.permissions")}</legend>
            <div className="checks">
              {ALL_PERMISSIONS.map((code) => (
                <CheckboxField key={code} form="permissionForm" name={code.replace(".", "_") as FieldName<"permissionForm">} checked={codes.includes(code)}
                  onChange={(e) => setCodes((c) => (e.target.checked ? [...c, code] : c.filter((x) => x !== code)))} />
              ))}
            </div>
          </fieldset>
          <button type="submit" disabled={busy}>{busy ? t("common.saving") : t("common.save")}</button>{" "}
          <button type="button" className="secondary" disabled={busy} onClick={() => setMode("idle")}>{t("common.cancel")}</button>
        </form>
      )}
    </article>
  );
}

function UsersScreen() {
  const { client } = useSession();
  const { me } = useCurrentUser();
  const [q, setQ] = useState("");
  const [status, setStatus] = useState<"" | AccountStatus>("");
  const [filters, setFilters] = useState<{ q?: string; status?: AccountStatus }>({});
  const [items, setItems] = useState<AdminUser[] | null>(null);
  const [next, setNext] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const reload = useCallback(async () => {
    try {
      const page = await client.listUsers(filters); // EP-079
      setItems(page.items);
      setNext(page.nextCursor ?? null);
      setError(null);
    } catch (e) {
      setError(errorMessage(e));
    }
  }, [client, filters]);

  useEffect(() => {
    void reload();
  }, [reload]);

  async function more() {
    if (!next) return;
    try {
      const page = await client.listUsers({ ...filters, cursor: next });
      setItems((list) => [...(list ?? []), ...page.items]);
      setNext(page.nextCursor ?? null);
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  function search(event: FormEvent) {
    event.preventDefault();
    setFilters({ q: q.trim() || undefined, status: status || undefined });
  }

  return (
    <>
      <form className="filters" onSubmit={search} role="search">
        <TextField form="users" name="q" value={q} onChange={(e) => setQ(e.target.value)} />
        <SelectField form="users" name="status" value={status} onChange={(e) => setStatus(e.target.value as "" | AccountStatus)}
          options={[{ value: "", label: t("users.allStatuses") }, { value: "Actif", label: t("users.status.Actif") }, { value: "Suspendu", label: t("users.status.Suspendu") }]} />
        <div className="field"><button type="submit">{t("journal.filter")}</button></div>
      </form>
      <Status error={error} notice={notice} />
      {items === null ? (
        !error && <p>{t("common.loading")}</p>
      ) : items.length === 0 ? (
        <p className="panel">{t("users.empty")}</p>
      ) : (
        items.map((u) => (
          <UserCard key={u.user.id} entry={u} canGrant={hasPermission(me?.permissions, PERMISSIONS_MANAGE)} onDone={(message) => {
            setNotice(message);
            void reload();
          }} />
        ))
      )}
      {next && <button type="button" className="secondary" onClick={() => void more()}>{t("common.more")}</button>}
    </>
  );
}

export default function UsersPage() {
  return (
    <AdminFrame title={t("users.title")} intro={t("users.intro")} permission={USERS_MANAGE} current="users">
      <UsersScreen />
    </AdminFrame>
  );
}
