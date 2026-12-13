import { redirect } from "next/navigation";
import { auth } from "@/auth";
import { PageHero } from "@/components/page-hero";
import { PlanFeatureGate } from "@/features/bot/components/plan-feature-gate";
import { ClinicCrmSwitchesView } from "@/features/clinic-crm/components/clinic-crm-settings";
import { QuickRepliesSettings } from "@/features/conversations/components/quick-replies-settings";

/**
 * CompanyAdmin-only company settings: the inbox's quick replies, then Clinic CRM, which the superadmin switches
 * on per plan (manage_clinic_crm); add new sections below it. Independent of the chatbot plan.
 */
export default async function SettingsPage() {
  const session = await auth();
  if (session?.user?.role !== "CompanyAdmin") {
    redirect("/unauthorized");
  }

  return (
    <div className="flex flex-1 flex-col gap-5 p-4 md:p-6">
      <PageHero title="Settings" description="Company-wide switches for this workspace." />
      <QuickRepliesSettings />
      <PlanFeatureGate feature="clinicCrm">
        <ClinicCrmSwitchesView />
      </PlanFeatureGate>
    </div>
  );
}
