"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { ConsentDialog } from "@/features/my-subscription/components/consent-dialog";
import { formatCount, formatDay, formatMoney } from "@/features/my-subscription/format";
import { useAvailableTopUps, useTopUpCheckout } from "@/features/my-subscription/hooks/use-my-subscription";

/** CompanyAdmin only. One-time message top-ups. Hidden when there is nothing to buy, which includes "no plan". */
export function TopUpsCard() {
  const { data: topUps } = useAvailableTopUps();
  const [chosenId, setChosenId] = useState<string | null>(null);
  const checkout = useTopUpCheckout();

  if (!topUps?.length) return null;

  // Looked up, not copied, so an open dialog follows a new end date or price instead of showing the old one.
  const chosen = topUps.find((t) => t.id === chosenId);

  return (
    <Card className="rounded-xl">
      <CardHeader>
        <CardTitle className="text-[15px]">Top-ups</CardTitle>
        <CardDescription>
          Extra messages for this period, paid once. Valid until your plan period ends on {formatDay(topUps[0].validUntil)}.
        </CardDescription>
      </CardHeader>
      <CardContent>
        <ul className="divide-y">
          {topUps.map((t) => (
            <li key={t.id} className="flex flex-wrap items-center justify-between gap-3 py-3 first:pt-0 last:pb-0">
              <div className="min-w-0">
                <p className="text-[14px] font-medium">{t.name}</p>
                <p className="text-[12.5px] text-muted-foreground">
                  {formatCount(t.extraMessages)} messages{t.description ? `. ${t.description}` : ""}
                </p>
              </div>
              <div className="flex items-center gap-3">
                <span className="text-[14px] tabular-nums">{formatMoney(t.price, t.currency)}</span>
                <Button size="sm" variant="outline" className="rounded-full" onClick={() => setChosenId(t.id)}>
                  Buy top-up
                </Button>
              </div>
            </li>
          ))}
        </ul>
      </CardContent>

      {chosen && (
        <ConsentDialog
          key={chosen.consentText}
          offer={{
            title: `Buy ${chosen.name}`,
            facts: [
              { label: "Charged once", value: formatMoney(chosen.price, chosen.currency) },
              { label: "Messages", value: formatCount(chosen.extraMessages) },
              { label: "Valid until", value: formatDay(chosen.validUntil) },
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
