import { auth } from "@/auth";
import { redirect } from "next/navigation";
import { SubscriptionHero } from "@/features/my-subscription/components/subscription-hero";
import { BillingActionsCard } from "@/features/my-subscription/components/billing-actions";
import { TopUpsCard } from "@/features/my-subscription/components/top-ups-card";
import { RenewalCard } from "@/features/my-subscription/components/renewal-card";
import { CheckoutReturn } from "@/features/my-subscription/components/checkout-return";
import { InvoicesList } from "@/features/my-subscription/components/invoices-list";

export default async function MySubscriptionPage({
  searchParams,
}: {
  searchParams: Promise<{ checkout?: string | string[] }>;
}) {
  const session = await auth();
  if (!session?.user) {
    redirect("/login");
  }

  const { checkout } = await searchParams;
  const isAdmin = session.user.role === "CompanyAdmin";

  return (
    <div className="flex flex-1 flex-col gap-5 p-4 md:p-6">
      {(checkout === "plan" || checkout === "topup") && <CheckoutReturn kind={checkout} />}
      <SubscriptionHero />

      {isAdmin && (
        <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1.25fr)_minmax(0,1fr)]">
          <div className="grid gap-5">
            <RenewalCard />
            <BillingActionsCard />
            <TopUpsCard />
          </div>
          <InvoicesList />
        </div>
      )}
    </div>
  );
}
