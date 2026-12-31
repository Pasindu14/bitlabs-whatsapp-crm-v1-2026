"use client";

import { useState } from "react";
import Link from "next/link";
import { Lock } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import { Spinner } from "@/components/ui/spinner";

export interface ConsentOffer {
  title: string;
  facts: { label: string; value: string }[];
  /** The exact sentence from the API. It is stored as the customer's agreement, so never reword it here. */
  consentText: string;
}

interface ConsentDialogProps {
  offer: ConsentOffer;
  isPending: boolean;
  onAgree: () => void;
  onClose: () => void;
}

/**
 * The last stop before Stripe's payment page: what is charged, how often, and a box the customer has to tick
 * themselves. Mount it only while open and keyed by `consentText`, so new terms always start with an empty box.
 */
export function ConsentDialog({ offer, isPending, onAgree, onClose }: ConsentDialogProps) {
  const [agreed, setAgreed] = useState(false);

  return (
    <Dialog open onOpenChange={(open) => !open && !isPending && onClose()}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{offer.title}</DialogTitle>
          <DialogDescription>Check the details, then pay by card on Stripe&apos;s secure page.</DialogDescription>
        </DialogHeader>

        <dl className="divide-y rounded-xl border px-4 text-[14px]">
          {offer.facts.map((f) => (
            <div key={f.label} className="flex justify-between gap-4 py-2.5">
              <dt className="text-muted-foreground">{f.label}</dt>
              <dd className="text-right font-medium tabular-nums">{f.value}</dd>
            </div>
          ))}
        </dl>

        <Label htmlFor="billing-consent" className="flex cursor-pointer items-start gap-3 text-[13px] leading-relaxed font-normal">
          <Checkbox
            id="billing-consent"
            className="mt-0.5"
            checked={agreed}
            disabled={isPending}
            onCheckedChange={(c) => setAgreed(c === true)}
          />
          <span>{offer.consentText}</span>
        </Label>
        <p className="text-[12.5px] text-muted-foreground">
          Read the{" "}
          <Link href="/legal#refunds" target="_blank" className="underline underline-offset-2">
            refund and cancellation policy
          </Link>
          .
        </p>

        <DialogFooter>
          <Button variant="outline" onClick={onClose} disabled={isPending}>
            Not now
          </Button>
          <Button onClick={onAgree} disabled={!agreed || isPending}>
            {isPending ? <Spinner data-icon="inline-start" /> : <Lock data-icon="inline-start" />}
            Agree and pay
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
