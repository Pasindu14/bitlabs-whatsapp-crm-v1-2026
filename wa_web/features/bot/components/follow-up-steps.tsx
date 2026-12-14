"use client";

import { useState, type ReactNode } from "react";
import {
  Controller,
  useFieldArray,
  useWatch,
  type Control,
  type FieldErrors,
  type UseFormRegister,
} from "react-hook-form";
import Link from "next/link";
import { AlertTriangle, ChevronDown, Plus, Repeat, Sparkles, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { SectionCard } from "./section-card";
import { useApprovedTemplates } from "@/features/templates/hooks/use-templates";
import type { SaveBotProfileInput } from "@/features/bot/schema/bot-schema";

import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { cn } from "@/lib/utils";

/** A Select item cannot have an empty value, so "nothing picked" needs a stand-in. */
const NO_TEMPLATE = "__none__";

/**
 * Past this many hours a step needs a template. Meta's window is 24 hours from the CUSTOMER's last message,
 * but step delays count from the ASSISTANT's reply, which came a little later — so a "24 hour" step lands
 * just after the window has shut. 23 leaves an hour of margin.
 */
const FREE_TEXT_HOURS = 23;
const MAX_STEPS = 10;

type Step = SaveBotProfileInput["followUpSteps"][number];

const needsTemplate = (step: Pick<Step, "delayMinutes"> | undefined) =>
  (step?.delayMinutes ?? 0) > FREE_TEXT_HOURS * 60;

const hours = (h: number) => h * 60;

/**
 * Ready-made sequences. They only fill the form: every step stays editable, and nothing is saved until
 * "Save assistant". Within the window the assistant rewrites the script in its own words, so these are
 * written as the gist, not a verbatim message. Later steps still need the company's own approved template.
 */
const PRESETS: {
  id: string;
  name: string;
  summary: string;
  steps: Omit<Step, "templateId" | "variableOverrides" | "enabled">[];
}[] = [
  {
    id: "gentle",
    name: "Gentle check-in",
    summary: "2 steps at 6 and 22 hours. No template needed.",
    steps: [
      {
        delayMinutes: hours(6),
        message: "Hi! Just checking you got everything you needed. Any questions I can help with?",
      },
      {
        delayMinutes: hours(22),
        message:
          "Hi again — happy to help whenever you're ready. Would you like me to share prices or hold a time for you?",
      },
    ],
  },
  {
    id: "booking",
    name: "Booking push",
    summary: "4 steps over 5 days. Days 2 and 5 need a template.",
    steps: [
      {
        delayMinutes: hours(6),
        message: "Following up on your question — would you like me to book you in? I can check today's free times.",
      },
      {
        delayMinutes: hours(20),
        message:
          "Hi! Slots this week are filling up. Shall I hold one for you? Just tell me a day that suits you.",
      },
      {
        delayMinutes: hours(48),
        message: "Hi {{1}}, still interested? Reply and we'll find a time that works for you.",
      },
      {
        delayMinutes: hours(120),
        message: "Hi {{1}}, last check-in from us. Reply any time if you'd like to book.",
      },
    ],
  },
  {
    id: "offer",
    name: "Offer reminder",
    summary: "3 steps ending with an offer. Day 3 needs a template.",
    steps: [
      {
        delayMinutes: hours(6),
        message: "Hi! Did you get a chance to look at the details? Happy to answer anything.",
      },
      {
        delayMinutes: hours(22),
        message:
          "Just so you know, our current offer is still on. Want me to reserve it for you before it ends?",
      },
      {
        delayMinutes: hours(72),
        message: "Hi {{1}}, our offer ends soon. Reply YES and we'll reserve it for you.",
      },
    ],
  },
];

/**
 * The follow-up sequence a quiet customer gets. Delays are entered in hours and stored in minutes,
 * and every delay counts from the assistant's last reply — so "Day 4" is 96 whatever the steps before
 * it say.
 *
 * A step holds BOTH a script and a template, and the clock decides which is used: inside Meta's
 * 24-hour window the assistant rewrites the script, outside it only an approved template can be sent.
 * So a step past 23 hours (see FREE_TEXT_HOURS) without a template is saved, but skipped when it comes due.
 */
export function FollowUpSteps({
  control,
  register,
  errors,
  footer,
}: {
  control: Control<SaveBotProfileInput>;
  register: UseFormRegister<SaveBotProfileInput>;
  errors: FieldErrors<SaveBotProfileInput>;
  /** The section's save button. */
  footer?: ReactNode;
}) {
  const hasErrors = Boolean(errors.followUpSteps);
  const { fields, append, remove, replace } = useFieldArray({
    control,
    name: "followUpSteps",
  });
  const { data: templates } = useApprovedTemplates();
  const steps = useWatch({ control, name: "followUpSteps" });
  const [pendingPreset, setPendingPreset] = useState<(typeof PRESETS)[number] | null>(null);

  const enabled = useWatch({ control, name: "followUpsEnabled" }) ?? true;
  const skipped = (steps ?? []).filter((st) => st.enabled !== false && needsTemplate(st) && !st.templateId).length;

  const applyPreset = (preset: (typeof PRESETS)[number]) =>
    replace(preset.steps.map((st) => ({ ...st, templateId: null, variableOverrides: [], enabled: true })));

  const choosePreset = (preset: (typeof PRESETS)[number]) => {
    // Replacing someone's own steps without asking would throw away their wording.
    if ((steps ?? []).some((st) => st.message?.trim())) setPendingPreset(preset);
    else applyPreset(preset);
  };

  return (
    <SectionCard
      title="Follow-up messages"
      icon={Repeat}
      tone="purple"
      description={
        <>
          If a customer goes quiet, the assistant sends these in order and stops as soon as they
          reply or book. Within 24 hours it rewrites your wording in its own words; after that
          WhatsApp only allows an approved template, so pick one for the later steps. With no steps,
          it sends one nudge after six hours.
        </>
      }
      contentClassName="space-y-4"
      forceOpen={hasErrors}
    >
      <Controller
        control={control}
        name="followUpsEnabled"
        render={({ field: f }) => (
          <div className="flex items-center justify-between gap-4 rounded-lg border bg-muted/30 px-3 py-2.5">
            <div className="space-y-0.5">
              <Label htmlFor="follow-ups-enabled" className="text-sm font-medium">
                Send follow-ups
              </Label>
              <p className="text-xs text-muted-foreground">
                {f.value === false
                  ? "Off — a customer who goes quiet is never chased. Your steps stay saved."
                  : "On — quiet customers get the steps below, in order."}
              </p>
            </div>
            <Switch id="follow-ups-enabled" checked={f.value !== false} onCheckedChange={f.onChange} />
          </div>
        )}
      />

      {fields.map((field, index) => (
        <div
          key={field.id}
          className={cn(
            "space-y-2 rounded-lg border p-3 transition-opacity",
            (!enabled || steps?.[index]?.enabled === false) && "opacity-60",
          )}
        >
          <div className="flex items-end gap-3">
            <div className="w-40 space-y-1.5">
              <Label className="text-sm font-medium">Send after (hours)</Label>
              <Controller
                control={control}
                name={`followUpSteps.${index}.delayMinutes`}
                render={({ field: f }) => (
                  <Input
                    type="number"
                    min={1}
                    step="any"
                    value={f.value == null ? "" : +(f.value / 60).toFixed(2)}
                    onChange={(e) =>
                      f.onChange(
                        e.target.value === "" ? 0 : Math.round(Number(e.target.value) * 60),
                      )
                    }
                    onBlur={f.onBlur}
                  />
                )}
              />
            </div>
            <Controller
              control={control}
              name={`followUpSteps.${index}.enabled`}
              render={({ field: f }) => (
                <div className="ml-auto flex items-center gap-2 pb-2">
                  <Label htmlFor={`follow-up-${index}-enabled`} className="text-xs text-muted-foreground">
                    {f.value === false ? "Off" : "On"}
                  </Label>
                  <Switch
                    id={`follow-up-${index}-enabled`}
                    size="sm"
                    checked={f.value !== false}
                    onCheckedChange={f.onChange}
                    aria-label="Send this follow-up"
                  />
                </div>
              )}
            />
            <Button
              type="button"
              variant="ghost"
              size="icon"
              onClick={() => remove(index)}
              aria-label="Remove this follow-up"
            >
              <Trash2 className="size-4" />
            </Button>
          </div>
          <Textarea
            {...register(`followUpSteps.${index}.message`)}
            rows={2}
            placeholder="Anything else I can help with, or shall I set it up for you?"
          />

          {/* Past the window the script cannot be sent, so the template is the whole message. */}
          {needsTemplate(steps?.[index]) && (
            <div className="space-y-1.5 rounded-md bg-muted/50 p-2.5">
              <Label className="text-xs font-medium">
                Template to send (required past {FREE_TEXT_HOURS} hours)
              </Label>
              <Controller
                control={control}
                name={`followUpSteps.${index}.templateId`}
                render={({ field: f }) => (
                  <Select
                    value={f.value ?? NO_TEMPLATE}
                    onValueChange={(v) => f.onChange(v === NO_TEMPLATE ? null : v)}
                  >
                    <SelectTrigger className="w-full" onBlur={f.onBlur}>
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value={NO_TEMPLATE}>No template — this step will be skipped</SelectItem>
                      {(templates ?? []).map((t) => (
                        <SelectItem key={t.id} value={t.id}>
                          {t.name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
              {(templates ?? []).length === 0 ? (
                <p className="text-xs text-amber-600">
                  No approved templates yet.{" "}
                  <Link href="/templates" className="underline">
                    Create and submit one
                  </Link>{" "}
                  — Meta has to approve the wording before it can be sent.
                </p>
              ) : (
                <p className="text-xs text-muted-foreground">
                  The customer&apos;s first name fills {"{{1}}"}. Anything else is taken from your
                  business details, and the step is skipped rather than guessed at.
                </p>
              )}
            </div>
          )}
          {(errors.followUpSteps?.[index]?.delayMinutes?.message ||
            errors.followUpSteps?.[index]?.message?.message) && (
            <p className="text-xs text-destructive">
              {errors.followUpSteps?.[index]?.delayMinutes?.message ??
                errors.followUpSteps?.[index]?.message?.message}
            </p>
          )}
        </div>
      ))}

      {errors.followUpSteps?.message && (
        <p className="text-xs text-destructive">{errors.followUpSteps.message}</p>
      )}

      {enabled && skipped > 0 && (
        <p className="flex items-start gap-2 rounded-md bg-amber-50 px-3 py-2 text-xs text-amber-800 dark:bg-amber-500/10 dark:text-amber-200">
          <AlertTriangle className="mt-0.5 size-3.5 shrink-0" />
          {skipped === 1 ? "1 follow-up" : `${skipped} follow-ups`} past {FREE_TEXT_HOURS} hours{" "}
          {skipped === 1 ? "has" : "have"} no template, so {skipped === 1 ? "it" : "they"} will be skipped. Pick an
          approved template for {skipped === 1 ? "it" : "each"}.
        </p>
      )}

      <div className="flex flex-wrap gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={fields.length >= MAX_STEPS}
          onClick={() => {
            // Read the live values, not the field-array snapshot, so an edited delay is respected.
            const last = steps?.length ? (steps[steps.length - 1].delayMinutes ?? 0) : 0;
            // Every 6 hours after the last step, starting at 6.
            append({
              delayMinutes: last > 0 ? last + hours(6) : hours(6),
              message: "",
              templateId: null,
              variableOverrides: [],
              enabled: true,
            });
          }}
        >
          <Plus className="mr-2 size-4" />
          Add follow-up
        </Button>

        <DropdownMenu>
          <DropdownMenuTrigger asChild>
            <Button type="button" variant="outline" size="sm">
              <Sparkles className="mr-2 size-4" />
              Use a ready-made sequence
              <ChevronDown className="ml-1 size-3.5 opacity-60" />
            </Button>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="start" className="w-72">
            <DropdownMenuLabel className="text-xs font-normal text-muted-foreground">
              Fills the steps below. Edit anything, then save.
            </DropdownMenuLabel>
            {PRESETS.map((preset) => (
              <DropdownMenuItem
                key={preset.id}
                onSelect={() => choosePreset(preset)}
                className="flex flex-col items-start gap-0.5 py-2"
              >
                <span className="text-sm font-medium">{preset.name}</span>
                <span className="text-xs text-muted-foreground">{preset.summary}</span>
              </DropdownMenuItem>
            ))}
          </DropdownMenuContent>
        </DropdownMenu>
      </div>

      <AlertDialog open={!!pendingPreset} onOpenChange={(o) => !o && setPendingPreset(null)}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Replace your follow-ups?</AlertDialogTitle>
            <AlertDialogDescription>
              &ldquo;{pendingPreset?.name}&rdquo; replaces the {fields.length === 1 ? "step" : `${fields.length} steps`}{" "}
              you have now. Nothing is saved until you click Save assistant, so you can still reload to undo.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Keep mine</AlertDialogCancel>
            <AlertDialogAction
              onClick={() => {
                if (pendingPreset) applyPreset(pendingPreset);
                setPendingPreset(null);
              }}
            >
              Replace
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
      {footer}
    </SectionCard>
  );
}
