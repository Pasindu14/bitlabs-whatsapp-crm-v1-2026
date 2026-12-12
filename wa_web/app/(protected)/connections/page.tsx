import { redirect } from "next/navigation";
import { auth } from "@/auth";
import { PageHero, totalOf } from "@/components/page-hero";
import {
  getConnectionsAction,
  getEmbeddedSignupConfigAction,
} from "@/features/connections/actions/connections-actions";
import { ConnectWhatsAppButton } from "@/features/connections/components/connect-whatsapp-button";
import { ConnectionsView } from "@/features/connections/components/connections-view";

export default async function ConnectionsPage() {
  const session = await auth();
  if (session?.user?.role !== "CompanyAdmin") {
    redirect("/unauthorized");
  }

  const [res, esRes] = await Promise.all([getConnectionsAction(), getEmbeddedSignupConfigAction()]);
  const all = res.success ? res.data : null;
  // Self-serve onboarding shows only once the platform's Meta config id is set (API env).
  const es = esRes.success && esRes.data.enabled && esRes.data.appId && esRes.data.configId ? esRes.data : null;
  const healthy = all ? all.filter((c) => c.status === "Connected").length : null;

  return (
    <div className="flex flex-1 flex-col gap-5 p-4 md:p-6">
      <PageHero
        title="Connections"
        description="The WhatsApp business numbers your company sends from. Each one is checked regularly so you know it can still send."
        facts={[
          { label: "Numbers", value: all ? all.length : null },
          { label: "Working", value: healthy, tone: "green" },
          ...(all && healthy !== null && all.length - healthy > 0
            ? [{ label: "Need attention", value: all.length - healthy, tone: "red" as const }]
            : []),
        ]}
      >
        {es && (
          <ConnectWhatsAppButton
            appId={es.appId!}
            configId={es.configId!}
            graphApiVersion={es.graphApiVersion}
            label={all && all.length > 0 ? "Connect another number" : "Connect WhatsApp"}
          />
        )}
      </PageHero>
      <ConnectionsView canSelfConnect={!!es} />
    </div>
  );
}
