"use client";

import { useRef, useState } from "react";
import { Upload, X } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Spinner } from "@/components/ui/spinner";
import { Input } from "@/components/ui/input";

const ACCEPT: Record<string, string> = {
  image: "image/jpeg,image/png",
  video: "video/mp4",
  document: "application/pdf",
};

interface MediaUploadProps {
  mediaType: "image" | "video" | "document";
  /** What the sample is for, used in the hint text. */
  purpose?: "header" | "card";
  /** Current handle ("" when none). */
  value: string;
  /** Reports both the Meta handle and the id of our persisted copy (for the preview); both "" when cleared. */
  onChange: (handle: string, previewId: string) => void;
  disabled?: boolean;
}

export function MediaUpload({ mediaType, purpose = "header", value, onChange, disabled }: MediaUploadProps) {
  const inputRef = useRef<HTMLInputElement>(null);
  const [uploading, setUploading] = useState(false);
  const [fileName, setFileName] = useState<string | null>(null);

  async function handleFile(file: File) {
    setUploading(true);
    try {
      const fd = new FormData();
      fd.append("file", file);
      const res = await fetch("/api/templates/media-handle", { method: "POST", body: fd });
      const json = await res.json().catch(() => null);
      if (!res.ok || !json?.handle) throw new Error(json?.error ?? "Upload failed");
      onChange(json.handle, json.previewId ?? "");
      setFileName(file.name);
      toast.success("Sample media uploaded");
    } catch (e) {
      toast.error(e instanceof Error ? e.message : "Upload failed");
    } finally {
      setUploading(false);
      if (inputRef.current) inputRef.current.value = "";
    }
  }

  return (
    <div className="space-y-2">
      <Input
        ref={inputRef}
        type="file"
        accept={ACCEPT[mediaType]}
        className="hidden"
        onChange={(e) => {
          const f = e.target.files?.[0];
          if (f) handleFile(f);
        }}
      />
      <div className="flex flex-wrap items-center gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={disabled || uploading}
          onClick={() => inputRef.current?.click()}
        >
          {uploading ? <Spinner className="mr-2 size-4" /> : <Upload className="mr-2 h-4 w-4" />}
          {value ? "Replace sample" : "Upload sample"}
        </Button>
        {value && (
          <span className="flex items-center gap-1 text-xs text-emerald-600 dark:text-emerald-400">
            {fileName ?? "Sample attached"}
            <Button
              type="button"
              variant="ghost"
              size="icon-xs"
              onClick={() => {
                onChange("", "");
                setFileName(null);
              }}
              className="size-5 text-muted-foreground"
              aria-label="Remove sample"
            >
              <X className="h-3 w-3" />
            </Button>
          </span>
        )}
      </div>
      <p className="text-xs text-muted-foreground">
        Meta needs a sample {mediaType} to approve the {purpose}.
        {mediaType === "video" ? " MP4 (H.264 video, AAC audio), up to 16 MB." : ""}
      </p>
    </div>
  );
}
