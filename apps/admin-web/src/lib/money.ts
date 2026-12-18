import type { Money } from "@/lib/api/client";

/** Amounts travel as an integer in the smallest unit of their currency (Money, contract "Conventions"). */
export function formatMoney({ amount, currency }: Money): string {
  const format = new Intl.NumberFormat("fr-FR", { style: "currency", currency });
  const digits = format.resolvedOptions().maximumFractionDigits ?? 0;
  return format.format(amount / 10 ** digits);
}
