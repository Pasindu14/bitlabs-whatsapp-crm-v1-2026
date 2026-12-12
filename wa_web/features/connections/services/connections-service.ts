import client, { type ApiSuccessBody } from "@/lib/api/client";
import { executeService } from "@/lib/services/wrapper";
import type {
  CompleteEmbeddedSignupInput,
  EmbeddedSignupConfig,
  MyWabaConnection,
} from "@/features/connections/types";

export const ConnectionsService = {
  async getAll(): Promise<MyWabaConnection[]> {
    return executeService(
      { context: "ConnectionsService", method: "getAll" },
      async () => {
        const res = await client.get<ApiSuccessBody<MyWabaConnection[]>>(
          "/api/v1/my-waba-connections/all"
        );
        return res.data.data ?? [];
      }
    );
  },

  async getEmbeddedSignupConfig(): Promise<EmbeddedSignupConfig> {
    return executeService(
      { context: "ConnectionsService", method: "getEmbeddedSignupConfig" },
      async () => {
        const res = await client.get<ApiSuccessBody<EmbeddedSignupConfig>>(
          "/api/v1/embedded-signup/config"
        );
        return res.data.data;
      }
    );
  },

  async completeEmbeddedSignup(input: CompleteEmbeddedSignupInput): Promise<MyWabaConnection> {
    return executeService(
      { context: "ConnectionsService", method: "completeEmbeddedSignup" },
      async () => {
        const res = await client.post<ApiSuccessBody<MyWabaConnection>>(
          "/api/v1/embedded-signup/complete",
          input
        );
        return res.data.data;
      }
    );
  },
};
