"use client";

import { useEffect, useMemo, useState } from "react";
import { useForm, Controller } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useQuery } from "@tanstack/react-query";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Spinner } from "@/components/ui/spinner";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Badge } from "@/components/ui/badge";
import { queryKeys } from "@/lib/hooks/query-keys";
import { getTemplatesAction } from "@/features/templates/actions/template-actions";
import { getContactListsAction } from "@/features/contact-lists/actions/contact-list-actions";
import { getContactsAction } from "@/features/contacts/actions/contact-actions";
import {
  createCampaignSchema,
  updateCampaignSchema,
  type CreateCampaignInput,
} from "@/features/campaigns/schema/campaign-schema";
import type { Campaign } from "@/features/campaigns/types";
import { CampaignVariableMapping } from "@/features/campaigns/components/campaign-variable-mapping";
import {
  defaultMapping,
  parseMapping,
  serializeMapping,
  templateSlots,
  unfilledSlots,
  type VariableMapping,
} from "@/features/campaigns/lib/variable-mapping";

interface CampaignFormProps {
  mode: "create" | "edit";
  defaultValues?: Campaign;
  onSubmit: (data: CreateCampaignInput) => void;
  isLoading: boolean;
  fieldErrors?: Record<string, string> | null;
}

type TargetMode = "lists" | "contacts";

/**
 * Convert a stored UTC ISO timestamp into the "YYYY-MM-DDTHH:mm" string a datetime-local input
 * expects, using the viewer's LOCAL wall-clock components — so editing shows the same local time
 * the user originally picked (mirrors the schema's local→UTC conversion on submit).
 */
function toLocalDatetimeInput(iso: string): string {
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

export function CampaignForm({
  mode,
  defaultValues,
  onSubmit,
  isLoading,
  fieldErrors,
}: CampaignFormProps) {
  const [targetMode, setTargetMode] = useState<TargetMode>(
    defaultValues?.contactIds && defaultValues.contactIds.length > 0 ? "contacts" : "lists"
  );

  const {
    register,
    handleSubmit,
    control,
    watch,
    setValue,
    setError,
    clearErrors,
    formState: { errors },
  } = useForm<CreateCampaignInput>({
    resolver: zodResolver(mode === "create" ? createCampaignSchema : updateCampaignSchema),
    defaultValues: {
      name: defaultValues?.name ?? "",
      templateId: defaultValues?.templateId ?? "",
      contactListIds: defaultValues?.contactListIds ?? [],
      contactIds: defaultValues?.contactIds ?? [],
      variableMapping: defaultValues?.variableMapping ?? "{}",
      scheduleType: defaultValues?.scheduleType ?? "Immediate",
      // datetime-local requires "YYYY-MM-DDTHH:mm" in LOCAL time — convert the stored UTC instant
      // back to the viewer's local wall clock so editing shows the time they originally picked.
      scheduledAt: defaultValues?.scheduledAt
        ? toLocalDatetimeInput(defaultValues.scheduledAt)
        : null,
      recurrenceCron: defaultValues?.recurrenceCron ?? null,
      // Off by default: imported customers who already consented get opt-in recorded at import
      // ("Mark all as opted-in"), so the consent gate passes without this override.
      overrideConsentGate: defaultValues?.overrideConsentGate ?? false,
    },
  });

  const scheduleType = watch("scheduleType");
  const templateId = watch("templateId");
  const [mapping, setMapping] = useState<VariableMapping>(() =>
    parseMapping(defaultValues?.variableMapping)
  );
  const selectedListIds = watch("contactListIds") ?? [];
  const selectedContactIds = watch("contactIds") ?? [];

  // Load approved templates for the picker. pageSize 100 = the API's cap, so approved templates
  // past the 50th are not silently dropped. retry: 1 — the default 3 retries with backoff left the
  // picker empty for ~7s on a transient failure with nothing on screen to explain why.
  const {
    data: templatesData,
    isPending: templatesLoading,
    isError: templatesFailed,
    error: templatesError,
    refetch: refetchTemplates,
    isFetching: templatesFetching,
  } = useQuery({
    queryKey: queryKeys.templates.list({ page: 1, pageSize: 100, status: "Approved" }),
    queryFn: async () => {
      const res = await getTemplatesAction({ page: 1, pageSize: 100, status: "Approved" });
      if (!res.success) throw new Error(res.error);
      return res.data.items;
    },
    retry: 1,
  });

  // Load contact lists
  const { data: listsData } = useQuery({
    queryKey: queryKeys.contactLists.list({ page: 1, pageSize: 100 }),
    queryFn: async () => {
      const res = await getContactListsAction({ page: 1, pageSize: 100 });
      if (!res.success) throw new Error(res.error);
      return res.data.items;
    },
  });

  // Load contacts (for individual selection)
  const [contactSearch, setContactSearch] = useState("");
  const { data: contactsData } = useQuery({
    queryKey: queryKeys.contacts.list({ page: 1, pageSize: 30, search: contactSearch }),
    queryFn: async () => {
      const res = await getContactsAction({
        page: 1,
        pageSize: 30,
        search: contactSearch || undefined,
      });
      if (!res.success) throw new Error(res.error);
      return res.data.items;
    },
    enabled: targetMode === "contacts",
  });

  // Which {{n}} the chosen template needs. {{1}} defaults to the contact's name; a stored choice wins.
  const selectedTemplate = templatesData?.find((t) => t.id === templateId);
  const slots = useMemo(() => templateSlots(selectedTemplate?.components), [selectedTemplate]);
  const effectiveMapping = useMemo(
    () => ({ ...defaultMapping(slots), ...mapping }),
    [slots, mapping]
  );

  const handleMappingChange = (next: VariableMapping) => {
    setMapping(next);
    clearErrors("variableMapping");
  };

  // Meta rejects a send whose parameter count doesn't match the template (error 132000), so every
  // variable must have a value before the campaign is saved.
  const submit = handleSubmit((data) => {
    const missing = unfilledSlots(effectiveMapping, slots);
    if (missing.length > 0) {
      setError("variableMapping", {
        message: `Choose a value for ${missing.join(", ")}`,
      });
      return;
    }
    onSubmit({ ...data, variableMapping: serializeMapping(effectiveMapping, slots) });
  });

  useEffect(() => {
    if (fieldErrors) {
      for (const [field, message] of Object.entries(fieldErrors)) {
        setError(field as keyof CreateCampaignInput, { message });
      }
    }
  }, [fieldErrors, setError]);

  // When switching target mode, clear the other side
  const handleTargetModeChange = (mode: TargetMode) => {
    setTargetMode(mode);
    if (mode === "lists") setValue("contactIds", []);
    else setValue("contactListIds", []);
  };

  const toggleList = (id: string) => {
    const current = selectedListIds;
    const next = current.includes(id)
      ? current.filter((x) => x !== id)
      : [...current, id];
    setValue("contactListIds", next);
  };

  const toggleContact = (id: string) => {
    const current = selectedContactIds;
    const next = current.includes(id)
      ? current.filter((x) => x !== id)
      : [...current, id];
    setValue("contactIds", next);
  };

  return (
    <form onSubmit={submit} className="space-y-5">
      {/* Name */}
      <div className="space-y-2">
        <Label htmlFor="name">Campaign name</Label>
        <Input id="name" placeholder="March promo blast" {...register("name")} />
        {errors.name && <p className="text-xs text-destructive">{errors.name.message}</p>}
      </div>

      {/* Template */}
      <div className="space-y-2">
        <Label>Template</Label>
        <Controller
          control={control}
          name="templateId"
          render={({ field }) => (
            <Select
              value={field.value}
              onValueChange={(v) => {
                field.onChange(v);
                // A different template has different variables: start its mapping fresh.
                setMapping({});
                clearErrors("variableMapping");
              }}
            >
              <SelectTrigger className="w-full" disabled={templatesLoading}>
                <SelectValue
                  placeholder={
                    templatesLoading ? "Loading templates…" : "Select an approved template"
                  }
                />
              </SelectTrigger>
              <SelectContent>
                {templatesData?.length === 0 && (
                  <p className="px-2 py-1.5 text-sm text-muted-foreground">
                    No approved templates yet.
                  </p>
                )}
                {templatesData?.map((t) => (
                  <SelectItem key={t.id} value={t.id}>
                    {t.name} — {t.language}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          )}
        />
        {templatesFailed && (
          <div className="flex items-center gap-2 text-xs text-destructive">
            <span>Couldn&apos;t load templates{templatesError?.message ? `: ${templatesError.message}` : "."}</span>
            <Button
              type="button"
              size="sm"
              variant="outline"
              className="h-6 px-2 text-xs"
              disabled={templatesFetching}
              onClick={() => refetchTemplates()}
            >
              {templatesFetching ? <Spinner className="size-3" /> : "Retry"}
            </Button>
          </div>
        )}
        {errors.templateId && (
          <p className="text-xs text-destructive">{errors.templateId.message}</p>
        )}
      </div>

      <CampaignVariableMapping
        slots={slots}
        value={effectiveMapping}
        onChange={handleMappingChange}
        bodyText={selectedTemplate?.components?.body?.text}
        error={errors.variableMapping?.message}
      />

      {/* Target mode toggle */}
      <div className="space-y-3">
        <Label>Send to</Label>
        <div className="flex gap-2">
          <Button
            type="button"
            size="sm"
            variant={targetMode === "lists" ? "default" : "outline"}
            onClick={() => handleTargetModeChange("lists")}
          >
            Contact lists
          </Button>
          <Button
            type="button"
            size="sm"
            variant={targetMode === "contacts" ? "default" : "outline"}
            onClick={() => handleTargetModeChange("contacts")}
          >
            Individual contacts
          </Button>
        </div>

        {/* List multi-select */}
        {targetMode === "lists" && (
          <div className="space-y-2">
            <div className="rounded-md border max-h-48 overflow-y-auto divide-y">
              {listsData?.length === 0 && (
                <p className="p-3 text-sm text-muted-foreground">No contact lists found.</p>
              )}
              {listsData?.map((list) => (
                <Label
                  key={list.id}
                  className="flex items-center gap-3 px-3 py-2 cursor-pointer hover:bg-muted/40 font-normal leading-normal"
                >
                  <Checkbox
                    checked={selectedListIds.includes(list.id)}
                    onCheckedChange={() => toggleList(list.id)}
                  />
                  <div className="min-w-0 flex-1">
                    <div className="text-sm font-medium truncate">{list.name}</div>
                    {list.description && (
                      <div className="text-xs text-muted-foreground truncate">{list.description}</div>
                    )}
                  </div>
                  <Badge variant="secondary" className="shrink-0 text-xs">
                    {list.contactCount}
                  </Badge>
                </Label>
              ))}
            </div>
            {selectedListIds.length > 0 && (
              <p className="text-xs text-muted-foreground">
                {selectedListIds.length} list{selectedListIds.length !== 1 ? "s" : ""} selected
              </p>
            )}
            {errors.contactListIds && (
              <p className="text-xs text-destructive">{errors.contactListIds.message}</p>
            )}
          </div>
        )}

        {/* Individual contacts multi-select */}
        {targetMode === "contacts" && (
          <div className="space-y-2">
            <Input
              placeholder="Search contacts..."
              value={contactSearch}
              onChange={(e) => setContactSearch(e.target.value)}
              className="h-8 text-sm"
            />
            <div className="rounded-md border max-h-48 overflow-y-auto divide-y">
              {contactsData?.length === 0 && (
                <p className="p-3 text-sm text-muted-foreground">No contacts found.</p>
              )}
              {contactsData?.map((contact) => (
                <Label
                  key={contact.id}
                  className="flex items-center gap-3 px-3 py-2 cursor-pointer hover:bg-muted/40 font-normal leading-normal"
                >
                  <Checkbox
                    checked={selectedContactIds.includes(contact.id)}
                    onCheckedChange={() => toggleContact(contact.id)}
                  />
                  <div className="min-w-0 flex-1">
                    <div className="text-sm font-medium truncate">{contact.name}</div>
                    <div className="text-xs text-muted-foreground">{contact.phone}</div>
                  </div>
                </Label>
              ))}
            </div>
            {selectedContactIds.length > 0 && (
              <p className="text-xs text-muted-foreground">
                {selectedContactIds.length} contact{selectedContactIds.length !== 1 ? "s" : ""}{" "}
                selected
              </p>
            )}
            {errors.contactIds && (
              <p className="text-xs text-destructive">{errors.contactIds.message}</p>
            )}
          </div>
        )}
      </div>

      {/* Consent override — compliance-sensitive, styled as a warning */}
      <Controller
        control={control}
        name="overrideConsentGate"
        render={({ field }) => (
          <Label className="flex items-start gap-3 rounded-md border border-destructive/40 bg-destructive/5 p-3 cursor-pointer font-normal leading-normal">
            <Checkbox
              className="mt-0.5"
              checked={field.value ?? false}
              onCheckedChange={(v) => field.onChange(v === true)}
            />
            <div className="space-y-1">
              <div className="text-sm font-medium text-destructive">
                Send to contacts without recorded opt-in
              </div>
              <p className="text-xs text-muted-foreground">
                Bypasses the consent gate. Only enable if you have proof of consent on file outside
                this system. Messaging non-consenting contacts risks your WhatsApp number being
                banned. Opted-out contacts are still never messaged.
              </p>
            </div>
          </Label>
        )}
      />

      {/* Schedule type */}
      <div className="space-y-2">
        <Label>Schedule</Label>
        <Controller
          control={control}
          name="scheduleType"
          render={({ field }) => (
            <Select value={field.value} onValueChange={field.onChange}>
              <SelectTrigger className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="Immediate">Send immediately on launch</SelectItem>
                <SelectItem value="OneTime">Schedule for a specific date/time</SelectItem>
                <SelectItem value="Recurring">Recurring (cron)</SelectItem>
              </SelectContent>
            </Select>
          )}
        />

        {scheduleType === "Immediate" && (
          <p className="text-xs text-muted-foreground">
            Launch is only permitted between 8:00 AM and 8:00 PM UAE time (GST).
          </p>
        )}

        {scheduleType === "OneTime" && (
          <div className="space-y-1">
            <Label htmlFor="scheduledAt" className="text-xs text-muted-foreground">
              Send date and time (your local time)
            </Label>
            <Input
              id="scheduledAt"
              type="datetime-local"
              {...register("scheduledAt")}
            />
            <p className="text-xs text-muted-foreground">
              Sends are only permitted between 8:00 AM and 8:00 PM UAE time (GST).
            </p>
            {errors.scheduledAt && (
              <p className="text-xs text-destructive">{errors.scheduledAt.message}</p>
            )}
          </div>
        )}

        {scheduleType === "Recurring" && (
          <div className="space-y-1">
            <Label htmlFor="recurrenceCron" className="text-xs text-muted-foreground">
              Cron expression (e.g. <code>0 9 * * 1</code> = every Monday at 9am UTC)
            </Label>
            <Input
              id="recurrenceCron"
              placeholder="0 9 * * 1"
              {...register("recurrenceCron")}
            />
            {errors.recurrenceCron && (
              <p className="text-xs text-destructive">{errors.recurrenceCron.message}</p>
            )}
          </div>
        )}
      </div>

      <Button type="submit" className="w-full" disabled={isLoading}>
        {isLoading ? (
          <>
            <Spinner className="mr-2 size-4" />
            {mode === "create" ? "Creating…" : "Updating…"}
          </>
        ) : mode === "create" ? (
          "Create Campaign"
        ) : (
          "Update Campaign"
        )}
      </Button>
    </form>
  );
}
