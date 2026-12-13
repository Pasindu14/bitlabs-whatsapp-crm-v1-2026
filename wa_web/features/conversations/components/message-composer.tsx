"use client";

import { useEffect, useMemo, useRef, useState, type KeyboardEvent } from "react";
import Link from "next/link";
import { toast } from "sonner";
import { Clock, FileText, Mic, Paperclip, SendHorizontal, Video, X, Zap } from "lucide-react";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { Spinner } from "@/components/ui/spinner";
import {
  useQuickReplies,
  useSendConversationMedia,
  useSendConversationMessage,
} from "@/features/conversations/hooks/use-conversations";
import type { QuickReply } from "@/features/conversations/types";
import {
  ATTACHMENT_ACCEPT,
  attachmentKind,
  formatFileSize,
  validateAttachment,
} from "@/features/conversations/attachments";

/** The picked file as a chip above the text box: a thumbnail for photos, an icon for everything else. */
function AttachmentChip({ file, onRemove, disabled }: { file: File; onRemove: () => void; disabled: boolean }) {
  const kind = attachmentKind(file.type);
  const previewUrl = useMemo(() => (kind === "image" ? URL.createObjectURL(file) : null), [file, kind]);
  useEffect(() => () => { if (previewUrl) URL.revokeObjectURL(previewUrl); }, [previewUrl]);

  const Icon = kind === "audio" ? Mic : kind === "video" ? Video : FileText;

  return (
    <div className="flex items-center gap-3 rounded-xl bg-muted/60 p-2 pr-1.5">
      {previewUrl ? (
        // eslint-disable-next-line @next/next/no-img-element -- local object URL preview, not a remote image
        <img src={previewUrl} alt="" className="size-12 shrink-0 rounded-lg object-cover" />
      ) : (
        <span className="flex size-12 shrink-0 items-center justify-center rounded-lg bg-background text-muted-foreground">
          <Icon className="size-5" />
        </span>
      )}
      <div className="min-w-0 flex-1">
        <p className="truncate text-[13px] font-medium">{file.name}</p>
        <p className="text-[12px] text-muted-foreground">{formatFileSize(file.size)}</p>
      </div>
      <Button
        type="button"
        variant="ghost"
        size="icon"
        onClick={onRemove}
        disabled={disabled}
        className="size-8 shrink-0 rounded-full"
        aria-label="Remove attachment"
      >
        <X className="size-4" />
      </Button>
    </div>
  );
}

/** The "/word" being typed right before the caret, or null. Only at the start or after whitespace. */
function slashTokenBefore(text: string, caret: number): { start: number; query: string } | null {
  const match = /(^|\s)\/([a-z0-9_-]{0,32})$/i.exec(text.slice(0, caret));
  if (!match) return null;
  return { start: caret - match[2].length - 1, query: match[2].toLowerCase() };
}

/** First name for {{name}}; empty when we only know the number, so the greeting still reads naturally. */
function firstName(contactName: string): string {
  const first = contactName.trim().split(/\s+/)[0] ?? "";
  return /^[+\d\s()-]+$/.test(first) ? "" : first;
}

function fillQuickReply(body: string, contactName: string): string {
  const name = firstName(contactName);
  // "Hi {{name}}," → "Hi Nimal," or "Hi," when there's no name.
  return body.replace(/\s?\{\{\s*name\s*\}\}/gi, (m) => (name ? m.replace(/\{\{\s*name\s*\}\}/i, name) : ""));
}

/** The suggestion list that floats above the composer while a /shortcut is being typed. */
function QuickReplyMenu({
  items,
  activeIndex,
  onPick,
  onHover,
}: {
  items: QuickReply[];
  activeIndex: number;
  onPick: (reply: QuickReply) => void;
  onHover: (index: number) => void;
}) {
  return (
    <div
      role="listbox"
      aria-label="Quick replies"
      className="max-h-64 overflow-y-auto rounded-xl bg-popover p-1 text-popover-foreground shadow-lg ring-1 ring-black/10"
    >
      {items.map((q, i) => (
        <Button
          key={q.id}
          type="button"
          variant="ghost"
          role="option"
          aria-selected={i === activeIndex}
          // mousedown, not click: keep focus in the textarea so the caret position survives.
          onMouseDown={(e) => {
            e.preventDefault();
            onPick(q);
          }}
          onMouseEnter={() => onHover(i)}
          className={cn(
            "flex h-auto w-full flex-col items-start gap-0.5 rounded-lg px-2.5 py-2 text-left font-normal whitespace-normal",
            i === activeIndex && "bg-accent",
          )}
        >
          <span className="text-xs font-semibold text-primary">/{q.shortcut}</span>
          <span className="line-clamp-2 text-[13px] text-muted-foreground">{q.body}</span>
        </Button>
      ))}
    </div>
  );
}

export function MessageComposer({
  conversationId,
  windowOpen,
  contactName,
}: {
  conversationId: string;
  windowOpen: boolean;
  contactName: string;
}) {
  const [body, setBody] = useState("");
  const [file, setFile] = useState<File | null>(null);
  const send = useSendConversationMessage(conversationId);
  const sendMedia = useSendConversationMedia(conversationId);
  const textareaRef = useRef<HTMLTextAreaElement>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);

  const { data: quickReplies } = useQuickReplies();
  const [caret, setCaret] = useState(0);
  const [activeIndex, setActiveIndex] = useState(0);
  const [dismissedAt, setDismissedAt] = useState<number | null>(null);

  const slash = file ? null : slashTokenBefore(body, caret);
  const matches = useMemo(() => {
    if (!slash || !quickReplies?.length) return [];
    const q = slash.query;
    // Shortcut prefix matches first, then anything whose text mentions it.
    const byShortcut = quickReplies.filter((r) => r.shortcut.startsWith(q));
    const byBody = q
      ? quickReplies.filter((r) => !r.shortcut.startsWith(q) && r.body.toLowerCase().includes(q))
      : [];
    return [...byShortcut, ...byBody].slice(0, 8);
  }, [slash, quickReplies]);
  const menuOpen = matches.length > 0 && slash !== null && dismissedAt !== slash.start;

  const insertQuickReply = (reply: QuickReply) => {
    if (!slash) return;
    const text = fillQuickReply(reply.body, contactName);
    const next = body.slice(0, slash.start) + text + body.slice(caret);
    const nextCaret = slash.start + text.length;
    setBody(next);
    setCaret(nextCaret);
    setActiveIndex(0);
    requestAnimationFrame(() => {
      textareaRef.current?.focus();
      textareaRef.current?.setSelectionRange(nextCaret, nextCaret);
    });
  };

  /** The ⚡ button: start a "/" at the caret so the same picker opens. */
  const openQuickReplies = () => {
    const el = textareaRef.current;
    const at = el?.selectionStart ?? body.length;
    const needsSpace = at > 0 && !/\s/.test(body[at - 1]);
    const insert = (needsSpace ? " " : "") + "/";
    const next = body.slice(0, at) + insert + body.slice(at);
    setBody(next);
    setCaret(at + insert.length);
    setDismissedAt(null);
    setActiveIndex(0);
    requestAnimationFrame(() => {
      el?.focus();
      el?.setSelectionRange(at + insert.length, at + insert.length);
    });
  };

  const pending = send.isPending || sendMedia.isPending;
  const canSend = !pending && (file !== null || body.trim().length > 0);

  const pickFile = (picked: File | undefined) => {
    if (fileInputRef.current) fileInputRef.current.value = "";   // lets the same file be picked again
    if (!picked) return;
    const problem = validateAttachment(picked);
    if (problem) {
      toast.error(problem);
      return;
    }
    setFile(picked);
    textareaRef.current?.focus();
  };

  const submit = () => {
    if (!canSend) return;

    if (file) {
      sendMedia.mutate(
        { file, caption: body },
        {
          onSuccess: () => {
            setFile(null);
            setBody("");
            textareaRef.current?.focus();
          },
        },
      );
      return;
    }

    send.mutate(body.trim(), {
      onSuccess: () => {
        setBody("");
        textareaRef.current?.focus();
      },
    });
  };

  const onKeyDown = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (menuOpen) {
      if (e.key === "ArrowDown" || e.key === "ArrowUp") {
        e.preventDefault();
        const step = e.key === "ArrowDown" ? 1 : -1;
        setActiveIndex((i) => (i + step + matches.length) % matches.length);
        return;
      }
      if (e.key === "Enter" || e.key === "Tab") {
        e.preventDefault();
        insertQuickReply(matches[Math.min(activeIndex, matches.length - 1)]);
        return;
      }
      if (e.key === "Escape") {
        e.preventDefault();
        setDismissedAt(slash!.start);
        return;
      }
    }
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      submit();
    }
  };

  if (!windowOpen) {
    return (
      <div className="flex items-center gap-3 rounded-2xl bg-card px-4 py-3 text-[13px] ring-1 ring-black/5">
        <span className="flex size-8 shrink-0 items-center justify-center rounded-full bg-muted text-muted-foreground">
          <Clock className="size-4" />
        </span>
        <p className="min-w-0 flex-1 leading-relaxed text-muted-foreground">
          The 24-hour reply window has closed. You can reply once {contactName} messages again, or reach
          them now with an approved template.
        </p>
        <Button asChild variant="outline" size="sm" className="shrink-0 rounded-full">
          <Link href="/campaigns">Send a template</Link>
        </Button>
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-2 rounded-2xl bg-card p-2 shadow-[0_10px_30px_-18px_rgb(16_60_36/0.45)] ring-1 ring-black/5 focus-within:ring-primary/40">
      {menuOpen && (
        <QuickReplyMenu
          items={matches}
          activeIndex={Math.min(activeIndex, matches.length - 1)}
          onPick={insertQuickReply}
          onHover={setActiveIndex}
        />
      )}
      {file && <AttachmentChip file={file} onRemove={() => setFile(null)} disabled={pending} />}

      <div className="flex items-end gap-2">
        <Input
          ref={fileInputRef}
          type="file"
          accept={ATTACHMENT_ACCEPT.join(",")}
          className="hidden"
          tabIndex={-1}
          onChange={(e) => pickFile(e.target.files?.[0])}
        />
        <Button
          type="button"
          variant="ghost"
          size="icon"
          onClick={() => fileInputRef.current?.click()}
          disabled={pending}
          className="size-10 shrink-0 rounded-xl text-muted-foreground"
          aria-label="Attach a file"
        >
          <Paperclip className="size-4" />
        </Button>
        {(quickReplies?.length ?? 0) > 0 && !file && (
          <Button
            type="button"
            variant="ghost"
            size="icon"
            onClick={openQuickReplies}
            disabled={pending}
            className="size-10 shrink-0 rounded-xl text-muted-foreground"
            aria-label="Insert a quick reply"
            title="Quick replies (type / )"
          >
            <Zap className="size-4" />
          </Button>
        )}
        <Textarea
          ref={textareaRef}
          value={body}
          onChange={(e) => {
            setBody(e.target.value);
            setCaret(e.target.selectionStart ?? e.target.value.length);
            setActiveIndex(0);
          }}
          onSelect={(e) => setCaret(e.currentTarget.selectionStart ?? 0)}
          onKeyDown={onKeyDown}
          rows={1}
          placeholder={
            file
              ? "Add a caption (optional)"
              : quickReplies?.length
                ? `Message ${contactName} — type / for quick replies`
                : `Message ${contactName}`
          }
          aria-label={file ? "Caption" : "Message"}
          className="max-h-36 min-h-10 flex-1 resize-none border-0 bg-transparent px-2.5 py-2.5 text-[14px] shadow-none focus-visible:ring-0 md:text-[14px] dark:bg-transparent"
        />
        <Button
          type="button"
          size="icon"
          onClick={submit}
          disabled={!canSend}
          className="size-10 shrink-0 rounded-xl"
          aria-label={file ? "Send file" : "Send message"}
        >
          {pending ? <Spinner className="size-4" /> : <SendHorizontal className="size-4" />}
        </Button>
      </div>
    </div>
  );
}
