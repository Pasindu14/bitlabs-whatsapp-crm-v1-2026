export type WabaConnectionStatus = "Connected" | "Disconnected" | "Invalid";

/** Meta messaging limit tier (mirrors wa_api MessagingTier enum). */
export type MessagingTier = "Tier250" | "Tier1K" | "Tier10K" | "Tier100K" | "Unlimited";

export interface MyWabaConnection {
  id: string;
  companyId: string;
  companyName: string | null;
  phoneNumberId: string;
  wabaId: string;
  displayPhoneNumber: string;
  status: WabaConnectionStatus;
  hasAccessToken: boolean;
  isActive: boolean;
  createdAt: string;
  lastHealthCheckAt: string | null;
  healthCheckErrorMessage: string | null;
  /** Meta quality rating (GREEN/YELLOW/RED). Null until first synced from Meta. */
  qualityRating: string | null;
  /** Meta messaging limit tier (24-hour unique-recipient cap). */
  messagingTier: MessagingTier;
  /** Unique business-initiated recipients sent today, counted toward the tier cap (UTC day). */
  dailySentToday: number;
  /** Manual (set up by the platform admin) or EmbeddedSignup (connected by the company itself). */
  source: WabaConnectionSource;
  /** True when the number also stays on the WhatsApp Business app (Meta coexistence). */
  isCoexistence: boolean;
  /** Coexistence: one-time import of the WhatsApp Business app's contacts and chat history. */
  contactsSyncStatus: CoexistenceSyncStatus;
  historySyncStatus: CoexistenceSyncStatus;
}

export type CoexistenceSyncStatus = "NotStarted" | "Requested" | "InProgress" | "Done" | "Declined" | "Failed";

export type WabaConnectionSource = "Manual" | "EmbeddedSignup";

/** What the browser needs to open Meta's Embedded Signup popup. No secrets. */
export interface EmbeddedSignupConfig {
  enabled: boolean;
  appId: string | null;
  configId: string | null;
  graphApiVersion: string;
}

/** Popup result posted to the API: the one-time code plus the asset ids from Meta's message event. */
export interface CompleteEmbeddedSignupInput {
  code: string;
  wabaId: string;
  phoneNumberId: string;
  businessId: string | null;
  isCoexistence: boolean;
  /** SuperAdmin only: the company to connect the number to. */
  companyId?: string;
}
