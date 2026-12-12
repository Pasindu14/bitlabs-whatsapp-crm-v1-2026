import { z } from "zod";

const metaId = z.string().regex(/^\d{5,32}$/, "Invalid Meta id");

/** Validates what the browser collected from Meta's popup before it reaches the API. */
export const completeEmbeddedSignupSchema = z.object({
  code: z.string().min(10).max(2048),
  wabaId: metaId,
  phoneNumberId: metaId,
  businessId: metaId.nullable(),
  isCoexistence: z.boolean(),
  companyId: z.uuid().optional(),
});
