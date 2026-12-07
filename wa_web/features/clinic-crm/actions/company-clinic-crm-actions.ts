"use server";

import { z } from "zod";
import { createAction } from "@/lib/actions/wrapper";
import { ClinicCrmService } from "@/features/clinic-crm/services/clinic-crm-service";
import { saveClinicCrmConnectionSchema } from "@/features/clinic-crm/schema/clinic-crm-schema";

// The platform admin's side of the clinic CRM link: the address, client ID and secret for one company.
// The API is SuperAdmin-only on these routes too; the role check here is defense in depth.
const SUPERADMIN = "SuperAdmin";

const companyIdSchema = z.string().uuid();

export const getCompanyClinicCrmAction = createAction(
  { name: "getCompanyClinicCrmAction", requireAuth: true, requiredRole: SUPERADMIN },
  async (companyId: string) => ClinicCrmService.getForCompany(companyIdSchema.parse(companyId))
);

export const saveCompanyClinicCrmAction = createAction(
  { name: "saveCompanyClinicCrmAction", requireAuth: true, requiredRole: SUPERADMIN },
  async (raw: { companyId: string; data: unknown }) =>
    ClinicCrmService.saveForCompany(
      companyIdSchema.parse(raw.companyId),
      saveClinicCrmConnectionSchema.parse(raw.data)
    )
);

export const testCompanyClinicCrmAction = createAction(
  { name: "testCompanyClinicCrmAction", requireAuth: true, requiredRole: SUPERADMIN },
  async (companyId: string) => ClinicCrmService.testForCompany(companyIdSchema.parse(companyId))
);

export const deleteCompanyClinicCrmAction = createAction(
  { name: "deleteCompanyClinicCrmAction", requireAuth: true, requiredRole: SUPERADMIN },
  async (companyId: string) => ClinicCrmService.removeForCompany(companyIdSchema.parse(companyId))
);
