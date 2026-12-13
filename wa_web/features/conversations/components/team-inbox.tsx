"use client";

import { useMemo, useState } from "react";
import { useSession } from "next-auth/react";
import { Check, ExternalLink, Megaphone, Plus, Tag, UserRound, UserRoundX, X } from "lucide-react";
import { cn } from "@/lib/utils";
import { Avatar, AvatarFallback } from "@/components/ui/avatar";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from "@/components/ui/command";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { Spinner } from "@/components/ui/spinner";
import {
  useAssignConversation,
  useAssignees,
  useConversationTags,
  useSetConversationTags,
} from "@/features/conversations/hooks/use-conversations";
import type { Conversation, ConversationAd } from "@/features/conversations/types";
import { avatarTone, initials } from "./format";

const MAX_TAGS = 10;
const MAX_TAG_LENGTH = 32;

/** Name of a chat's owner, resolved from the cached member list. "You" for the signed-in user. */
export function useOwnerName(assignedUserId: string | null | undefined): string | null {
  const { data: assignees } = useAssignees();
  const { data: session } = useSession();
  if (!assignedUserId) return null;
  if (assignedUserId === session?.user?.id) return "You";
  return assignees?.find((a) => a.id === assignedUserId)?.fullName ?? "Someone";
}

/** A small label chip. Colour comes from the tag text, so "Paid" looks the same on every chat. */
export function TagChip({ tag, onRemove, className }: { tag: string; onRemove?: () => void; className?: string }) {
  return (
    <Badge
      variant="secondary"
      className={cn("h-5 gap-1 rounded-full border-0 px-2 text-[11px] font-medium", avatarTone(tag), className)}
    >
      {tag}
      {onRemove && (
        <Button
          type="button"
          variant="ghost"
          size="icon"
          onClick={onRemove}
          className="-mr-1 size-3.5 rounded-full p-0 hover:bg-black/10"
          aria-label={`Remove tag ${tag}`}
        >
          <X className="size-2.5" />
        </Button>
      )}
    </Badge>
  );
}

/** Tiny owner avatar for the inbox row. */
export function OwnerAvatar({ assignedUserId }: { assignedUserId: string | null | undefined }) {
  const name = useOwnerName(assignedUserId);
  if (!name) return null;
  return (
    <Avatar className="size-5" title={`Assigned to ${name}`}>
      <AvatarFallback className={cn("text-[9px] font-semibold", avatarTone(name))}>
        {name === "You" ? "Me" : initials(name)}
      </AvatarFallback>
    </Avatar>
  );
}

/** "Assigned to …" control for the thread: pick a member, take it yourself, or unassign. */
export function OwnerMenu({ conversation }: { conversation: Conversation }) {
  const { data: assignees, isLoading } = useAssignees();
  const { data: session } = useSession();
  const assign = useAssignConversation();
  const ownerName = useOwnerName(conversation.assignedUserId);
  const me = session?.user?.id;
  const active = (assignees ?? []).filter((a) => a.isActive);

  const pick = (userId: string | null) => {
    if (userId === (conversation.assignedUserId ?? null)) return;
    assign.mutate({ conversationId: conversation.id, userId });
  };

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button
          variant="outline"
          size="sm"
          className="h-7 gap-1.5 rounded-full px-2.5 text-xs font-normal"
          disabled={assign.isPending}
        >
          {assign.isPending ? (
            <Spinner className="size-3" />
          ) : ownerName ? (
            <Avatar className="size-4">
              <AvatarFallback className={cn("text-[8px] font-semibold", avatarTone(ownerName))}>
                {ownerName === "You" ? "Me" : initials(ownerName)}
              </AvatarFallback>
            </Avatar>
          ) : (
            <UserRound className="size-3.5" />
          )}
          {ownerName ? (ownerName === "You" ? "Assigned to you" : ownerName) : "Unassigned"}
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" className="w-56">
        <DropdownMenuLabel className="text-xs text-muted-foreground">Assign this chat</DropdownMenuLabel>
        {me && conversation.assignedUserId !== me && (
          <DropdownMenuItem onSelect={() => pick(me)}>
            <UserRound className="size-4" /> Assign to me
          </DropdownMenuItem>
        )}
        {conversation.assignedUserId && (
          <DropdownMenuItem onSelect={() => pick(null)}>
            <UserRoundX className="size-4" /> Unassign
          </DropdownMenuItem>
        )}
        <DropdownMenuSeparator />
        {isLoading ? (
          <div className="flex justify-center py-3">
            <Spinner className="size-4 text-muted-foreground" />
          </div>
        ) : (
          active.map((a) => (
            <DropdownMenuItem key={a.id} onSelect={() => pick(a.id)}>
              <Avatar className="size-5">
                <AvatarFallback className={cn("text-[9px] font-semibold", avatarTone(a.fullName))}>
                  {initials(a.fullName)}
                </AvatarFallback>
              </Avatar>
              <span className="flex-1 truncate">{a.id === me ? `${a.fullName} (you)` : a.fullName}</span>
              {a.id === conversation.assignedUserId && <Check className="size-4 text-primary" />}
            </DropdownMenuItem>
          ))
        )}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

/** The contact's tags with remove buttons, plus a picker that suggests company tags or creates a new one. */
export function TagEditor({ conversation }: { conversation: Conversation }) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const { data: companyTags } = useConversationTags();
  const setTags = useSetConversationTags();
  const tags = useMemo(() => conversation.tags ?? [], [conversation.tags]);

  const save = (next: string[]) => setTags.mutate({ conversationId: conversation.id, tags: next });
  const has = (t: string) => tags.some((x) => x.toLowerCase() === t.toLowerCase());

  const toggle = (tag: string) => {
    save(has(tag) ? tags.filter((x) => x.toLowerCase() !== tag.toLowerCase()) : [...tags, tag]);
    setQuery("");
  };

  const typed = query.trim().replace(/\s+/g, " ");
  const canCreate =
    typed.length > 0 &&
    typed.length <= MAX_TAG_LENGTH &&
    !has(typed) &&
    !(companyTags ?? []).some((t) => t.toLowerCase() === typed.toLowerCase());
  const full = tags.length >= MAX_TAGS;

  return (
    <div className="flex min-w-0 flex-wrap items-center gap-1">
      {tags.map((t) => (
        <TagChip key={t} tag={t} onRemove={setTags.isPending ? undefined : () => toggle(t)} />
      ))}
      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>
          <Button
            variant="ghost"
            size="sm"
            className="h-6 gap-1 rounded-full px-2 text-[11px] font-normal text-muted-foreground"
            disabled={setTags.isPending}
          >
            {setTags.isPending ? <Spinner className="size-3" /> : tags.length ? <Plus className="size-3" /> : <Tag className="size-3" />}
            {tags.length ? "Tag" : "Add tag"}
          </Button>
        </PopoverTrigger>
        <PopoverContent align="start" className="w-60 p-0">
          <Command>
            <CommandInput
              value={query}
              onValueChange={setQuery}
              placeholder="Find or create a tag"
              maxLength={MAX_TAG_LENGTH}
            />
            <CommandList>
              <CommandEmpty>{full ? `Up to ${MAX_TAGS} tags per contact.` : "Type to create a tag."}</CommandEmpty>
              {canCreate && !full && (
                <CommandGroup>
                  <CommandItem value={`__create__${typed}`} onSelect={() => toggle(typed)}>
                    <Plus className="size-4" /> Create &ldquo;{typed}&rdquo;
                  </CommandItem>
                </CommandGroup>
              )}
              {(companyTags ?? []).length > 0 && (
                <CommandGroup heading="Tags">
                  {(companyTags ?? []).map((t) => (
                    <CommandItem key={t} value={t} onSelect={() => toggle(t)} disabled={full && !has(t)}>
                      <span className={cn("size-2 rounded-full", avatarTone(t).split(" ")[0])} />
                      <span className="flex-1 truncate">{t}</span>
                      {has(t) && <Check className="size-4 text-primary" />}
                    </CommandItem>
                  ))}
                </CommandGroup>
              )}
            </CommandList>
          </Command>
        </PopoverContent>
      </Popover>
    </div>
  );
}

/** "From ad: <headline>" with a link to the ad, when Meta told us where the chat came from. */
export function AdSourceBadge({ ad, compact = false }: { ad: ConversationAd | null | undefined; compact?: boolean }) {
  if (!ad) return null;
  const label = ad.sourceType === "post" ? "From post" : "From ad";
  const title = ad.headline ? `${label}: ${ad.headline}` : label;

  if (compact) {
    return (
      <span title={title} className="text-sky-600 dark:text-sky-400">
        <Megaphone className="size-3.5" />
      </span>
    );
  }

  const body = (
    <>
      <Megaphone className="size-3 shrink-0" />
      <span className="truncate">{ad.headline ? `${label}: ${ad.headline}` : label}</span>
      {ad.sourceUrl && <ExternalLink className="size-3 shrink-0 opacity-70" />}
    </>
  );
  const cls =
    "flex h-6 max-w-[16rem] items-center gap-1 rounded-full bg-sky-50 px-2 text-[11px] font-medium text-sky-800 ring-1 ring-sky-200/70 dark:bg-sky-500/10 dark:text-sky-200 dark:ring-sky-500/20";

  return ad.sourceUrl ? (
    <Button asChild variant="ghost" size="sm" className={cn(cls, "hover:bg-sky-100")}>
      <a href={ad.sourceUrl} target="_blank" rel="noopener noreferrer" title={title}>
        {body}
      </a>
    </Button>
  ) : (
    <span className={cls} title={title}>
      {body}
    </span>
  );
}

/** The strip under the thread header: owner, tags, and the ad the chat came from. */
export function ConversationDetailsBar({ conversation }: { conversation: Conversation }) {
  return (
    <div className="flex shrink-0 flex-wrap items-center gap-2 border-b bg-card/80 px-3 py-1.5 sm:px-5">
      <OwnerMenu conversation={conversation} />
      <span className="h-4 w-px bg-border" aria-hidden />
      <TagEditor conversation={conversation} />
      {conversation.ad && (
        <span className="ml-auto">
          <AdSourceBadge ad={conversation.ad} />
        </span>
      )}
    </div>
  );
}
