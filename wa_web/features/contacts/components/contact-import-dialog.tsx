"use client";

import { useRef, useState } from "react";
import { Download, Upload } from "lucide-react";
import { toast } from "sonner";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { Checkbox } from "@/components/ui/checkbox";
import { Spinner } from "@/components/ui/spinner";
import { useImportContactsDialog } from "@/features/contacts/store/contact-store";
import { useImportContacts } from "@/features/contacts/hooks/use-contacts";
import type { ImportContactsResult } from "@/features/contacts/types";
import { Label } from "@/components/ui/label";
import {
  downloadContactTemplate,
  rowsFromFile,
  rowsFromText,
  rowsToText,
} from "@/features/contacts/lib/contact-import-file";

export function ContactImportDialog() {
  const { isOpen, close } = useImportContactsDialog();
  const { mutate, isPending } = useImportContacts();
  const [text, setText] = useState("");
  const [markOptedIn, setMarkOptedIn] = useState(false);
  const [result, setResult] = useState<ImportContactsResult | null>(null);
  const [reading, setReading] = useState(false);
  const fileRef = useRef<HTMLInputElement>(null);

  const rows = rowsFromText(text);

  function reset() {
    setText("");
    setMarkOptedIn(false);
    setResult(null);
  }

  function handleClose() {
    close();
    reset();
  }

  function submit() {
    if (rows.length === 0) return;
    mutate(
      { contacts: rows, markOptedIn },
      { onSuccess: (r) => setResult(r) }
    );
  }

  // The file goes into the paste box instead of being imported straight away, so the numbers can be checked first.
  async function loadFile(file: File) {
    setReading(true);
    try {
      const fileRows = await rowsFromFile(file);
      if (fileRows.length === 0) {
        toast.error("No phone numbers found in that file. Use the template's phone and name columns.");
        return;
      }
      setText(rowsToText(fileRows));
      toast.success(`${fileRows.length} number${fileRows.length === 1 ? "" : "s"} loaded from ${file.name}`);
    } catch (e) {
      toast.error(e instanceof Error ? e.message : "Couldn't read that file.");
    } finally {
      setReading(false);
      if (fileRef.current) fileRef.current.value = "";
    }
  }

  async function downloadTemplate() {
    try {
      await downloadContactTemplate();
    } catch {
      toast.error("Couldn't create the template. Try again.");
    }
  }

  return (
    <Dialog open={isOpen} onOpenChange={(open) => !open && handleClose()}>
      <DialogContent className="sm:max-w-lg max-h-[90vh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle>Import contacts</DialogTitle>
          <DialogDescription>
            Fill in the Excel template and upload it, or paste one number per line (add a name after a
            comma). Use international format with the country code. Duplicates and invalid numbers are
            skipped automatically.
          </DialogDescription>
        </DialogHeader>

        {result ? (
          <div className="space-y-4">
            <div className="grid grid-cols-2 gap-3">
              {(
                [
                  ["Imported", result.imported],
                  ["Already existed", result.duplicateExisting],
                  ["Duplicate in list", result.duplicateInFile],
                  ["Invalid", result.invalid],
                ] as [string, number][]
              ).map(([label, count]) => (
                <div key={label} className="rounded-lg border p-3">
                  <div className="text-xs text-muted-foreground">{label}</div>
                  <div className="mt-1 text-2xl font-bold">{count.toLocaleString()}</div>
                </div>
              ))}
            </div>

            {result.skipped.length > 0 && (
              <div className="rounded-lg border">
                <div className="border-b px-3 py-2 text-xs font-medium text-muted-foreground">
                  Skipped ({result.skipped.length})
                </div>
                <div className="max-h-40 overflow-y-auto divide-y text-sm">
                  {result.skipped.slice(0, 100).map((s, i) => (
                    <div key={i} className="flex items-center justify-between gap-3 px-3 py-1.5">
                      <span className="font-mono text-xs">{s.phone}</span>
                      <span className="text-xs text-muted-foreground">{s.reason}</span>
                    </div>
                  ))}
                </div>
              </div>
            )}

            <div className="flex justify-end gap-2">
              <Button variant="outline" onClick={reset}>
                Import more
              </Button>
              <Button onClick={handleClose}>Done</Button>
            </div>
          </div>
        ) : (
          <div className="space-y-4">
            <Input
              ref={fileRef}
              type="file"
              accept=".xlsx,.csv,.txt"
              className="hidden"
              onChange={(e) => {
                const f = e.target.files?.[0];
                if (f) void loadFile(f);
              }}
            />
            <div className="flex flex-wrap gap-2">
              <Button type="button" variant="outline" size="sm" onClick={downloadTemplate}>
                <Download className="mr-2 size-4" />
                Download template
              </Button>
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={reading}
                onClick={() => fileRef.current?.click()}
              >
                {reading ? <Spinner className="mr-2 size-4" /> : <Upload className="mr-2 size-4" />}
                Upload file
              </Button>
            </div>

            <Textarea
              value={text}
              onChange={(e) => setText(e.target.value)}
              placeholder={"971501234567\n971509876543, Jane Doe\n447700900123, John"}
              rows={8}
              className="font-mono text-sm"
            />

            <Label className="flex items-start gap-3 rounded-md border p-3 cursor-pointer font-normal leading-normal">
              <Checkbox
                className="mt-0.5"
                checked={markOptedIn}
                onCheckedChange={(c) => setMarkOptedIn(c === true)}
              />
              <div className="space-y-1">
                <div className="text-sm font-medium">Mark all as opted-in</div>
                <p className="text-xs text-muted-foreground">
                  Only enable if you have proof of consent on file for this list. Campaigns skip
                  contacts without opt-in unless the consent override is on.
                </p>
              </div>
            </Label>

            <div className="flex items-center justify-between">
              <span className="text-xs text-muted-foreground">
                {rows.length > 0 ? `${rows.length} number${rows.length === 1 ? "" : "s"} detected` : " "}
              </span>
              <Button onClick={submit} disabled={isPending || rows.length === 0}>
                {isPending && <Spinner className="mr-2 size-4" />}
                Import {rows.length > 0 ? rows.length : ""}
              </Button>
            </div>
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
