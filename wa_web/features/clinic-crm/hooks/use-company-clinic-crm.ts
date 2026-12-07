"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { queryKeys } from "@/lib/hooks/query-keys";
import { handleErrorToast } from "@/lib/hooks/use-error-toast";
import type { ActionFailure } from "@/lib/types/actions";
import {
  deleteCompanyClinicCrmAction,
  getCompanyClinicCrmAction,
  saveCompanyClinicCrmAction,
  testCompanyClinicCrmAction,
} from "@/features/clinic-crm/actions/company-clinic-crm-actions";
import type { SaveClinicCrmConnectionInput } from "@/features/clinic-crm/schema/clinic-crm-schema";

/** SuperAdmin: one company's clinic CRM connection (the secret is never returned). */
export function useCompanyClinicCrm(companyId: string | null) {
  return useQuery({
    queryKey: queryKeys.clinicCrm.company(companyId ?? ""),
    enabled: companyId !== null,
    queryFn: async () => {
      const res = await getCompanyClinicCrmAction(companyId!);
      if (!res.success) throw new Error(res.error);
      return res.data;
    },
  });
}

export function useSaveCompanyClinicCrm(companyId: string) {
  const qc = useQueryClient();
  const [fieldErrors, setFieldErrors] = useState<Record<string, string> | null>(null);

  const mutation = useMutation({
    mutationFn: async (data: SaveClinicCrmConnectionInput) => {
      const res = await saveCompanyClinicCrmAction({ companyId, data });
      if (!res.success) throw res;
      return res.data;
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: queryKeys.clinicCrm.company(companyId) });
      setFieldErrors(null);
      toast.success("Clinic CRM connection saved");
    },
    onError: (error: ActionFailure) => {
      if (error.fields) setFieldErrors(error.fields);
      handleErrorToast(error, "Clinic CRM connection", "save");
    },
  });

  return { ...mutation, fieldErrors };
}

export function useTestCompanyClinicCrm(companyId: string) {
  const qc = useQueryClient();

  return useMutation({
    mutationFn: async () => {
      const res = await testCompanyClinicCrmAction(companyId);
      if (!res.success) throw res;
      return res.data;
    },
    onSuccess: (result) => {
      qc.invalidateQueries({ queryKey: queryKeys.clinicCrm.company(companyId) });
      if (result.ok) toast.success(result.message);
      else toast.error(result.message);
    },
    onError: (error: ActionFailure) => handleErrorToast(error, "Clinic CRM connection", "test"),
  });
}

export function useDeleteCompanyClinicCrm(companyId: string) {
  const qc = useQueryClient();

  return useMutation({
    mutationFn: async () => {
      const res = await deleteCompanyClinicCrmAction(companyId);
      if (!res.success) throw res;
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: queryKeys.clinicCrm.company(companyId) });
      toast.success("Clinic CRM disconnected");
    },
    onError: (error: ActionFailure) => handleErrorToast(error, "Clinic CRM connection", "remove"),
  });
}
