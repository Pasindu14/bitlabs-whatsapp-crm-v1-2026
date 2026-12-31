export const BILLING_INTERVALS = ["Week", "Month", "Year"] as const;
export type BillingInterval = (typeof BILLING_INTERVALS)[number];

/** A plan tier as returned by wa_api (mirrors PlanResponse). */
export interface Plan {
  id: string;
  name: string;
  monthlyMessageQuota: number;
  price: number;
  currency: string;
  featureFlags: string[];
  isOnline: boolean;
  billingInterval: BillingInterval;
  billingIntervalCount: number;
  /** When set, only this company can see and buy the plan. */
  onlyForCompanyId: string | null;
  isActive: boolean;
  createdAt: string;
  // Index signature required by the @data-table ExportableData constraint.
  [key: string]: string | number | boolean | string[] | null | undefined;
}

/** Filters/pagination the list endpoint accepts. */
export interface PlanListParams {
  page: number;
  pageSize: number;
  search?: string;
  sortBy?: string;
  sortOrder?: "asc" | "desc";
}
