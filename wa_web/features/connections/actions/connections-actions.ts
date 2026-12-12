"use server";

import { createAction } from "@/lib/actions/wrapper";
import { ConnectionsService } from "@/features/connections/services/connections-service";
import { completeEmbeddedSignupSchema } from "@/features/connections/schema/embedded-signup-schema";

export const getConnectionsAction = createAction(
  { name: "getConnectionsAction", requireAuth: true, requiredRole: "CompanyAdmin" },
  async () => ConnectionsService.getAll()
);

export const getEmbeddedSignupConfigAction = createAction(
  { name: "getEmbeddedSignupConfigAction", requireAuth: true, requiredRole: ["CompanyAdmin", "SuperAdmin"] },
  async () => ConnectionsService.getEmbeddedSignupConfig()
);

// logInputs off: the payload carries Meta's one-time authorization code.
export const completeEmbeddedSignupAction = createAction(
  {
    name: "completeEmbeddedSignupAction",
    requireAuth: true,
    requiredRole: ["CompanyAdmin", "SuperAdmin"],
    logInputs: false,
  },
  async (raw: unknown) => ConnectionsService.completeEmbeddedSignup(completeEmbeddedSignupSchema.parse(raw))
);
