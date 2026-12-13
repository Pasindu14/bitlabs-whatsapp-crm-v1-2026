import client, { type ApiSuccessBody, createIdempotencyKey } from "@/lib/api/client";
import { executeService } from "@/lib/services/wrapper";
import type { PaginatedResponse } from "@/lib/types/actions";
import type {
  Assignee,
  Conversation,
  ConversationListParams,
  ConversationMessage,
  QuickReply,
} from "@/features/conversations/types";

function toPaginated<T>(
  data: T[],
  pagination: ApiSuccessBody<T[]>["pagination"],
  params: { page: number; pageSize: number },
): PaginatedResponse<T> {
  const p = pagination ?? { page: params.page, pageSize: params.pageSize, total: data.length, totalPages: 1 };
  return {
    items: data,
    pagination: {
      page: p.page,
      pageSize: p.pageSize,
      total: p.total,
      totalPages: p.totalPages,
      hasMore: p.page < p.totalPages,
    },
  };
}

export const ConversationService = {
  async getPaginated(params: ConversationListParams): Promise<PaginatedResponse<Conversation>> {
    return executeService(
      { context: "ConversationService", method: "getPaginated" },
      async () => {
        const res = await client.get<ApiSuccessBody<Conversation[]>>("/api/v1/conversations", {
          params: {
            page: params.page,
            pageSize: params.pageSize,
            search: params.search || undefined,
            assigned: params.assigned || undefined,
            tag: params.tag || undefined,
            fromAds: params.fromAds || undefined,
          },
        });
        return toPaginated(res.data.data ?? [], res.data.pagination, params);
      },
    );
  },

  async getMessages(
    conversationId: string,
    page: number,
    pageSize: number,
  ): Promise<PaginatedResponse<ConversationMessage>> {
    return executeService(
      { context: "ConversationService", method: "getMessages" },
      async () => {
        const res = await client.get<ApiSuccessBody<ConversationMessage[]>>(
          `/api/v1/conversations/${conversationId}/messages`,
          { params: { page, pageSize } },
        );
        return toPaginated(res.data.data ?? [], res.data.pagination, { page, pageSize });
      },
    );
  },

  async send(conversationId: string, body: string): Promise<ConversationMessage> {
    return executeService(
      { context: "ConversationService", method: "send" },
      async () => {
        const res = await client.post<ApiSuccessBody<ConversationMessage>>(
          `/api/v1/conversations/${conversationId}/messages`,
          { body },
          { headers: { "Idempotency-Key": createIdempotencyKey() } },
        );
        return res.data.data;
      },
    );
  },

  async start(input: {
    contactId: string;
    wabaConnectionId: string;
    body?: string;
    templateId?: string;
    templateVariables?: string[];
  }): Promise<Conversation> {
    return executeService(
      { context: "ConversationService", method: "start" },
      async () => {
        const res = await client.post<ApiSuccessBody<Conversation>>("/api/v1/conversations", {
          contactId: input.contactId,
          wabaConnectionId: input.wabaConnectionId,
          body: input.templateId ? undefined : input.body,
          templateId: input.templateId || undefined,
          templateVariables: input.templateId ? (input.templateVariables ?? []) : undefined,
        });
        return res.data.data;
      },
    );
  },

  async markRead(conversationId: string): Promise<void> {
    return executeService(
      { context: "ConversationService", method: "markRead" },
      async () => {
        await client.post<ApiSuccessBody<unknown>>(`/api/v1/conversations/${conversationId}/read`, {});
      },
    );
  },

  // "Delete for me": hides the message from our inbox only — it stays on the customer's phone (WhatsApp's
  // Cloud API can't unsend a delivered message).
  // Takes the thread off the bot, or hands it back. Replying by hand already pauses it — this is
  // for taking over BEFORE saying anything, and for handing it back afterwards.
  async setBotState(
    conversationId: string,
    paused: boolean,
    resumeAfterMinutes?: number,
  ): Promise<Conversation> {
    return executeService(
      { context: "ConversationService", method: "setBotState" },
      async () => {
        const res = await client.post<ApiSuccessBody<Conversation>>(
          `/api/v1/conversations/${conversationId}/bot/${paused ? "pause" : "resume"}`,
          paused ? { resumeAfterMinutes: resumeAfterMinutes ?? null } : {},
        );
        return res.data.data;
      },
    );
  },

  /** Gives the chat to a team member, or unassigns it (null). */
  async assign(conversationId: string, userId: string | null): Promise<Conversation> {
    return executeService({ context: "ConversationService", method: "assign" }, async () => {
      const res = await client.put<ApiSuccessBody<Conversation>>(
        `/api/v1/conversations/${conversationId}/assignee`,
        { userId },
      );
      return res.data.data;
    });
  },

  /** Replaces the chat's contact's tags. */
  async setTags(conversationId: string, tags: string[]): Promise<Conversation> {
    return executeService({ context: "ConversationService", method: "setTags" }, async () => {
      const res = await client.put<ApiSuccessBody<Conversation>>(`/api/v1/conversations/${conversationId}/tags`, {
        tags,
      });
      return res.data.data;
    });
  },

  async getAssignees(): Promise<Assignee[]> {
    return executeService({ context: "ConversationService", method: "getAssignees" }, async () => {
      const res = await client.get<ApiSuccessBody<Assignee[]>>("/api/v1/conversations/assignees");
      return res.data.data ?? [];
    });
  },

  async getTags(): Promise<string[]> {
    return executeService({ context: "ConversationService", method: "getTags" }, async () => {
      const res = await client.get<ApiSuccessBody<string[]>>("/api/v1/conversations/tags");
      return res.data.data ?? [];
    });
  },

  async deleteMessage(conversationId: string, messageId: string): Promise<void> {
    return executeService(
      { context: "ConversationService", method: "deleteMessage" },
      async () => {
        await client.delete<ApiSuccessBody<unknown>>(
          `/api/v1/conversations/${conversationId}/messages/${messageId}`,
        );
      },
    );
  },
};

export const QuickReplyService = {
  async getAll(): Promise<QuickReply[]> {
    return executeService({ context: "QuickReplyService", method: "getAll" }, async () => {
      const res = await client.get<ApiSuccessBody<QuickReply[]>>("/api/v1/quick-replies");
      return res.data.data ?? [];
    });
  },

  async create(input: { shortcut: string; body: string }): Promise<QuickReply> {
    return executeService({ context: "QuickReplyService", method: "create" }, async () => {
      const res = await client.post<ApiSuccessBody<QuickReply>>("/api/v1/quick-replies", input);
      return res.data.data;
    });
  },

  async update(id: string, input: { shortcut: string; body: string }): Promise<QuickReply> {
    return executeService({ context: "QuickReplyService", method: "update" }, async () => {
      const res = await client.put<ApiSuccessBody<QuickReply>>(`/api/v1/quick-replies/${id}`, input);
      return res.data.data;
    });
  },

  async remove(id: string): Promise<void> {
    return executeService({ context: "QuickReplyService", method: "remove" }, async () => {
      await client.delete<ApiSuccessBody<unknown>>(`/api/v1/quick-replies/${id}`);
    });
  },
};
