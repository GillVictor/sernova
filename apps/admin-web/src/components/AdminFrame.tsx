"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { t, type MessageKey } from "@/i18n";
import { SECTIONS, hasPermission } from "@/lib/permissions";
import { useCurrentUser, useSession } from "@/lib/session";
import { Icon } from "./Icon";
import { RequirePermission } from "./RequirePermission";

/**
 * Frame of every admin screen (lot 8, restyled by D84): back to the login page without a session,
 * the menu of the sections the admin may open (D33), the title, then the screen,
 * shown only with its permission. The server stays the authority (403).
 */
export function AdminFrame({
  title,
  intro,
  permission,
  current,
  children,
}: {
  title: string;
  intro?: string;
  /** Permission of the screen; none for the dashboard. */
  permission?: string;
  /** Menu key of the screen (e.g. "users"). */
  current?: string;
  children: ReactNode;
}) {
  const { client, authenticated, setAuthenticated } = useSession();
  const router = useRouter();
  const { me, error } = useCurrentUser();

  useEffect(() => {
    if (!authenticated) router.replace("/login");
  }, [authenticated, router]);

  if (!authenticated) return null;

  async function logout() {
    await client.logout().catch(() => undefined);
    setAuthenticated(false);
  }

  const sections = SECTIONS.filter((s) => hasPermission(me?.permissions, s.permission));
  const name = me?.user.displayName ?? "";
  return (
    <div className="layout">
      <nav className="menu" aria-label={t("nav.menu")}>
        <div className="menu__brand">
          <span className="brand">{t("app.brand")}</span>
          <span className="badge">{t("app.space")}</span>
        </div>
        <ul>
          <li>
            <Link href="/" aria-current={current === "home" ? "page" : undefined}>
              <Icon name="home" />
              <span>{t("nav.home")}</span>
            </Link>
          </li>
          {sections.map((s) => (
            <li key={s.href}>
              <Link href={s.href} aria-current={current === s.key ? "page" : undefined}>
                <Icon name={s.key} />
                <span>{t(`nav.${s.key}` as MessageKey)}</span>
              </Link>
            </li>
          ))}
        </ul>
        <div className="menu__user">
          {me && (
            <div className="menu__who">
              <span className="avatar" aria-hidden="true">{initials(name)}</span>
              <span className="menu__name">{name}</span>
            </div>
          )}
          <button type="button" className="ghost" onClick={logout}>
            <Icon name="logout" size={18} />
            {t("home.logout")}
          </button>
        </div>
      </nav>
      <main className="page">
        <header className="page__head">
          <h1>{title}</h1>
          {intro && <p className="muted">{intro}</p>}
        </header>
        {error && <p className="field__error" role="alert">{error}</p>}
        {!error &&
          (permission ? (
            <RequirePermission permissions={me ? me.permissions : null} code={permission}>
              {children}
            </RequirePermission>
          ) : (
            children
          ))}
      </main>
    </div>
  );
}

/** "Admin Démo" → "AD". */
export function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return "?";
  return parts.slice(0, 2).map((p) => p[0]!.toUpperCase()).join("");
}

/** "12 déc. 2026, 14:05" in the browser's time zone. */
export function formatDate(iso: string | null | undefined): string {
  if (!iso) return t("common.none");
  return new Intl.DateTimeFormat("fr-FR", { dateStyle: "medium", timeStyle: "short" }).format(new Date(iso));
}

/** A small hook-free helper to show a server error, a notice and a loading state in one place. */
export function Status({ error, notice }: { error?: string | null; notice?: string | null }) {
  return (
    <>
      {error && <p className="field__error" role="alert">{error}</p>}
      {notice && <p className="notice" role="status">{notice}</p>}
    </>
  );
}
