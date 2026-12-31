import type { BillingInterval } from "@/features/plans/types";

/** Re-export the shared Subscription/SubscriptionPurchase shapes — the tenant reads return the same DTOs. */
export type {
  Subscription,
  SubscriptionStatus,
  SubscriptionPurchase,
  SubscriptionPurchaseMode,
} from "@/features/subscriptions/types";

/** A Stripe invoice as returned by GET /my-subscription/invoices. */
export interface Invoice {
  id: string;
  stripeInvoiceId: string;
  amountPaid: number;
  currency: string;
  status: string;
  paidAt: string | null;
  hostedInvoiceUrl: string | null;
  invoicePdfUrl: string | null;
  createdAt: string;
}

/** A plan this company can buy by card, as returned by GET /my-subscription/available-plans. */
export interface AvailablePlan {
  id: string;
  name: string;
  /** Messages per billing period, whatever its length. */
  monthlyMessageQuota: number;
  price: number;
  currency: string;
  billingInterval: BillingInterval;
  billingIntervalCount: number;
  consentText: string;
}

/** A one-time top-up this company can buy now, as returned by GET /my-subscription/available-top-ups. */
export interface AvailableTopUp {
  id: string;
  name: string;
  description: string | null;
  extraMessages: number;
  price: number;
  currency: string;
  validUntil: string;
  consentText: string;
}

/** What the customer agreed to. `consentText` must be exactly what the API sent. */
export interface CheckoutInput {
  itemId: string;
  consentText: string;
}
