"use client";

import { useState } from "react";
import { CreditCard } from "lucide-react";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Spinner } from "@/components/ui/spinner";
import { formatDay } from "@/features/my-subscription/format";
import { useMySubscription, useOpenBillingPortal, useSetRenewal } from "@/features/my-subscription/hooks/use-my-subscription";

/** CompanyAdmin only. Shown while the plan is paid by card: next charge, change card, cancel or resume renewal. */
export function RenewalCard() {
  const { data: sub } = useMySubscription();
  const setRenewal = useSetRenewal();
  const portal = useOpenBillingPortal();
  const [confirming, setConfirming] = useState(false);

  if (!sub?.paidByCard || !sub.currentPeriodEnd) return null;

  const end = formatDay(sub.currentPeriodEnd);
  const failed = Boolean(sub.paymentFailedAt);

  return (
    <Card className="rounded-xl">
      <CardHeader>
        <CardTitle className="text-[15px]">Card payments</CardTitle>
        <CardDescription>
          {failed
            ? "Your last renewal payment is still due."
            : sub.autoRenews
              ? `Your card is charged again on ${end}.`
              : `Renewal is off. Your plan works until ${end}, and your card won't be charged again.`}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {failed && sub.accessEndsAt && (
          <Alert variant="destructive">
            <CreditCard />
            <AlertTitle>Your card payment didn&apos;t go through</AlertTitle>
            <AlertDescription>
              {new Date(sub.accessEndsAt) > new Date()
                ? `Update your card before ${formatDay(sub.accessEndsAt)} to keep sending. We'll keep trying it in the meantime.`
                : "Sending has stopped. Update your card and it starts again once the payment goes through."}
            </AlertDescription>
          </Alert>
        )}

        <div className="flex flex-wrap gap-2">
          <Button size="sm" variant={failed ? "default" : "outline"} className="rounded-full" disabled={portal.isPending} onClick={() => portal.mutate()}>
            {portal.isPending ? <Spinner data-icon="inline-start" /> : <CreditCard data-icon="inline-start" />}
            Update card
          </Button>
          {sub.autoRenews ? (
            <Button size="sm" variant="ghost" className="rounded-full" disabled={setRenewal.isPending} onClick={() => setConfirming(true)}>
              Cancel renewal
            </Button>
          ) : (
            <Button size="sm" variant="ghost" className="rounded-full" disabled={setRenewal.isPending} onClick={() => setRenewal.mutate(true)}>
              {setRenewal.isPending && <Spinner data-icon="inline-start" />}
              Turn renewal back on
            </Button>
          )}
        </div>
      </CardContent>

      <AlertDialog open={confirming} onOpenChange={setConfirming}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Cancel renewal?</AlertDialogTitle>
            <AlertDialogDescription>
              {failed
                ? "We'll stop trying your card and your plan ends now, because the current period hasn't been paid for."
                : `Your card won't be charged again. Your plan and top-ups keep working until ${end}.`}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={setRenewal.isPending}>Keep renewal</AlertDialogCancel>
            <AlertDialogAction
              disabled={setRenewal.isPending}
              onClick={(e) => {
                e.preventDefault();
                setRenewal.mutate(false, { onSettled: () => setConfirming(false) });
              }}
            >
              {setRenewal.isPending && <Spinner data-icon="inline-start" />}
              Cancel renewal
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}
