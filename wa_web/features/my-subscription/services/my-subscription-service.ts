import client, { type ApiSuccessBody } from "@/lib/api/client";
import { executeService } from "@/lib/services/wrapper";
import type { Subscription } from "@/features/subscriptions/types";
import type {
  Invoice,
  AvailablePlan,
  SubscriptionPurchase,
  AvailableTopUp,
  CheckoutInput,
} from "@/features/my-subscription/types";

/**
 * Talks to wa_api /api/v1/my-subscription. Any authenticated company user may read their
 * OWN subscription; CompanyId comes from the JWT (never the client).
 */
export const MySubscriptionService = {
  async getCurrent(): Promise<Subscription> {
    return executeService(
      { context: "MySubscriptionService", method: "getCurrent" },
      async () => {
        const res = await client.get<ApiSuccessBody<Subscription>>("/api/v1/my-subscription");
        return res.data.data;
      }
    );
  },

  async getInvoices(): Promise<Invoice[]> {
    return executeService(
      { context: "MySubscriptionService", method: "getInvoices" },
      async () => {
        const res = await client.get<ApiSuccessBody<Invoice[]>>("/api/v1/my-subscription/invoices");
        return res.data.data;
      }
    );
  },

  async getSubscriptionHistory(): Promise<SubscriptionPurchase[]> {
    return executeService(
      { context: "MySubscriptionService", method: "getSubscriptionHistory" },
      async () => {
        const res = await client.get<ApiSuccessBody<SubscriptionPurchase[]>>(
          "/api/v1/my-subscription/subscription-history"
        );
        return res.data.data;
      }
    );
  },

  async getAvailablePlans(): Promise<AvailablePlan[]> {
    return executeService(
      { context: "MySubscriptionService", method: "getAvailablePlans" },
      async () => {
        const res = await client.get<ApiSuccessBody<AvailablePlan[]>>("/api/v1/my-subscription/available-plans");
        return res.data.data;
      }
    );
  },

  async getAvailableTopUps(): Promise<AvailableTopUp[]> {
    return executeService(
      { context: "MySubscriptionService", method: "getAvailableTopUps" },
      async () => {
        const res = await client.get<ApiSuccessBody<AvailableTopUp[]>>("/api/v1/my-subscription/available-top-ups");
        return res.data.data;
      }
    );
  },

  /** Records the consent and returns Stripe's payment page. */
  async startCheckout(
    kind: "plan" | "topUp",
    body: CheckoutInput & { clientIp?: string; userAgent?: string }
  ): Promise<string> {
    return executeService(
      { context: "MySubscriptionService", method: "startCheckout" },
      async () => {
        const path = kind === "plan" ? "checkout" : "top-up-checkout";
        const res = await client.post<ApiSuccessBody<{ url: string }>>(`/api/v1/my-subscription/${path}`, body);
        return res.data.data.url;
      }
    );
  },

  async setRenewal(on: boolean): Promise<Subscription> {
    return executeService(
      { context: "MySubscriptionService", method: "setRenewal" },
      async () => {
        const path = on ? "resume-renewal" : "cancel-renewal";
        const res = await client.post<ApiSuccessBody<Subscription>>(`/api/v1/my-subscription/${path}`, {});
        return res.data.data;
      }
    );
  },

  async createPortalSession(): Promise<string> {
    return executeService(
      { context: "MySubscriptionService", method: "createPortalSession" },
      async () => {
        const res = await client.post<ApiSuccessBody<{ url: string }>>("/api/v1/my-subscription/portal", {});
        return res.data.data.url;
      }
    );
  },
};
