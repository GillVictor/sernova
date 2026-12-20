import fr from "./fr.json";

type Messages = typeof fr;

/** Dotted paths to string leaves, e.g. "login.fields.phone.help". */
type Leaves<T, P extends string = ""> = {
  [K in keyof T & string]: T[K] extends string
    ? `${P}${K}`
    : Leaves<T[K], `${P}${K}.`>;
}[keyof T & string];

export type MessageKey = Leaves<Messages>;

const messages: Messages = fr;

/** Returns the French text for a key, replacing {placeholders}. */
export function t(key: MessageKey, params: Record<string, string | number> = {}): string {
  const value = resolve(messages, key.split("."));
  if (typeof value !== "string") return key;
  return value.replace(/\{(\w+)\}/g, (_, name) => String(params[name] ?? `{${name}}`));
}

/**
 * Walks the message tree. A leaf name may itself hold dots, as the permission
 * codes do ("permissionNames.users.manage"): a part that is not a node is
 * joined with the next ones.
 */
function resolve(node: unknown, parts: string[]): unknown {
  if (parts.length === 0) return node;
  if (typeof node !== "object" || node === null) return undefined;
  const record = node as Record<string, unknown>;
  for (let n = 1; n <= parts.length; n++) {
    const name = parts.slice(0, n).join(".");
    if (name in record) {
      const found = resolve(record[name], parts.slice(n));
      if (found !== undefined) return found;
    }
  }
  return undefined;
}

export { messages };

/**
 * Label of a server enum value under a group (e.g. "prestations.nature"), or the
 * raw value when the group has no entry: a new server value never shows a key.
 */
export function label(group: string, value: string | null | undefined): string {
  if (!value) return t("common.none");
  const text = t(`${group}.${value}` as MessageKey);
  return text === `${group}.${value}` ? value : text;
}
