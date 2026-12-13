"use client";

import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { Pencil, Plus, Trash2, Zap } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Field, FieldDescription, FieldError, FieldGroup, FieldLabel } from "@/components/ui/field";
import { InputGroup, InputGroupAddon, InputGroupInput } from "@/components/ui/input-group";
import { Skeleton } from "@/components/ui/skeleton";
import { Spinner } from "@/components/ui/spinner";
import { Textarea } from "@/components/ui/textarea";
import {
  useDeleteQuickReply,
  useQuickReplies,
  useSaveQuickReply,
} from "@/features/conversations/hooks/use-conversations";
import { quickReplySchema, type QuickReplyInput } from "@/features/conversations/schema/conversation-schema";
import type { QuickReply } from "@/features/conversations/types";

/**
 * Company admins manage the saved replies agents insert with `/shortcut` in the inbox. Kept short on purpose:
 * a shortcut, the text, and `{{name}}` for the customer's first name.
 */
export function QuickRepliesSettings() {
  const { data: replies, isLoading } = useQuickReplies();
  const [editing, setEditing] = useState<QuickReply | "new" | null>(null);
  const [deleting, setDeleting] = useState<QuickReply | null>(null);
  const remove = useDeleteQuickReply();

  return (
    <Card>
      <CardHeader className="flex flex-row items-start justify-between gap-4">
        <div className="space-y-1">
          <CardTitle className="flex items-center gap-2">
            <Zap className="size-4 text-primary" /> Quick replies
          </CardTitle>
          <CardDescription>
            Saved answers for the inbox. Type <span className="font-mono">/</span> in a chat to pick one.
            Use <span className="font-mono">{"{{name}}"}</span> for the customer&apos;s first name.
          </CardDescription>
        </div>
        <Button size="sm" onClick={() => setEditing("new")} className="shrink-0">
          <Plus data-icon="inline-start" /> Add
        </Button>
      </CardHeader>
      <CardContent>
        {isLoading ? (
          <div className="space-y-2">
            <Skeleton className="h-14 w-full" />
            <Skeleton className="h-14 w-full" />
          </div>
        ) : !replies?.length ? (
          <p className="rounded-lg border border-dashed px-4 py-8 text-center text-sm text-muted-foreground">
            No quick replies yet. Add your prices, opening hours or directions so the team answers in one tap.
          </p>
        ) : (
          <ul className="divide-y rounded-lg border">
            {replies.map((r) => (
              <li key={r.id} className="flex items-start gap-3 px-4 py-3">
                <span className="mt-0.5 shrink-0 rounded-md bg-primary/10 px-1.5 py-0.5 font-mono text-xs font-semibold text-primary">
                  /{r.shortcut}
                </span>
                <p className="line-clamp-2 min-w-0 flex-1 text-sm whitespace-pre-line text-muted-foreground">{r.body}</p>
                <div className="flex shrink-0 gap-1">
                  <Button variant="ghost" size="icon" className="size-8" onClick={() => setEditing(r)} aria-label={`Edit /${r.shortcut}`}>
                    <Pencil className="size-4" />
                  </Button>
                  <Button variant="ghost" size="icon" className="size-8 text-destructive" onClick={() => setDeleting(r)} aria-label={`Delete /${r.shortcut}`}>
                    <Trash2 className="size-4" />
                  </Button>
                </div>
              </li>
            ))}
          </ul>
        )}
      </CardContent>

      {editing && (
        <QuickReplyDialog
          // Remount per reply so the form starts from that reply's values.
          key={editing === "new" ? "new" : editing.id}
          reply={editing === "new" ? null : editing}
          onClose={() => setEditing(null)}
        />
      )}

      <AlertDialog open={!!deleting} onOpenChange={(o) => !o && setDeleting(null)}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Delete /{deleting?.shortcut}?</AlertDialogTitle>
            <AlertDialogDescription>
              The team won&apos;t be able to insert it any more. Messages already sent are not affected.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              onClick={() => deleting && remove.mutate(deleting.id, { onSettled: () => setDeleting(null) })}
            >
              Delete
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}

function QuickReplyDialog({ reply, onClose }: { reply: QuickReply | null; onClose: () => void }) {
  const save = useSaveQuickReply();
  const form = useForm<QuickReplyInput>({
    resolver: zodResolver(quickReplySchema),
    defaultValues: { shortcut: reply?.shortcut ?? "", body: reply?.body ?? "" },
  });
  const { errors } = form.formState;

  const onSubmit = form.handleSubmit((values) =>
    save.mutate({ id: reply?.id ?? null, input: values }, { onSuccess: onClose }),
  );

  return (
    <Dialog open onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="sm:max-w-lg">
        <form onSubmit={onSubmit} className="space-y-5">
          <DialogHeader>
            <DialogTitle>{reply ? "Edit quick reply" : "New quick reply"}</DialogTitle>
            <DialogDescription>Agents type the shortcut after a slash to insert the text.</DialogDescription>
          </DialogHeader>

          <FieldGroup>
            <Field data-invalid={!!errors.shortcut}>
              <FieldLabel htmlFor="qr-shortcut">Shortcut</FieldLabel>
              <InputGroup>
                <InputGroupAddon className="font-mono">/</InputGroupAddon>
                <InputGroupInput
                  id="qr-shortcut"
                  placeholder="price"
                  autoComplete="off"
                  aria-invalid={!!errors.shortcut}
                  {...form.register("shortcut")}
                />
              </InputGroup>
              {errors.shortcut && <FieldError>{errors.shortcut.message}</FieldError>}
            </Field>

            <Field data-invalid={!!errors.body}>
              <FieldLabel htmlFor="qr-body">Reply</FieldLabel>
              <Textarea
                id="qr-body"
                rows={5}
                placeholder="Hi {{name}}, our consultation fee is LKR 3,500. Would you like to book a time?"
                aria-invalid={!!errors.body}
                {...form.register("body")}
              />
              <FieldDescription>{"{{name}}"} becomes the customer&apos;s first name. You can still edit it before sending.</FieldDescription>
              {errors.body && <FieldError>{errors.body.message}</FieldError>}
            </Field>
          </FieldGroup>

          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={save.isPending}>
              {save.isPending && <Spinner className="size-4" />}
              {reply ? "Save" : "Add quick reply"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
