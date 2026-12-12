import { redirect } from "next/navigation";
import { auth } from "@/auth";
import { env } from "@/lib/env";
import { Inbox } from "@/features/conversations/components/inbox";

export default async function InboxPage() {
  const session = await auth();
  if (session?.user?.role !== "CompanyAdmin") {
    redirect("/unauthorized");
  }

  // The browser can't use the server's internal API address, so pass the public one for the SignalR hub.
  return <Inbox apiUrl={env.PUBLIC_API_URL} />;
}
