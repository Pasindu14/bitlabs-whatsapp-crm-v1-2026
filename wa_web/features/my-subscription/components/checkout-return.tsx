"use client";

import { useEffect } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { queryKeys } from "@/lib/hooks/query-keys";

/** Seconds after returning from Stripe at which to look again: its confirmation reaches us separately. */
const CHECK_AGAIN_AT = [1, 3, 6, 12, 25];

/** Rendered when Stripe sends the customer back after paying. Refreshes the page's data until the payment shows. */
export function CheckoutReturn({ kind }: { kind: "plan" | "topup" }) {
  const qc = useQueryClient();

  useEffect(() => {
    toast.success(
      kind === "plan" ? "Payment received. Your plan starts in a few seconds." : "Payment received. Your messages are added in a few seconds.",
      { id: "checkout-return" },
    );
    const timers = CHECK_AGAIN_AT.map((s) =>
      setTimeout(() => qc.invalidateQueries({ queryKey: queryKeys.mySubscription.all }), s * 1000),
    );
    // Drop ?checkout= without a navigation, so a refresh doesn't announce the payment again.
    window.history.replaceState(null, "", window.location.pathname);
    return () => timers.forEach(clearTimeout);
  }, [kind, qc]);

  return null;
}
