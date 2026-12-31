"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { formatDirhamFirst, formatUsdApprox } from "@/features/fx/format";
import { useUsdToAedRate } from "@/features/fx/hooks/use-fx";
import { ConsentDialog } from "@/features/my-subscription/components/consent-dialog";
import { formatCount, formatDay, formatMoney, formatPeriod } from "@/features/my-subscription/format";
import { useAvailablePlans, useMySubscription, usePlanCheckout } from "@/features/my-subscription/hooks/use-my-subscription";
import type { AvailablePlan } from "@/features/my-subscription/types";
import { cn } from "@/lib/utils";

/** CompanyAdmin only. The plans we have put online, each activated through the consent dialog. */
export function BillingActionsCard() {
  const { data: plans, isLoading, isError } = useAvailablePlans();
  const { data: fxRate } = useUsdToAedRate();
  const { data: current } = useMySubscription();
  const [chosenId, setChosenId] = useState<string | null>(null);
  const checkout = usePlanCheckout();

  const paysByCard = Boolean(current?.paidByCard);
  // Looked up, not copied, so an open dialog follows a price change instead of showing the old one.
  const chosen = plans?.find((p) => p.id === chosenId);

  return (
    <Card className="rounded-xl">
      <CardHeader>
        <CardTitle className="text-[15px]">Plans</CardTitle>
        <CardDescription>
          {paysByCard
            ? "To change plan, cancel renewal and activate the new one when your current plan ends."
            : "Pay by card. Your plan renews by itself until you cancel."}
        </CardDescription>
      </CardHeader>

      <CardContent className="space-y-4">
        {isLoading ? (
          <div className="grid gap-3 sm:grid-cols-2">
            {[1, 2].map((i) => (
              <Skeleton key={i} className="h-36 w-full rounded-xl" />
            ))}
          </div>
        ) : isError ? (
          <p className="text-sm text-destructive">Plans couldn&apos;t load. Refresh the page to try again.</p>
        ) : !plans?.length ? (
          <p className="rounded-xl border border-dashed px-4 py-8 text-center text-sm text-muted-foreground">
            There are no plans to buy here yet. Ask your platform administrator to add one.
          </p>
        ) : (
          <div className="grid gap-3 sm:grid-cols-2">
            {plans.map((plan) => {
              const dirhamFirst = formatDirhamFirst(plan.price, plan.currency, fxRate?.rate);
              const usdApprox = !dirhamFirst ? formatUsdApprox(plan.price, plan.currency, fxRate?.rate) : null;
              const isCurrent = current?.hasSubscription && current.planId === plan.id;
              const period = formatPeriod(plan.billingInterval, plan.billingIntervalCount);
              return (
                <div
                  key={plan.id}
                  className={cn(
                    "relative flex flex-col gap-4 rounded-xl border p-5 transition-colors",
                    isCurrent ? "border-primary/50 bg-[#f1f8f3] dark:bg-primary/10" : "bg-card hover:border-primary/30",
                  )}
                >
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <p className="text-[16px] font-medium">{plan.name}</p>
                      <p className="mt-0.5 text-[13px] text-muted-foreground">
                        {formatCount(plan.monthlyMessageQuota)} messages every {period}
                      </p>
                    </div>
                    {isCurrent && (
                      <span className="rounded-full bg-primary px-2 py-0.5 text-[11px] font-medium text-primary-foreground">
                        Your plan
                      </span>
                    )}
                  </div>

                  <div>
                    {/* Dirhams lead for the UAE audience, but the USD line below is the real charge. */}
                    <p className="text-[1.75rem] leading-none font-light tracking-[-0.02em] tabular-nums">
                      {dirhamFirst ? `≈ ${dirhamFirst.aed}` : formatMoney(plan.price, plan.currency)}
                      <span className="ml-1 text-[13px] text-muted-foreground">every {period}</span>
                    </p>
                    {dirhamFirst ? (
                      <p className="mt-1 text-[12px] text-muted-foreground">{dirhamFirst.usd} charged in USD</p>
                    ) : (
                      usdApprox && <p className="mt-1 text-[12px] text-muted-foreground">{usdApprox}</p>
                    )}
                  </div>

                  {!paysByCard && (
                    <Button size="sm" onClick={() => setChosenId(plan.id)} className="mt-auto self-start rounded-full">
                      Activate subscription
                    </Button>
                  )}
                </div>
              );
            })}
          </div>
        )}

        {/* Whichever currency isn't the plan's own is a conversion, not the charge. */}
        {fxRate && plans?.some((p) => ["USD", "AED"].includes(p.currency?.toUpperCase())) && (
          <p className="text-[12px] leading-relaxed text-muted-foreground">
            Prices marked ≈ are a guide, converted at {fxRate.rate} AED per USD. You pay in the plan&apos;s own
            currency, and your bank may add its own conversion fee.
          </p>
        )}
      </CardContent>

      {chosen && (
        <ConsentDialog
          key={chosen.consentText}
          offer={{
            title: `Activate ${chosen.name}`,
            facts: [
              { label: "Charged today", value: formatMoney(chosen.price, chosen.currency) },
              {
                label: "Then",
                value: `${formatMoney(chosen.price, chosen.currency)} every ${formatPeriod(chosen.billingInterval, chosen.billingIntervalCount)}`,
              },
              { label: "Next charge", value: formatDay(nextCharge(chosen).toISOString()) },
              { label: "Messages", value: `${formatCount(chosen.monthlyMessageQuota)} each time` },
              ...(current?.hasSubscription && current.messagesRemaining > 0
                ? [{ label: "Carried over, once", value: `${formatCount(current.messagesRemaining)} messages` }]
                : []),
            ],
            consentText: chosen.consentText,
          }}
          isPending={checkout.isPending || checkout.isSuccess}
          onAgree={() => checkout.mutate({ itemId: chosen.id, consentText: chosen.consentText })}
          onClose={() => setChosenId(null)}
        />
      )}
    </Card>
  );
}

/** Same rule as Stripe: a month on from the 31st lands on the last day of a shorter month. */
function nextCharge(plan: AvailablePlan): Date {
  const next = new Date();
  if (plan.billingInterval === "Week") {
    next.setDate(next.getDate() + 7 * plan.billingIntervalCount);
    return next;
  }
  const day = next.getDate();
  next.setMonth(next.getMonth() + plan.billingIntervalCount * (plan.billingInterval === "Year" ? 12 : 1));
  if (next.getDate() !== day) next.setDate(0);
  return next;
}
