"use server";

import { createAction } from "@/lib/actions/wrapper";
import { ConversationService, QuickReplyService } from "@/features/conversations/services/conversation-service";
import {
  quickReplySchema,
  sendConversationMessageSchema,
  setTagsSchema,
  startConversationSchema,
} from "@/features/conversations/schema/conversation-schema";
import type { ConversationListParams } from "@/features/conversations/types";

const COMPANY_ADMIN = "CompanyAdmin";

export const getConversationsAction = createAction(
  { name: "getConversationsAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (params: ConversationListParams) => {
    return ConversationService.getPaginated(params);
  },
);

export const getConversationMessagesAction = createAction(
  { name: "getConversationMessagesAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (conversationId: string, page = 1, pageSize = 50) => {
    return ConversationService.getMessages(conversationId, page, pageSize);
  },
);

export const sendConversationMessageAction = createAction(
  { name: "sendConversationMessageAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (conversationId: string, raw: unknown) => {
    const input = sendConversationMessageSchema.parse(raw);
    return ConversationService.send(conversationId, input.body);
  },
);

export const markConversationReadAction = createAction(
  { name: "markConversationReadAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (conversationId: string) => {
    await ConversationService.markRead(conversationId);
    return { id: conversationId };
  },
);

export const deleteConversationMessageAction = createAction(
  { name: "deleteConversationMessageAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (conversationId: string, messageId: string) => {
    await ConversationService.deleteMessage(conversationId, messageId);
    return { conversationId, messageId };
  },
);

export const startConversationAction = createAction(
  { name: "startConversationAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (raw: unknown) => {
    const input = startConversationSchema.parse(raw);
    return ConversationService.start(input);
  },
);

export const setConversationBotStateAction = createAction(
  { name: "setConversationBotStateAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (conversationId: string, paused: boolean, resumeAfterMinutes?: number) =>
    ConversationService.setBotState(conversationId, paused, resumeAfterMinutes),
);

export const assignConversationAction = createAction(
  { name: "assignConversationAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (conversationId: string, userId: string | null) => ConversationService.assign(conversationId, userId),
);

export const setConversationTagsAction = createAction(
  { name: "setConversationTagsAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (conversationId: string, raw: unknown) => {
    const input = setTagsSchema.parse(raw);
    return ConversationService.setTags(conversationId, input.tags);
  },
);

export const getAssigneesAction = createAction(
  { name: "getAssigneesAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async () => ConversationService.getAssignees(),
);

export const getConversationTagsAction = createAction(
  { name: "getConversationTagsAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async () => ConversationService.getTags(),
);

export const getQuickRepliesAction = createAction(
  { name: "getQuickRepliesAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async () => QuickReplyService.getAll(),
);

export const saveQuickReplyAction = createAction(
  { name: "saveQuickReplyAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (id: string | null, raw: unknown) => {
    const input = quickReplySchema.parse(raw);
    return id ? QuickReplyService.update(id, input) : QuickReplyService.create(input);
  },
);

export const deleteQuickReplyAction = createAction(
  { name: "deleteQuickReplyAction", requireAuth: true, requiredRole: COMPANY_ADMIN },
  async (id: string) => {
    await QuickReplyService.remove(id);
    return { id };
  },
);
