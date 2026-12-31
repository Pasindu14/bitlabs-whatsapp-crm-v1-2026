"use client";

import { Switch } from "@/components/ui/switch";
import { useSetCompanyChatbot } from "@/features/companies/hooks/use-companies";
import type { Company } from "@/features/companies/types";

/** Switches one company's chatbot on or off, straight from the companies table. */
export function ChatbotSwitch({ company }: { company: Company }) {
  const { mutate, isPending, variables } = useSetCompanyChatbot();

  return (
    <Switch
      // While saving, show where the switch is going rather than where it was.
      checked={isPending ? variables.enabled : company.chatbotEnabled}
      disabled={isPending}
      onCheckedChange={(enabled) => mutate({ id: company.id, enabled })}
      aria-label={`Chatbot for ${company.name}`}
    />
  );
}
