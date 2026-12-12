import type { TemplateComponents } from "@/features/templates/types";

// Mirrors wa_api CampaignVariables: the stored mapping is {"header":{"1":src},"body":{"1":src,...}}
// where src is "Name", "Phone" or "text:<fixed value>".

export type VariableSource = "Name" | "Phone" | "text";

export interface VariableSlot {
  /** "body_1", "header_1" — the key the API resolves. */
  key: string;
  section: "header" | "body";
  index: number;
  /** "{{1}}" or "header {{1}}" — what the user sees. */
  label: string;
}

export type VariableMapping = Record<string, string>;

export const TEXT_PREFIX = "text:";

const PLACEHOLDER = /\{\{(\d+)\}\}/g;

function maxIndex(text: string | null | undefined): number {
  if (!text) return 0;
  let max = 0;
  for (const m of text.matchAll(PLACEHOLDER)) max = Math.max(max, Number(m[1]));
  return max;
}

/** Every placeholder the template needs filled, header first. */
export function templateSlots(components: TemplateComponents | null | undefined): VariableSlot[] {
  if (!components) return [];
  const slots: VariableSlot[] = [];
  const header = components.header;
  if (header?.type === "text" && maxIndex(header.text) > 0) {
    slots.push({ key: "header_1", section: "header", index: 1, label: "Header {{1}}" });
  }
  const count = maxIndex(components.body?.text);
  for (let i = 1; i <= count; i++) {
    slots.push({ key: `body_${i}`, section: "body", index: i, label: `{{${i}}}` });
  }
  return slots;
}

/** Flatten the stored JSON into "body_1" → source. Malformed JSON → empty. */
export function parseMapping(json: string | null | undefined): VariableMapping {
  const result: VariableMapping = {};
  if (!json) return result;
  try {
    const root = JSON.parse(json) as Record<string, Record<string, unknown>>;
    for (const [section, entries] of Object.entries(root ?? {})) {
      if (!entries || typeof entries !== "object") continue;
      for (const [index, source] of Object.entries(entries)) {
        if (typeof source === "string") result[`${section}_${index}`] = source;
      }
    }
  } catch {
    // fall through to empty
  }
  return result;
}

/** Serialize only the slots the template has, so a template switch drops stale keys. */
export function serializeMapping(mapping: VariableMapping, slots: VariableSlot[]): string {
  const out: Record<string, Record<string, string>> = {};
  for (const slot of slots) {
    const source = mapping[slot.key];
    if (!source) continue;
    (out[slot.section] ??= {})[String(slot.index)] = source;
  }
  return JSON.stringify(out);
}

/** Sensible starting mapping: {{1}} is the customer's name by convention. */
export function defaultMapping(slots: VariableSlot[]): VariableMapping {
  const mapping: VariableMapping = {};
  for (const slot of slots) if (slot.index === 1) mapping[slot.key] = "Name";
  return mapping;
}

export function sourceKind(source: string | undefined): VariableSource | undefined {
  if (source === "Name" || source === "Phone") return source;
  if (source?.startsWith(TEXT_PREFIX)) return "text";
  return undefined;
}

/** Labels of slots still missing a usable value. Empty = ready to save. */
export function unfilledSlots(mapping: VariableMapping, slots: VariableSlot[]): string[] {
  return slots
    .filter((slot) => {
      const source = mapping[slot.key];
      const kind = sourceKind(source);
      if (!kind) return true;
      return kind === "text" && source!.slice(TEXT_PREFIX.length).trim() === "";
    })
    .map((slot) => slot.label);
}
