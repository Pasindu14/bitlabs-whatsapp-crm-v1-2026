/**
 * Shared by the server-side service and the client-side hook, so this file must stay free of
 * server-only imports (the API client pulls in lib/env, which cannot load in a browser).
 */

/** Mirrors wa_api BotAccessResponse. */
export interface BotAccess {
  /** The platform master switch. Off means the bot answers nobody, whatever the plan says. */
  platformEnabled: boolean;
  /** The caller's plan includes the chatbot. */
  chatbot: boolean;
  /** The caller's plan includes the calendar. */
  calendar: boolean;
  /** The caller's plan includes the clinic CRM link. */
  clinicCrm: boolean;
  /** Our SuperAdmin has switched the chatbot on for this company. Off means it answers nobody. */
  chatbotSwitchedOn: boolean;
}

export const NO_BOT_ACCESS: BotAccess = {
  platformEnabled: false,
  chatbot: false,
  calendar: false,
  clinicCrm: false,
  chatbotSwitchedOn: false,
};

/** Whether the bot may answer this company's customers: decides if the inbox shows bot controls. */
export function canBotAnswer(access: BotAccess): boolean {
  return access.chatbot && access.platformEnabled && access.chatbotSwitchedOn;
}
