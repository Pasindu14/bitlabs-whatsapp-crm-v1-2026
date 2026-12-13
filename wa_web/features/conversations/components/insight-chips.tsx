import { Flame } from "lucide-react";
import { cn } from "@/lib/utils";
import type { ConversationInsight, ConversationIntent } from "@/features/conversations/types";

/** What each intent reads as in the inbox. "Other" (greetings, spam) gets no chip. */
const INTENT: Record<Exclude<ConversationIntent, "Other">, { label: string; className: string }> = {
  Booking: { label: "Booking", className: "bg-emerald-100 text-emerald-800 dark:bg-emerald-500/15 dark:text-emerald-300" },
  Price: { label: "Price", className: "bg-sky-100 text-sky-800 dark:bg-sky-500/15 dark:text-sky-300" },
  Order: { label: "Order", className: "bg-violet-100 text-violet-800 dark:bg-violet-500/15 dark:text-violet-300" },
  Question: { label: "Question", className: "bg-slate-100 text-slate-700 dark:bg-slate-500/15 dark:text-slate-300" },
  Complaint: { label: "Complaint", className: "bg-red-100 text-red-700 dark:bg-red-500/15 dark:text-red-300" },
};

/** True when the AI thinks this customer is ready to buy or book now. */
export const isHotLead = (insight: ConversationInsight | null | undefined) => insight?.lead === "Hot";

/**
 * The AI's tags for a chat: a "Hot" flame when the customer is ready to buy, and what they are after.
 * Hovering shows the one-line reason.
 */
export function InsightChips({ insight, className }: { insight?: ConversationInsight | null; className?: string }) {
  if (!insight) return null;
  const intent = insight.intent && insight.intent !== "Other" ? INTENT[insight.intent] : null;
  const hot = isHotLead(insight);
  if (!intent && !hot) return null;

  const title = insight.note ? `AI: ${insight.note}` : "Tagged by AI from the chat";
  return (
    <span className={cn("flex shrink-0 items-center gap-1", className)} title={title}>
      {hot && (
        <span className="flex h-4 items-center gap-0.5 rounded-full bg-orange-500 px-1.5 text-[10px] font-semibold text-white">
          <Flame className="size-2.5" aria-hidden />
          Hot
        </span>
      )}
      {intent && (
        <span className={cn("flex h-4 items-center rounded-full px-1.5 text-[10px] font-medium", intent.className)}>
          {intent.label}
        </span>
      )}
    </span>
  );
}
