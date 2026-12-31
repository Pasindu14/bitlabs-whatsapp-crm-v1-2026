"use client";

import { toast } from "sonner";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { queryKeys } from "@/lib/hooks/query-keys";
import { handleErrorToast } from "@/lib/hooks/use-error-toast";
import type { ActionFailure } from "@/lib/types/actions";
import type { CheckoutInput } from "@/features/my-subscription/types";
import {
  getMySubscriptionAction,
  getInvoicesAction,
  getSubscriptionHistoryAction,
  getAvailablePlansAction,
  getAvailableTopUpsAction,
  startPlanCheckoutAction,
  startTopUpCheckoutAction,
  setRenewalAction,
  createPortalSessionAction,
} from "@/features/my-subscription/actions/my-subscription-actions";

/** The caller's own active subscription + usage. `hasSubscription` is false when none. */
export function useMySubscription() {
  return useQuery({
    queryKey: queryKeys.mySubscription.current(),
    queryFn: async () => {
      const res = await getMySubscriptionAction();
      if (!res.success) throw new Error(res.error);
      return res.data;
    },
    staleTime: 30_000,
  });
}

/** CompanyAdmin — invoice history from Stripe. */
export function useInvoices() {
  return useQuery({
    queryKey: queryKeys.mySubscription.invoices(),
    queryFn: async () => {
      const res = await getInvoicesAction();
      if (!res.success) throw new Error(res.error);
      return res.data;
    },
    staleTime: 60_000,
  });
}

/** CompanyAdmin — every SuperAdmin plan assignment/change for the caller's company (manual counterpart to Stripe invoices). */
export function useSubscriptionHistory() {
  return useQuery({
    queryKey: queryKeys.mySubscription.subscriptionHistory(),
    queryFn: async () => {
      const res = await getSubscriptionHistoryAction();
      if (!res.success) throw new Error(res.error);
      return res.data;
    },
    staleTime: 60_000,
  });
}

/** CompanyAdmin — plans purchasable via self-service checkout. */
export function useAvailablePlans() {
  return useQuery({
    queryKey: queryKeys.mySubscription.availablePlans(),
    queryFn: async () => {
      const res = await getAvailablePlansAction();
      if (!res.success) throw new Error(res.error);
      return res.data;
    },
    staleTime: 5 * 60_000,
  });
}

/** CompanyAdmin — one-time top-ups. Empty when there is no running plan to add them to. */
export function useAvailableTopUps() {
  return useQuery({
    queryKey: queryKeys.mySubscription.availableTopUps(),
    queryFn: async () => {
      const res = await getAvailableTopUpsAction();
      if (!res.success) throw new Error(res.error);
      return res.data;
    },
    staleTime: 60_000,
  });
}

/** Sends the customer to Stripe. On failure the offers reload, because the usual cause is a changed price. */
function useCheckout(start: typeof startPlanCheckoutAction) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (input: CheckoutInput) => {
      const res = await start(input);
      if (!res.success) throw res;
      return res.data;
    },
    onSuccess: (url) => window.location.assign(url),
    onError: (error: ActionFailure) => {
      handleErrorToast(error, "payment", "start");
      qc.invalidateQueries({ queryKey: queryKeys.mySubscription.all });
    },
  });
}

export const usePlanCheckout = () => useCheckout(startPlanCheckoutAction);
export const useTopUpCheckout = () => useCheckout(startTopUpCheckoutAction);

/** Turns automatic renewal on or off. */
export function useSetRenewal() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (on: boolean) => {
      const res = await setRenewalAction(on);
      if (!res.success) throw res;
      return res.data;
    },
    onSuccess: (_, on) => {
      toast.success(on ? "Renewal is back on." : "Renewal cancelled. Your card won't be charged again.");
      qc.invalidateQueries({ queryKey: queryKeys.mySubscription.all });
    },
    onError: (error: ActionFailure) => handleErrorToast(error, "renewal", "change"),
  });
}

/** Opens Stripe's own page, where the customer can change their card. */
export function useOpenBillingPortal() {
  return useMutation({
    mutationFn: async () => {
      const res = await createPortalSessionAction();
      if (!res.success) throw res;
      return res.data;
    },
    onSuccess: (url) => window.location.assign(url),
    onError: (error: ActionFailure) => handleErrorToast(error, "billing page", "open"),
  });
}
