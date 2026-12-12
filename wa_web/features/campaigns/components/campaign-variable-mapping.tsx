"use client";

import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  TEXT_PREFIX,
  sourceKind,
  type VariableMapping,
  type VariableSlot,
  type VariableSource,
} from "@/features/campaigns/lib/variable-mapping";

interface CampaignVariableMappingProps {
  slots: VariableSlot[];
  value: VariableMapping;
  onChange: (next: VariableMapping) => void;
  /** Body text, shown so the user sees where each variable lands. */
  bodyText?: string;
  error?: string;
}

/** One row per template placeholder: what each recipient's {{n}} is filled with. */
export function CampaignVariableMapping({
  slots,
  value,
  onChange,
  bodyText,
  error,
}: CampaignVariableMappingProps) {
  if (slots.length === 0) return null;

  const setSource = (key: string, kind: VariableSource) => {
    const current = value[key];
    const next =
      kind === "text"
        ? current?.startsWith(TEXT_PREFIX)
          ? current
          : TEXT_PREFIX
        : kind;
    onChange({ ...value, [key]: next });
  };

  return (
    <div className="space-y-3">
      <div className="space-y-1">
        <Label>Template variables</Label>
        <p className="text-xs text-muted-foreground">
          Choose what each variable is filled with for every recipient.
        </p>
        {bodyText && (
          <p className="rounded-md border bg-muted/40 px-3 py-2 text-xs whitespace-pre-wrap">
            {bodyText}
          </p>
        )}
      </div>

      <div className="space-y-2">
        {slots.map((slot) => {
          const source = value[slot.key];
          const kind = sourceKind(source);
          return (
            <div key={slot.key} className="flex flex-wrap items-center gap-2">
              <span className="w-24 shrink-0 font-mono text-xs">{slot.label}</span>
              <Select value={kind ?? ""} onValueChange={(v) => setSource(slot.key, v as VariableSource)}>
                <SelectTrigger className="w-44">
                  <SelectValue placeholder="Choose a value" />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="Name">Contact name</SelectItem>
                  <SelectItem value="Phone">Phone number</SelectItem>
                  <SelectItem value="text">Fixed text</SelectItem>
                </SelectContent>
              </Select>
              {kind === "text" && (
                <Input
                  className="h-9 min-w-40 flex-1"
                  placeholder="Same text for everyone"
                  maxLength={120}
                  value={source!.slice(TEXT_PREFIX.length)}
                  onChange={(e) => onChange({ ...value, [slot.key]: TEXT_PREFIX + e.target.value })}
                />
              )}
            </div>
          );
        })}
      </div>

      {error && <p className="text-xs text-destructive">{error}</p>}
    </div>
  );
}
