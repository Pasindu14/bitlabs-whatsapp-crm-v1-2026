/** Asset ids Meta reports when a business finishes the Embedded Signup popup. */
export interface EmbeddedSignupSession {
  wabaId: string;
  phoneNumberId: string;
  businessId: string | null;
  /** The business kept its WhatsApp Business app number (coexistence). */
  isCoexistence: boolean;
}

export type EmbeddedSignupMessage =
  | { kind: "finish"; session: EmbeddedSignupSession }
  | { kind: "cancel"; step: string | null }
  | { kind: "error"; message: string | null; sessionId: string | null };

const FINISH_EVENTS = new Set(["FINISH", "FINISH_ONLY_WABA", "FINISH_WHATSAPP_BUSINESS_APP_ONBOARDING"]);

function str(v: unknown): string | null {
  return typeof v === "string" && v.length > 0 ? v : null;
}

/**
 * Reads a `window` message from Meta's popup. Returns null for anything that isn't a genuine
 * `WA_EMBEDDED_SIGNUP` event from a facebook.com origin, so other postMessage traffic is ignored.
 */
export function parseEmbeddedSignupMessage(origin: string, raw: unknown): EmbeddedSignupMessage | null {
  let host: string;
  try {
    host = new URL(origin).hostname;
  } catch {
    return null;
  }
  if (host !== "facebook.com" && !host.endsWith(".facebook.com")) return null;

  let msg: unknown = raw;
  if (typeof raw === "string") {
    try {
      msg = JSON.parse(raw);
    } catch {
      return null;
    }
  }
  if (!msg || typeof msg !== "object") return null;
  const m = msg as { type?: unknown; event?: unknown; data?: Record<string, unknown> };
  if (m.type !== "WA_EMBEDDED_SIGNUP" || typeof m.event !== "string") return null;
  const data = m.data ?? {};

  if (FINISH_EVENTS.has(m.event)) {
    const wabaId = str(data.waba_id);
    const phoneNumberId = str(data.phone_number_id);
    // Without both ids the API can't finish; treat it as an error the user can retry.
    if (!wabaId || !phoneNumberId) {
      return { kind: "error", message: "Meta didn't return the WhatsApp number that was chosen.", sessionId: null };
    }
    return {
      kind: "finish",
      session: {
        wabaId,
        phoneNumberId,
        businessId: str(data.business_id),
        isCoexistence: m.event === "FINISH_WHATSAPP_BUSINESS_APP_ONBOARDING",
      },
    };
  }

  if (m.event === "CANCEL") {
    // Meta reports errors that happen mid-flow as a CANCEL that carries an error_message.
    if (str(data.error_message)) {
      return { kind: "error", message: str(data.error_message), sessionId: str(data.session_id) };
    }
    return { kind: "cancel", step: str(data.current_step) };
  }

  if (m.event === "ERROR") {
    return { kind: "error", message: str(data.error_message), sessionId: str(data.session_id) };
  }

  return null;
}
