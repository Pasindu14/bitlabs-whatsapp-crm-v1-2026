"use server";

import { headers } from "next/headers";
import { createAction } from "@/lib/actions/wrapper";
import { MySubscriptionService } from "@/features/my-subscription/services/my-subscription-service";
import type { CheckoutInput } from "@/features/my-subscription/types";

const COMPANY_ADMIN = "CompanyAdmin";

// Any authenticated company user may read their own subscription. No role restriction —
// the API resolves CompanyId from the JWT and the global query filter enforces isolation.
export const getMySubscriptionAction = createAction(
  { name: "getMySubscriptionAction", requireAuth: true },
  async () => {
    return MySubscriptionService.getCurrent();
  }
);

export const getInvoicesAction = createAction(
  { name: "getInvoicesAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async () => {
    return MySubscriptionService.getInvoices();
  }
);

export const getSubscriptionHistoryAction = createAction(
  { name: "getSubscriptionHistoryAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async () => {
    return MySubscriptionService.getSubscriptionHistory();
  }
);

export const getAvailablePlansAction = createAction(
  { name: "getAvailablePlansAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async () => {
    return MySubscriptionService.getAvailablePlans();
  }
);

export const getAvailableTopUpsAction = createAction(
  { name: "getAvailableTopUpsAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async () => {
    return MySubscriptionService.getAvailableTopUps();
  }
);

/** Who is agreeing, for the consent record. The API only ever sees this server, so it has to be told. */
async function customerOrigin() {
  const h = await headers();
  return {
    clientIp: h.get("x-forwarded-for")?.split(",")[0].trim().slice(0, 64) || undefined,
    userAgent: h.get("user-agent")?.slice(0, 512) || undefined,
  };
}

export const startPlanCheckoutAction = createAction(
  { name: "startPlanCheckoutAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (input: CheckoutInput) => {
    return MySubscriptionService.startCheckout("plan", { ...input, ...(await customerOrigin()) });
  }
);

export const startTopUpCheckoutAction = createAction(
  { name: "startTopUpCheckoutAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (input: CheckoutInput) => {
    return MySubscriptionService.startCheckout("topUp", { ...input, ...(await customerOrigin()) });
  }
);

export const setRenewalAction = createAction(
  { name: "setRenewalAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (on: boolean) => {
    return MySubscriptionService.setRenewal(on);
  }
);

export const createPortalSessionAction = createAction(
  { name: "createPortalSessionAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async () => {
    return MySubscriptionService.createPortalSession();
  }
);
