"use client";

import { useState } from "react";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { useActiveCompanies } from "@/features/waba-connections/hooks/use-waba-connections";
import { ConnectWhatsAppButton } from "@/features/connections/components/connect-whatsapp-button";

interface Props {
  appId: string;
  configId: string;
  graphApiVersion: string;
}

/** SuperAdmin: run Meta's Embedded Signup on a company's behalf. The number is saved under the chosen company. */
export function ConnectForCompany({ appId, configId, graphApiVersion }: Props) {
  const { data: companies, isLoading } = useActiveCompanies();
  const [companyId, setCompanyId] = useState<string>("");

  return (
    <div className="flex flex-wrap items-center gap-2">
      <Select value={companyId} onValueChange={setCompanyId}>
        <SelectTrigger className="w-56" aria-label="Company to connect a number for">
          <SelectValue placeholder={isLoading ? "Loading companies…" : "Choose a company"} />
        </SelectTrigger>
        <SelectContent>
          {(companies ?? []).map((c) => (
            <SelectItem key={c.id} value={c.id}>
              {c.name}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
      {/* Keyed by company so a switch mid-flow starts clean. */}
      <ConnectWhatsAppButton
        key={companyId || "none"}
        appId={appId}
        configId={configId}
        graphApiVersion={graphApiVersion}
        companyId={companyId || undefined}
        disabled={!companyId}
      />
    </div>
  );
}
