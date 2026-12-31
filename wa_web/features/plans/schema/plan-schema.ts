import { z } from "zod";
import { PERMISSION_KEYS } from "@/features/team/permissions";
import { BILLING_INTERVALS } from "@/features/plans/types";

/**
 * Create-plan form schema. Mirrors wa_api CreatePlanRequest: Name required;
 * quota/price numeric; currency 3-letter; featureFlags a subset of the permission catalog.
 */
export const createPlanSchema = z.object({
  name: z
    .string()
    .trim()
    .min(1, "Plan name is required")
    .max(120, "Plan name must be at most 120 characters"),
  monthlyMessageQuota: z.coerce
    .number({ message: "Quota is required" })
    .int("Quota must be a whole number")
    .min(0, "Quota cannot be negative"),
  price: z.coerce
    .number({ message: "Price is required" })
    .min(0, "Price cannot be negative")
    .max(1_000_000, "Price is too large"),
  currency: z
    .string()
    .trim()
    .length(3, "Use a 3-letter currency code")
    .transform((v) => v.toUpperCase())
    .optional()
    .or(z.literal("").transform(() => undefined)),
  featureFlags: z.array(z.enum(PERMISSION_KEYS)).default([]),
  // Customers can buy this plan themselves by card.
  isOnline: z.boolean().default(false),
  billingInterval: z.enum(BILLING_INTERVALS).default("Month"),
  billingIntervalCount: z.coerce
    .number({ message: "Enter a number" })
    .int("Must be a whole number")
    .min(1, "Must be at least 1")
    .max(12, "Must be at most 12")
    .default(1),
  onlyForCompanyId: z.string().nullable().default(null),
})
  .refine((p) => !p.isOnline || p.price > 0, { path: ["price"], message: "A plan sold online needs a price above zero" })
  .refine((p) => p.billingInterval !== "Year" || p.billingIntervalCount <= 3, {
    path: ["billingIntervalCount"],
    message: "A period can't be longer than 3 years",
  });

/** Update schema is identical to create. */
export const updatePlanSchema = createPlanSchema;

export type CreatePlanInput = z.infer<typeof createPlanSchema>;
export type UpdatePlanInput = z.infer<typeof updatePlanSchema>;
