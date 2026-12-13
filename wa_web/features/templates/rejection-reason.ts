/**
 * Meta's rejection codes in plain words, with what to change. Meta sends either one of these codes or its
 * own sentence; a sentence is shown as it is.
 */
const REASONS: Record<string, string> = {
  INVALID_FORMAT:
    "The variables are written wrong. Use numbered variables like {{1}}, {{2}} (not {{Name}}), and don't start or end the message with one.",
  TAG_CONTENT_MISMATCH:
    "The category doesn't match the message. Pick Marketing for offers and promotions, Utility for order or booking updates.",
  INCORRECT_CATEGORY:
    "The category doesn't match the message. Pick Marketing for offers and promotions, Utility for order or booking updates.",
  PROMOTIONAL:
    "It reads as promotional for a Utility template. Choose Marketing, or remove the offer from the text.",
  ABUSIVE_CONTENT: "Meta found content against its policies. Reword the message and submit a new template.",
  SCAM: "Meta flagged this as possibly misleading. Make the wording clear and specific about your business.",
  INVALID_URL: "A link in the template is not valid or not allowed. Check the URL and use your business's own site.",
  NONE: "Meta didn't give a reason. Check the variables and category, then submit a new template.",
};

/** The reason to show for a rejected template, or null when there is none. */
export function rejectionText(reason: string | null | undefined): string | null {
  if (!reason) return null;
  const code = reason.trim().toUpperCase();
  return REASONS[code] ?? reason;
}
