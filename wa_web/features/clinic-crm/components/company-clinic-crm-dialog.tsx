"use client";

import { useState } from "react";
import { PlugZap, Unplug } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Skeleton } from "@/components/ui/skeleton";
import { Spinner } from "@/components/ui/spinner";
import {
  useCompanyClinicCrm,
  useDeleteCompanyClinicCrm,
  useSaveCompanyClinicCrm,
  useTestCompanyClinicCrm,
} from "@/features/clinic-crm/hooks/use-company-clinic-crm";
import type { ClinicCrmSettings } from "@/features/clinic-crm/types";

/**
 * SuperAdmin: connect one company to its clinic's CRM — the API address, client ID and secret. The company
 * admin only gets the on/off switches (Settings page), and only once the plan carries the Clinic CRM feature.
 */
export function CompanyClinicCrmDialog({
  companyId,
  companyName,
  onClose,
}: {
  companyId: string | null;
  companyName: string;
  onClose: () => void;
}) {
  const { data: settings, isLoading } = useCompanyClinicCrm(companyId);

  return (
    <Dialog open={companyId !== null} onOpenChange={(open) => (open ? undefined : onClose())}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>Clinic CRM — {companyName}</DialogTitle>
          <DialogDescription>
            The link to this company&apos;s clinic CRM. The company admin never sees these details; they only
            switch the connection and the new-message notifications on or off.
          </DialogDescription>
        </DialogHeader>

        {companyId && (isLoading || !settings) ? (
          <Skeleton className="h-56 w-full rounded-xl" />
        ) : companyId && settings ? (
          // Keyed on what was saved, so a save or a disconnect remounts the form with the new values.
          <ConnectionForm
            key={[settings.configured, settings.baseUrl, settings.clientId, settings.hasSecret].join("|")}
            companyId={companyId}
            settings={settings}
          />
        ) : null}
      </DialogContent>
    </Dialog>
  );
}

function ConnectionForm({ companyId, settings }: { companyId: string; settings: ClinicCrmSettings }) {
  const save = useSaveCompanyClinicCrm(companyId);
  const test = useTestCompanyClinicCrm(companyId);
  const remove = useDeleteCompanyClinicCrm(companyId);

  const [baseUrl, setBaseUrl] = useState(settings.baseUrl ?? "");
  const [clientId, setClientId] = useState(settings.clientId ?? "");
  const [clientSecret, setClientSecret] = useState("");

  const canSave =
    baseUrl.trim().length > 0 &&
    clientId.trim().length > 0 &&
    (settings.hasSecret || clientSecret.trim().length > 0) &&
    !save.isPending;

  function submit() {
    if (!canSave) return;
    save.mutate({
      baseUrl: baseUrl.trim(),
      clientId: clientId.trim(),
      clientSecret: clientSecret.trim() || null,
      // A new connection starts on with notifications off; an existing one keeps what the admin chose.
      isEnabled: settings.configured ? settings.isEnabled : true,
      notifyOnMessages: settings.configured ? settings.notifyOnMessages : false,
    });
  }

  return (
    <div className="space-y-4">
      <div className="flex items-center gap-2 text-sm">
        {!settings.configured ? (
          <Badge variant="outline">Not connected</Badge>
        ) : settings.lastError ? (
          <Badge variant="destructive">Problem</Badge>
        ) : settings.lastSuccessAt ? (
          <Badge>Connected</Badge>
        ) : (
          <Badge variant="secondary">Not tested yet</Badge>
        )}
        {settings.configured ? (
          <span className="text-muted-foreground">
            {settings.isEnabled ? "Switched on" : "Switched off"} by the company
            {settings.isEnabled && settings.notifyOnMessages ? " · notifying on new messages" : ""}
          </span>
        ) : null}
      </div>

      <div className="space-y-2">
        <Label htmlFor="company-crm-base-url">API address</Label>
        <Input
          id="company-crm-base-url"
          placeholder="https://…/api/bot"
          value={baseUrl}
          onChange={(e) => setBaseUrl(e.target.value)}
          aria-invalid={!!save.fieldErrors?.baseUrl}
        />
        {save.fieldErrors?.baseUrl ? (
          <p className="text-sm text-destructive">{save.fieldErrors.baseUrl}</p>
        ) : null}
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <div className="space-y-2">
          <Label htmlFor="company-crm-client-id">Client ID</Label>
          <Input
            id="company-crm-client-id"
            placeholder="gdc_…"
            value={clientId}
            onChange={(e) => setClientId(e.target.value)}
            aria-invalid={!!save.fieldErrors?.clientId}
          />
        </div>
        <div className="space-y-2">
          <Label htmlFor="company-crm-client-secret">Client secret</Label>
          <Input
            id="company-crm-client-secret"
            type="password"
            autoComplete="off"
            placeholder={settings.hasSecret ? "Saved — leave blank to keep it" : "gds_…"}
            value={clientSecret}
            onChange={(e) => setClientSecret(e.target.value)}
          />
        </div>
      </div>

      {settings.lastError ? <p className="text-sm text-destructive">{settings.lastError}</p> : null}

      <div className="flex flex-wrap items-center gap-2">
        <Button type="button" onClick={submit} disabled={!canSave}>
          {save.isPending ? <Spinner className="mr-2 size-4" /> : null}
          Save
        </Button>
        <Button
          type="button"
          variant="outline"
          onClick={() => test.mutate()}
          disabled={!settings.configured || test.isPending}
        >
          {test.isPending ? <Spinner className="mr-2 size-4" /> : <PlugZap className="mr-2 size-4" />}
          Test connection
        </Button>
        {settings.configured ? (
          <Button
            type="button"
            variant="ghost"
            className="text-destructive hover:text-destructive"
            onClick={() => remove.mutate()}
            disabled={remove.isPending}
          >
            {remove.isPending ? <Spinner className="mr-2 size-4" /> : <Unplug className="mr-2 size-4" />}
            Disconnect
          </Button>
        ) : null}
      </div>
    </div>
  );
}
