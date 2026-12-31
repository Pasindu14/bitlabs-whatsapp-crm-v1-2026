import type { BillingInterval } from "@/features/plans/types";

export const formatMoney = (amount: number, currency: string) =>
  new Intl.NumberFormat("en-US", { style: "currency", currency, currencyDisplay: "code" }).format(amount);

export const formatCount = (n: number) => n.toLocaleString("en-US");

export const formatDay = (iso: string) =>
  new Intl.DateTimeFormat("en-US", { day: "numeric", month: "long", year: "numeric" }).format(new Date(iso));

/** "month", "3 months", "year": reads after "every" or "a". */
export function formatPeriod(interval: BillingInterval, count: number): string {
  const unit = interval.toLowerCase();
  return count === 1 ? unit : `${count} ${unit}s`;
}
